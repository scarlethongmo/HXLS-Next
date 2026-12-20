[CmdletBinding()]
param()
$ErrorActionPreference = 'Stop'
Push-Location (Split-Path $PSScriptRoot -Parent)
try {
    dotnet restore HxlsNext.sln --locked-mode
    if ($LASTEXITCODE) { throw 'Restore failed. Check SDK, sources and lock files.' }
    dotnet build HxlsNext.sln -c Release --no-restore
    if ($LASTEXITCODE) { throw 'Build failed.' }
    $started = [DateTime]::UtcNow
    dotnet test HxlsNext.sln -c Release --no-build --results-directory local/TestResults --logger 'trx;LogFileName=core-tests.trx'
    if ($LASTEXITCODE) { throw 'Tests failed.' }
    $trace = Get-Item -LiteralPath 'tests/Core.Tests/bin/Release/net8.0/moonhook-core.trace'
    if ($trace.LastWriteTimeUtc -lt $started) { throw 'Missing fresh Moonhook reference.' }
    New-Item -ItemType Directory -Force -Path local | Out-Null
    Copy-Item -LiteralPath $trace.FullName -Destination local/moonhook-core.trace
    Write-Host "Moonhook .NET trace SHA256 $((Get-FileHash -LiteralPath $trace.FullName).Hash)"
    # Resolve the built CLI once. Keep process isolation and each replay's exit code.
    $sim = dotnet msbuild tools/Sim/Sim.csproj -nologo -property:Configuration=Release -getProperty:TargetPath
    if ($LASTEXITCODE -or @($sim).Count -ne 1 -or !(Test-Path -LiteralPath $sim -PathType Leaf)) {
        throw 'Cannot locate the Release build of Sim.'
    }
    # Record facts and frames for the one two-pack replay. Tuning may change the result.
    $packed = dotnet $sim content/step47/maps/jetty-shoal.json --packs content/step47/packs --trace platform1=jetty:lamp ground1=jetty:guard
    if ($LASTEXITCODE -notin 0,1 -or $packed.Count -lt 3 -or $packed[-1] -cnotmatch '^\d+ (Victory|Defeat) ') {
        throw 'Two-pack CLI replay failed.'
    }
    $packPath = Join-Path (Get-Location).Path 'local/packs-core.trace'
    [IO.File]::WriteAllText($packPath, ($packed -join "`n") + "`n", [Text.UTF8Encoding]::new($false))
    Write-Host "Unit packs .NET trace SHA256 $((Get-FileHash -LiteralPath $packPath).Hash)"
    foreach ($stage in Get-ChildItem content/base/stages/*.json,examples/*.json -Exclude package.json) {
        dotnet $sim $stage.FullName --validate
        if ($LASTEXITCODE) { throw "Stage validation failed: $stage" }
    }
    # Current roster: Beacon and Watch wind up for 2 and 4 ticks. CombatReplayTests
    # compares the first lock/hit and the original G1 outcomes on the same inputs.
    $demo = dotnet $sim content/base/stages/tideway.json 21 24
    $demo
    if ($LASTEXITCODE -or $demo[-1] -ne 'Victory  tick=395  defeated=8  health=3') { throw 'Demo replay failed.' }
    $junction = dotnet $sim content/base/stages/twinwake.json gate west east
    $junction
    # Runner 11 passes at tick 561 before the hit on 10 frees the gate at 563.
    if ($LASTEXITCODE -or $junction[-2] -ne 'wave=2  spawned=11  blocked=10' -or
        $junction[-1] -ne 'Victory  tick=665  defeated=10  health=2') { throw 'Twinwake replay changed.' }
    $example = dotnet $sim examples/lantern-bay.json 18 29
    $example
    if ($LASTEXITCODE -or $example[-1] -ne 'Victory  tick=553  defeated=10  health=2') {
        throw 'Lantern Bay replay changed.'
    }
    $sketch = dotnet $sim examples/prism-bay.json gate tower1 tower2
    $sketch
    if ($LASTEXITCODE -or $sketch[-2] -ne 'wave=1  spawned=6  blocked=5' -or
        $sketch[-1] -ne 'Victory  tick=336  defeated=5  health=2') { throw 'Prism Bay preview changed.' }
    $plan = dotnet $sim examples/bellport.json gate north south
    $plan
    if ($LASTEXITCODE -or $plan[-2] -ne 'wave=2  spawned=11  blocked=10' -or
        $plan[-1] -ne 'Victory  tick=805  defeated=10  health=3') { throw 'Bellport schedule changed.' }
    $sky = dotnet $sim examples/skyreach.json gate west east
    $sky
    if ($LASTEXITCODE -or $sky[-2] -ne 'wave=2  spawned=16  blocked=6' -or
        $sky[-1] -ne 'Victory  tick=988  defeated=16  health=5') { throw 'Skyreach air routes changed.' }
    $patterns = dotnet $sim examples/breakwater.json gate west east
    $patterns
    if ($LASTEXITCODE -or $patterns[-2] -ne 'wave=1  spawned=24  blocked=11' -or
        $patterns[-1] -ne 'Victory  tick=1072  defeated=24  health=5') { throw 'Breakwater formations changed.' }
    $gate = dotnet $sim examples/tidegate.json gate tower
    $gate
    if ($LASTEXITCODE -or $gate[-2] -ne 'wave=1  spawned=2  blocked=2' -or
        $gate[-1] -ne 'Victory  tick=162  defeated=2  health=2') { throw 'Tidegate deployment changed.' }
    $duel = dotnet $sim examples/tidegate.json gate=base:guard tower=base:watch
    $duel
    if ($LASTEXITCODE -or $duel[-2] -ne 'wave=1  spawned=2  blocked=2' -or
        $duel[-1] -ne 'Victory  tick=164  defeated=2  health=2') { throw 'Alternate roster failed.' }
    # Sim returns 1 for a completed defeat and 2 for a usage or content error.
    $loss = dotnet $sim examples/crosswind.json gate tower
    $loss
    if ($LASTEXITCODE -ne 1 -or $loss[-2] -ne 'wave=1  spawned=6  blocked=2' -or
        $loss[-1] -ne 'Defeat  tick=334  defeated=1  health=0') { throw 'Crosswind loss changed.' }
    $crosswind = dotnet $sim examples/crosswind.json gate=base:guard tower=base:watch
    $crosswind
    if ($LASTEXITCODE -or $crosswind[-2] -ne 'wave=1  spawned=6  blocked=2' -or
        $crosswind[-1] -ne 'Victory  tick=316  defeated=2  health=1') { throw 'Crosswind mixed enemies changed.' }
    # This workshop exercise must finish with either layout. Balance changes may flip the result.
    function Test-MoonhookRun([string[]]$Slots) {
        $output = dotnet $sim examples/moonhook.json @Slots
        $code = $LASTEXITCODE
        $output
        if ($output.Count -lt 3 -or $output[-2] -cnotmatch '^wave=1  spawned=[1-9]  blocked=\d+$' -or
            !(($code -eq 0 -and $output[-1] -cmatch '^Victory  tick=[1-9]\d*  defeated=\d+  health=[1-9]\d*$') -or
              ($code -eq 1 -and $output[-1] -cmatch '^Defeat  tick=[1-9]\d*  defeated=\d+  health=0$'))) {
            throw "Moonhook did not finish normally for slots [$Slots]."
        }
    }
    Test-MoonhookRun @()
    Test-MoonhookRun @('ground1=base:guard','platform1','platform2')
    # Authored lessons are optional. The CLI must still play this as a free battle.
    $forkwatch = dotnet $sim examples/forkwatch.json platform1=base:beacon
    $forkwatch
    if ($LASTEXITCODE -or $forkwatch[-2] -ne 'wave=1  spawned=4  blocked=0' -or
        $forkwatch[-1] -ne 'Victory  tick=354  defeated=2  health=1') { throw 'Forkwatch free replay changed.' }
} finally {
    Pop-Location
}
