[CmdletBinding()]
param()
$ErrorActionPreference = 'Stop'
Push-Location (Split-Path $PSScriptRoot -Parent)
try {
    dotnet restore HxlsNext.sln --locked-mode
    if ($LASTEXITCODE) { throw 'Restore failed. Check SDK, sources and lock files.' }
    dotnet build HxlsNext.sln -c Release --no-restore
    if ($LASTEXITCODE) { throw 'Build failed.' }
    dotnet test HxlsNext.sln -c Release --no-build
    if ($LASTEXITCODE) { throw 'Tests failed.' }
    foreach ($stage in Get-ChildItem content/base/stages/*.json) {
        dotnet run -c Release --project tools/Sim --no-build -- $stage.FullName --validate
        if ($LASTEXITCODE) { throw "Stage validation failed: $stage" }
    }
    $demo = dotnet run -c Release --project tools/Sim --no-build -- content/base/stages/tideway.json 21 24
    $demo
    if ($LASTEXITCODE -or $demo[-1] -ne 'Victory  tick=393  defeated=8  health=3') { throw 'Demo replay failed.' }
    $junction = dotnet run -c Release --project tools/Sim --no-build -- content/base/stages/twinwake.json gate west east
    $junction
    if ($LASTEXITCODE -or $junction[-2] -ne 'wave=2  spawned=11  blocked=7' -or
        $junction[-1] -ne 'Victory  tick=594  defeated=11  health=3') { throw 'Twinwake replay changed.' }
    $example = dotnet run -c Release --project tools/Sim --no-build -- examples/lantern-bay.json 18 29
    $example
    if ($LASTEXITCODE -or $example[-1] -ne 'Victory  tick=551  defeated=10  health=2') {
        throw 'Lantern Bay replay changed.'
    }
    $sketch = dotnet run -c Release --project tools/Sim --no-build -- examples/prism-bay.json gate tower1 tower2
    $sketch
    if ($LASTEXITCODE -or $sketch[-2] -ne 'wave=1  spawned=6  blocked=5' -or
        $sketch[-1] -ne 'Victory  tick=334  defeated=5  health=2') { throw 'Prism Bay preview changed.' }
    $plan = dotnet run -c Release --project tools/Sim --no-build -- examples/bellport.json gate north south
    $plan
    if ($LASTEXITCODE -or $plan[-2] -ne 'wave=2  spawned=11  blocked=8' -or
        $plan[-1] -ne 'Victory  tick=801  defeated=10  health=3') { throw 'Bellport schedule changed.' }
    $sky = dotnet run -c Release --project tools/Sim --no-build -- examples/skyreach.json gate west east
    $sky
    if ($LASTEXITCODE -or $sky[-2] -ne 'wave=2  spawned=16  blocked=6' -or
        $sky[-1] -ne 'Victory  tick=984  defeated=16  health=5') { throw 'Skyreach air routes changed.' }
    $patterns = dotnet run -c Release --project tools/Sim --no-build -- examples/breakwater.json gate west east
    $patterns
    if ($LASTEXITCODE -or $patterns[-2] -ne 'wave=1  spawned=24  blocked=10' -or
        $patterns[-1] -ne 'Victory  tick=1070  defeated=24  health=5') { throw 'Breakwater formations changed.' }
    $gate = dotnet run -c Release --project tools/Sim --no-build -- examples/tidegate.json gate tower
    $gate
    if ($LASTEXITCODE -or $gate[-2] -ne 'wave=1  spawned=2  blocked=2' -or
        $gate[-1] -ne 'Victory  tick=160  defeated=2  health=2') { throw 'Tidegate deployment changed.' }
    $duel = dotnet run -c Release --project tools/Sim --no-build -- examples/tidegate.json gate=base:guard tower=base:watch
    $duel
    if ($LASTEXITCODE -or $duel[-1] -ne 'Victory  tick=160  defeated=2  health=2') { throw 'Alternate roster failed.' }
} finally {
    Pop-Location
}
