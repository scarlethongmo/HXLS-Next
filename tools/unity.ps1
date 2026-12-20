[CmdletBinding()]
param(
    [ValidateSet('Validate','Test','Build','Smoke','Preview','Studio','Actions')]
    [string] $Task = 'Validate',
    [string] $Editor = $env:UNITY_EDITOR,
    [switch] $English,
    [switch] $Headless,
    [int] $StudioWidth = 1440,
    [int] $StudioHeight = 900,
    [string] $PlayerDirectory
)
$ErrorActionPreference = 'Stop'
$root = Split-Path $PSScriptRoot -Parent
$project = Join-Path $root 'unity'
$version = ((Get-Content "$project/ProjectSettings/ProjectVersion.txt" -TotalCount 1) -split ' ')[1]
$working = $root
$studio = $Task -in 'Studio','Actions'
$player = $studio -or $Task -in 'Smoke','Preview'
if ($PlayerDirectory) {
    if (!$player) { throw 'PlayerDirectory is for standalone player checks only.' }
    # Resolve assets and write logs beside an extracted build, never against repository examples.
    $working = (Get-Item -LiteralPath $PlayerDirectory).FullName
    if (!(Test-Path -LiteralPath "$working/HxlsNext.exe" -PathType Leaf)) { throw 'Expected an extracted player.' }
}
$logs = Join-Path $working 'local'
New-Item -ItemType Directory -Force -Path $logs | Out-Null
$log = Join-Path $logs "$Task.log"
$results = Join-Path $logs 'EditMode.xml'
if ($player) {
    $program = if ($PlayerDirectory) { Join-Path $working 'HxlsNext.exe' } else { Join-Path $root 'builds/Windows/HxlsNext.exe' }
    if (!(Test-Path -LiteralPath $program)) { throw 'Build the Windows player first.' }
    $arguments = @('-batchmode','-nographics','-hxlsSmoke')
    if ($Task -eq 'Preview') {
        $arguments = @('-force-d3d11','-screen-width','1080','-screen-height','675','-screen-fullscreen','0','-hxlsSmoke','-hxlsPreview')
    } elseif ($studio) {
        if ($StudioWidth -lt 1 -or $StudioHeight -lt 1) { throw 'Window dimensions must be positive.' }
        $arguments = @('-force-d3d11','-screen-width',$StudioWidth,'-screen-height',$StudioHeight,'-screen-fullscreen','0','-hxlsStudioSmoke','-hxlsPreview')
    }
    if ($studio -and $Headless) { $arguments = @('-batchmode','-nographics','-hxlsStudioSmoke') }
    if ($Task -eq 'Actions') { $arguments += '-hxlsActionsOnly' }
    $packReplay = $Task -eq 'Studio' -and $Headless -and !$PlayerDirectory
    if ($packReplay) { $arguments += '-hxlsPackReplay' }
    $contactReplay = $Task -eq 'Studio'
    if ($contactReplay) { $arguments += '-hxlsContactReplay' }
    if ($English) { $arguments += '-hxlsEnglish' }
} else {
    if (!$Editor) {
        $paths = @("$env:ProgramFiles/Unity/Hub/Editor/$version/Editor/Unity.exe")
        $settings = "$env:APPDATA/UnityHub/secondaryInstallPath.json"
        if (Test-Path -LiteralPath $settings) {
            $hub = Get-Content -LiteralPath $settings -Raw -Encoding UTF8 | ConvertFrom-Json
            if ($hub) { $paths += "$hub/$version/Editor/Unity.exe" }
        }
        $Editor = $paths | Where-Object { Test-Path -LiteralPath $_ } | Select-Object -First 1
    }
    if (!$Editor -or !(Test-Path -LiteralPath $Editor)) { throw "Specify -Editor with Unity $version Unity.exe" }
    if (!(Get-Item -LiteralPath $Editor).VersionInfo.ProductVersion.StartsWith($version + '_')) {
        throw "Expected Unity $version. Check ProjectVersion.txt."
    }
    if (!$env:ALLUSERSPROFILE) { $env:ALLUSERSPROFILE = $env:ProgramData }
    if (!$env:PUBLIC) { $env:PUBLIC = Join-Path (Split-Path $env:USERPROFILE) 'Public' }
    $program = $Editor
    $arguments = @('-batchmode','-nographics','-projectPath',('"{0}"' -f $project))
    if ($Task -eq 'Test') {
        $arguments += @('-runTests','-testPlatform','EditMode','-assemblyNames','Hxls.EditMode.Tests','-testResults',('"{0}"' -f $results))
    } else {
        $method = if ($Task -eq 'Build') { 'Windows' } else { 'Validate' }
        $arguments += @('-quit','-executeMethod',"Hxls.Editor.ProjectBuild.$method")
    }
}
$arguments += @('-logFile',('"{0}"' -f $log))
$started = [DateTime]::UtcNow
$process = Start-Process -FilePath $program -ArgumentList $arguments -WorkingDirectory $working -WindowStyle Hidden -PassThru
$timeout = if ($player) { 60000 } else { 1800000 }
if (!$process.WaitForExit($timeout)) { throw "$Task timed out. Inspect PID $($process.Id) and $log" }
if ($process.ExitCode -ne 0) {
    if (Test-Path $log) { Get-Content $log -Tail 30 }
    throw "$Task failed with exit code $($process.ExitCode). See $log"
}
if ((Get-Item -LiteralPath $log).LastWriteTimeUtc -lt $started) { throw "Stale log: $log" }
if ($Task -eq 'Test') {
    if ((Get-Item $results).LastWriteTimeUtc -lt $started) { throw 'Test results are stale.' }
    $summary = ([xml](Get-Content $results -Raw)).'test-run'
    if ([int]$summary.passed -lt 1 -or $summary.result -ne 'Passed' -or
        [int]$summary.passed -ne [int]$summary.total) { throw "Check $results" }
    Write-Host "Passed $($summary.passed) EditMode tests."
} else {
    $actionsMarker = 'HXLS_ACTIONS Passed sites=3 direct=1 intel=1 groups=4 north=3,4 south=0,4'
    $marker = @{Validate='HXLS_VALID'; Build='HXLS_BUILT'; Smoke='HXLS_SMOKE Victory tick=395 defeated=8 health=3'; Preview='HXLS_PREVIEW'; Studio='HXLS_STUDIO Passed'; Actions=$actionsMarker}[$Task]
    if (!(Select-String -Path $log -Pattern $marker -SimpleMatch -Quiet)) { throw "Missing $marker in $log" }
    if ($studio -and !(Select-String -Path $log -Pattern 'HXLS_TUTORIAL Passed income=30 block=154 victory=322' -SimpleMatch -Quiet)) {
        throw "Tutorial regression did not pass. See $log"
    }
    if ($studio -and !(Select-String -Path $log -Pattern 'HXLS_AUTHORED Passed income=30 block=163 victory=352' -SimpleMatch -Quiet)) {
        throw "Authored tutorial did not pass. See $log"
    }
    if ($Task -eq 'Studio' -and !(Select-String -Path $log -Pattern 'HXLS_CATALOG Passed' -SimpleMatch -Quiet)) {
        throw "Map library regression did not pass. See $log"
    }
    if ($Task -eq 'Studio' -and !(Select-String -Path $log -Pattern 'HXLS_CATALOG_RETURN Passed' -SimpleMatch -Quiet)) {
        throw "Map library lost its selection after refresh or playtest. See $log"
    }
    if ($Task -eq 'Studio' -and !(Select-String -Path $log -Pattern 'HXLS_IMPORT Passed' -SimpleMatch -Quiet)) {
        throw "Import test did not pass. Check examples/lantern-bay.json and $log"
    }
    if ($Task -eq 'Studio' -and !(Select-String -Path $log -Pattern 'HXLS_SITES Passed' -SimpleMatch -Quiet)) {
        throw "Site editing or playtest did not pass. See $log"
    }
    if ($Task -eq 'Studio') {
        $lines = Get-Content -LiteralPath $log -Encoding UTF8
        foreach ($expected in 'HXLS_TWINWAKE Passed speeds=1,2,4 shots=42 blocks=10 tick=665 noGate=665',
            'HXLS_DIAGNOSTICS Passed',
            'HXLS_PLAN Passed waves=2 tick=805',
            'HXLS_PATTERN Passed formations=4 spawned=24 blocks=11 tick=1072',
            'HXLS_ENEMIES Passed types=4 groups=4 version=7',
            'HXLS_CROSSWIND Passed enemies=4 defeat=334 victory=316',
            'HXLS_AIR Passed roadless=1 flights=7 airHits=28 blocks=6 tick=988',
            'HXLS_LOADOUT Passed snareWatch=224 guardWatch=164 sites=8 cost=660 tick=780 refund=50',
            'HXLS_TRADE Passed short=10 paused=780 swap=80 rearmed=1050',
            'HXLS_GRID Passed limit=2 paused=36 refund=60',
            'HXLS_STRIKER Passed windup=100 impact=109 destroyed=199',
            'HXLS_CANCEL Passed paused=100 resumed=101',
            'HXLS_KEYS Passed play=F5 reset=R editor=Esc',
            'HXLS_INTEL_KEYS Passed F5=planning R=clear Esc=panel,editor',
            $actionsMarker,
            'HXLS_MOONHOOK Passed speeds=1,2,4 cap=6000 swap=2320') {
            if ($lines -cnotcontains $expected) { throw "Missing $expected in $log" }
        }
        function Compare-PlayerTrace([string] $key, [string] $label) {
            $trace = Get-Item -LiteralPath "$logs/$key-unity.trace"
            if ($trace.LastWriteTimeUtc -lt $started -or !$trace.Length) { throw "Missing fresh $label player trace." }
            $reference = Join-Path $root "local/$key-core.trace"
            if (Test-Path -LiteralPath $reference) {
                $hash = (Get-FileHash -LiteralPath $trace.FullName).Hash
                if ((Get-FileHash -LiteralPath $reference).Hash -ne $hash) {
                    $core = [IO.File]::ReadAllLines($reference)
                    $playerLines = [IO.File]::ReadAllLines($trace.FullName)
                    $i = 0
                    while ($i -lt [Math]::Min($core.Length,$playerLines.Length) -and $core[$i] -ceq $playerLines[$i]) { $i++ }
                    throw "$label differs at line $($i+1). Compare $reference and $($trace.FullName)"
                }
                Write-Host "$label .NET and player traces match. SHA256 $hash"
            } else {
                Write-Warning "No $label .NET trace. Run tools/check.ps1 before Studio for cross-host verification."
            }
        }
        Compare-PlayerTrace 'moonhook' 'Moonhook'
        if ($contactReplay) {
            if (!($lines -cmatch '^HXLS_CONTACT Passed ')) { throw "Contact replay failed. See $log" }
            Compare-PlayerTrace 'contact' 'Contact'
        }
        if ($packReplay) {
            Compare-PlayerTrace 'packs' 'Unit packs'
            $inputs = @($lines -cmatch '^HXLS_TRIGGER ')
            if ($inputs.Count -ne 2) { throw "Expected one notice and one HUD receipt. See $log" }
            $inputTrace = Join-Path $logs 'packs-inputs-unity.trace'
            [IO.File]::WriteAllLines($inputTrace, [string[]]$inputs, [Text.UTF8Encoding]::new($false))
            Compare-PlayerTrace 'packs-inputs' 'Trigger inputs'
        }
    }
    if ($Task -eq 'Studio' -and !(Select-String -Path $log -Pattern 'HXLS_SKETCH Passed' -SimpleMatch -Quiet)) {
        throw "Free road creation did not pass. See $log"
    }
    if ($Task -eq 'Studio' -and !(Select-String -Path $log -Pattern 'HXLS_PRISM_IMPORT Passed' -SimpleMatch -Quiet)) {
        throw "Free road example does not match the studio. Check examples/prism-bay.json and $log"
    }
    if ($Task -eq 'Studio' -and @(Select-String -Path $log -Pattern 'HXLS_DOCKS Passed' -SimpleMatch).Count -lt 3) {
        throw "Missing workbench checks. See $log"
    }
    $pictures = @()
    if ($Task -eq 'Preview') { $pictures = @('tideway') }
    if ($Task -eq 'Studio' -and !$Headless) {
        $pictures = @('studio-home', 'studio-home-twinwake', 'studio-folders', 'studio', 'studio-import', 'studio-new', 'studio-error', 'studio-library', 'studio-trial',
            'studio-check', 'studio-locate', 'studio-missing-core', 'studio-references', 'studio-reference-wave',
            'studio-preview-ground', 'studio-preview-air', 'studio-import-home', 'studio-import-problem',
            'studio-import-initialBalance', 'studio-import-defenders', 'quay-drill', 'studio-quay-rules',
            'studio-large', 'lantern-bay', 'studio-twinwake', 'twinwake-deploy', 'twinwake',
            'studio-suggest', 'studio-gate-bend', 'studio-gate', 'studio-gate-slide', 'studio-clearance', 'studio-sites', 'deploy-ground', 'deploy-platform', 'deploy-full', 'tidegate',
            'studio-plan', 'studio-trace', 'studio-waves', 'bellport',
            'studio-first-flight', 'studio-air-library', 'first-flight',
            'studio-air', 'studio-air-waves', 'skyreach', 'skyreach-deploy', 'skyreach-hit',
            'studio-patterns', 'studio-scatter', 'breakwater-pairs', 'breakwater-alternating', 'breakwater-scatter',
            'studio-enemies', 'studio-enemies-air', 'studio-enemy-switch', 'studio-enemy-road',
            'battle-short', 'battle-swap', 'battle-windup', 'battle-impact', 'battle-lost',
            'studio-moonhook', 'moonhook-lock', 'moonhook-end', 'moonhook-cap',
            'studio-roads', 'studio-unfinished', 'studio-sketch', 'studio-junction', 'prism-bay')
    }
    if ($studio -and !$Headless) {
        $pictures += @('actions-deselected', 'actions-short', 'intel-moonhook', 'intel-moonhook-last', 'intel-long', 'intel-long-last',
            'intel-north', 'intel-north-next', 'intel-empty', 'intel-south-next',
            'lesson-briefing', 'lesson-paused', 'lesson-block', 'lesson-inspect', 'lesson-summary',
            'authored-setup', 'authored-repair', 'authored-rules', 'authored-home', 'authored-briefing',
            'authored-beacon', 'authored-guard', 'authored-block', 'authored-summary', 'authored-edge')
    }
    foreach ($picture in $pictures) {
        if (!(Select-String -LiteralPath $log -Pattern "^HXLS_PREVIEW $picture$" -Quiet)) { throw "Missing preview marker: $picture" }
        $file = Get-Item "$logs/$picture.png"
        if ($file.LastWriteTimeUtc -lt $started) { throw "Stale image: $picture" }
        Add-Type -AssemblyName System.Drawing
        $bitmap = [Drawing.Bitmap]::FromFile($file.FullName)
        try {
            if ($studio -and ($bitmap.Width -ne $StudioWidth -or $bitmap.Height -ne $StudioHeight)) {
                throw "Requested ${StudioWidth}x${StudioHeight}, captured $($bitmap.Width)x$($bitmap.Height). Check the display size."
            }
            $colors = [Collections.Generic.HashSet[int]]::new()
            # A blank road sketch has only grid dots. Its diagnostic is in the right inspector.
            $left = 280
            $right = [Math]::Min(800,$bitmap.Width)
            if ($picture -eq 'studio-missing-core') {
                $left = [Math]::Max(0,$bitmap.Width - 318)
                $right = $bitmap.Width
            }
            for ($y = 200; $y -lt [Math]::Min(480,$bitmap.Height); $y += 8) {
                for ($x = $left; $x -lt $right; $x += 8) {
                    [void]$colors.Add($bitmap.GetPixel($x, $y).ToArgb())
                }
            }
            if ($colors.Count -lt 8) { throw "Preview $picture has too little visible detail. Check graphics support." }
        } finally {
            $bitmap.Dispose()
        }
    }
    if ($player -and (Select-String -Path $log -Pattern 'Exception:|Assertion failed|Error:' -Quiet)) {
        throw "Runtime errors in $log"
    }
    Write-Host "$Task OK. $log"
}
