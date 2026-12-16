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
    dotnet run -c Release --project tools/Sim --no-build -- content/base/stages/tideway.json 21 24
    if ($LASTEXITCODE) { throw 'Demo replay failed.' }
    $example = dotnet run -c Release --project tools/Sim --no-build -- examples/lantern-bay.json 18 29
    $example
    if ($LASTEXITCODE -or $example[-1] -ne 'Victory  tick=551  defeated=10  health=2') {
        throw 'Lantern Bay replay changed.'
    }
} finally {
    Pop-Location
}
