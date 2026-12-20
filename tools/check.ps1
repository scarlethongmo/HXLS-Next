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
    foreach ($stage in Get-ChildItem content/base/stages/*.json,examples/*.json -Exclude package.json) {
        dotnet run -c Release --project tools/Sim --no-build -- $stage.FullName --validate
        if ($LASTEXITCODE) { throw "Stage validation failed: $stage" }
    }
    # Current roster: Beacon and Watch wind up for 2 and 4 ticks. CombatReplayTests
    # compares the first lock/hit and the original G1 outcomes on the same inputs.
    $demo = dotnet run -c Release --project tools/Sim --no-build -- content/base/stages/tideway.json 21 24
    $demo
    if ($LASTEXITCODE -or $demo[-1] -ne 'Victory  tick=395  defeated=8  health=3') { throw 'Demo replay failed.' }
    $junction = dotnet run -c Release --project tools/Sim --no-build -- content/base/stages/twinwake.json gate west east
    $junction
    # Runner 11 passes at tick 561 before the hit on 10 frees the gate at 563.
    if ($LASTEXITCODE -or $junction[-2] -ne 'wave=2  spawned=11  blocked=10' -or
        $junction[-1] -ne 'Victory  tick=665  defeated=10  health=2') { throw 'Twinwake replay changed.' }
    $example = dotnet run -c Release --project tools/Sim --no-build -- examples/lantern-bay.json 18 29
    $example
    if ($LASTEXITCODE -or $example[-1] -ne 'Victory  tick=553  defeated=10  health=2') {
        throw 'Lantern Bay replay changed.'
    }
    $sketch = dotnet run -c Release --project tools/Sim --no-build -- examples/prism-bay.json gate tower1 tower2
    $sketch
    if ($LASTEXITCODE -or $sketch[-2] -ne 'wave=1  spawned=6  blocked=5' -or
        $sketch[-1] -ne 'Victory  tick=336  defeated=5  health=2') { throw 'Prism Bay preview changed.' }
    $plan = dotnet run -c Release --project tools/Sim --no-build -- examples/bellport.json gate north south
    $plan
    if ($LASTEXITCODE -or $plan[-2] -ne 'wave=2  spawned=11  blocked=10' -or
        $plan[-1] -ne 'Victory  tick=805  defeated=10  health=3') { throw 'Bellport schedule changed.' }
    $sky = dotnet run -c Release --project tools/Sim --no-build -- examples/skyreach.json gate west east
    $sky
    if ($LASTEXITCODE -or $sky[-2] -ne 'wave=2  spawned=16  blocked=6' -or
        $sky[-1] -ne 'Victory  tick=988  defeated=16  health=5') { throw 'Skyreach air routes changed.' }
    $patterns = dotnet run -c Release --project tools/Sim --no-build -- examples/breakwater.json gate west east
    $patterns
    if ($LASTEXITCODE -or $patterns[-2] -ne 'wave=1  spawned=24  blocked=11' -or
        $patterns[-1] -ne 'Victory  tick=1072  defeated=24  health=5') { throw 'Breakwater formations changed.' }
    $gate = dotnet run -c Release --project tools/Sim --no-build -- examples/tidegate.json gate tower
    $gate
    if ($LASTEXITCODE -or $gate[-2] -ne 'wave=1  spawned=2  blocked=2' -or
        $gate[-1] -ne 'Victory  tick=162  defeated=2  health=2') { throw 'Tidegate deployment changed.' }
    $duel = dotnet run -c Release --project tools/Sim --no-build -- examples/tidegate.json gate=base:guard tower=base:watch
    $duel
    if ($LASTEXITCODE -or $duel[-2] -ne 'wave=1  spawned=2  blocked=2' -or
        $duel[-1] -ne 'Victory  tick=164  defeated=2  health=2') { throw 'Alternate roster failed.' }
    # Sim returns 1 for a completed defeat and 2 for a usage or content error.
    $loss = dotnet run -c Release --project tools/Sim --no-build -- examples/crosswind.json gate tower
    $loss
    if ($LASTEXITCODE -ne 1 -or $loss[-2] -ne 'wave=1  spawned=6  blocked=2' -or
        $loss[-1] -ne 'Defeat  tick=334  defeated=1  health=0') { throw 'Crosswind loss changed.' }
    $crosswind = dotnet run -c Release --project tools/Sim --no-build -- examples/crosswind.json gate=base:guard tower=base:watch
    $crosswind
    if ($LASTEXITCODE -or $crosswind[-2] -ne 'wave=1  spawned=6  blocked=2' -or
        $crosswind[-1] -ne 'Victory  tick=316  defeated=2  health=1') { throw 'Crosswind mixed enemies changed.' }
    # This workshop exercise must finish with either layout. Balance changes may flip the result.
    function Test-MoonhookRun([string[]]$Slots) {
        $output = dotnet run -c Release --project tools/Sim --no-build -- examples/moonhook.json @Slots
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
    $forkwatch = dotnet run -c Release --project tools/Sim --no-build -- examples/forkwatch.json platform1=base:beacon
    $forkwatch
    if ($LASTEXITCODE -or $forkwatch[-2] -ne 'wave=1  spawned=4  blocked=0' -or
        $forkwatch[-1] -ne 'Victory  tick=354  defeated=2  health=1') { throw 'Forkwatch free replay changed.' }
} finally {
    Pop-Location
}
