param([Parameter(Mandatory)][string]$Sim)
$ErrorActionPreference = 'Stop'
$directory = New-Item -ItemType Directory -Force -Path 'local/TestResults/Sim'
$errors = Join-Path $directory.FullName 'stderr.txt'

function Test-SimCommand([string[]]$Options, [int]$Code, [string]$Pattern) {
    # Windows PowerShell treats redirected native stderr as non-terminating
    # errors. Inspect the requested failure cases by exit code on both hosts.
    $previous = $ErrorActionPreference
    try {
        $ErrorActionPreference = 'Continue'
        $lines = @(dotnet $Sim @Options 2> $errors)
        $actual = $LASTEXITCODE
    } finally { $ErrorActionPreference = $previous }
    $stderr = [IO.File]::ReadAllText($errors)
    $status = if ($Code -ge 2) { $stderr } else { $lines[-1] }
    if ($actual -ne $Code -or $status -cnotmatch $Pattern) {
        throw "Sim $Options expected $Code / $Pattern. Got $actual / $($lines[-1]) $stderr"
    }
    $lines
}

# Discover the end tick from the same input. A budget must never manufacture a defeat or change the trace.
$map = 'content/base/stages/tideway.json'
$normal = Test-SimCommand @($map, '--trace', '21', '24') 0 '^\d+ Victory '
$end = [int]($normal[-1].Split(' ')[0])
$short = Test-SimCommand @($map, '--trace', '--max-steps', ($end - 1), '21', '24') 3 "Incomplete reason=max-steps tick=$($end - 1) "
if (($short -join "`n") -cne ($normal[0..($short.Count - 1)] -join "`n") -or $short[-1] -cnotmatch "^$($end - 1) Running ") {
    throw 'Incomplete trace is not a clean prefix.'
}
foreach ($budget in @($end, ($end + 1))) {
    $complete = Test-SimCommand @($map, '--max-steps', $budget, '--trace', '21', '24') 0 "^$end Victory "
    if (($complete -join "`n") -cne ($normal -join "`n")) { throw "Budget $budget changed the trace." }
}
Test-SimCommand @($map, '--max-steps', '0') 2 'positive integer'

# A pending pause at the budget boundary belongs to that step. Do not silently acknowledge it afterward.
$path = Join-Path $directory.FullName 'case.json'
$bridge = Get-Content -LiteralPath 'examples/trigger-bridge.json' -Raw -Encoding UTF8 | ConvertFrom-Json
$bridge.triggers[0].event = 'spawned'
[IO.File]::WriteAllText($path, ($bridge | ConvertTo-Json -Depth 20 -Compress))
$paused = Test-SimCommand @($path, '--max-steps', 1, '--trace') 3 'paused=True .*trigger=True pending=1 next=fog'
if ($paused[-1] -cnotmatch '^1 Running paused=True ') { throw 'Pending pause missing from the last frame.' }

# The legacy validator checks a playable Stage. Studio preflight also accepts editable, unfinished drafts.
$grid = Get-Content -LiteralPath $map -Raw -Encoding UTF8 | ConvertFrom-Json
$grid.title = -join ([char]0x6F6E, [char]0x6C50)
$source = $grid | ConvertTo-Json -Compress
$bom = [Text.UTF8Encoding]::new($true, $true)
$padding = 65536 - $bom.GetPreamble().Length - $bom.GetByteCount($source)
[IO.File]::WriteAllText($path, $source + (' ' * $padding), $bom)
Test-SimCommand @($path, '--preflight') 0 'readable=yes editable=yes playable=yes'
[IO.File]::AppendAllText($path, ' ')
Test-SimCommand @($path, '--preflight') 2 'readable=no .*64 KiB'
Test-SimCommand @($path, '--validate') 0 'route='
[IO.File]::WriteAllText($path, $source, [Text.Encoding]::Unicode)
Test-SimCommand @($path, '--preflight') 2 'readable=no .*UTF-8'
Test-SimCommand @($path, '--validate') 0 'route='
[IO.File]::WriteAllBytes($path, [byte[]]@(0xc3, 0x28))
Test-SimCommand @($path, '--preflight') 2 'readable=no .*UTF-8'
[IO.File]::WriteAllText($path, '{')
Test-SimCommand @($path, '--preflight') 2 'readable=yes editable=no playable=no InvalidJson'
$grid.route = @()
[IO.File]::WriteAllText($path, ($grid | ConvertTo-Json -Compress))
Test-SimCommand @($path, '--preflight') 0 'readable=yes editable=yes playable=no GridTooShort'
Test-SimCommand @($path, '--validate') 2 'route'
$packed = 'content/step47/maps/jetty-shoal.json'
Test-SimCommand @($packed, '--preflight') 2 'readable=yes editable=no playable=no MissingPack'
Test-SimCommand @($packed, '--packs', 'content/step47/packs', '--preflight') 0 'playable=yes'
Write-Host 'Sim budget and Studio preflight OK.'
