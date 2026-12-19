[CmdletBinding()]
param()
$ErrorActionPreference = 'Stop'
$root = Split-Path $PSScriptRoot -Parent
$build = Join-Path $root 'builds/Windows'
$output = Join-Path $root 'builds/HXLS-Next-Windows.zip'
$temp = "$output.$([guid]::NewGuid().ToString('N')).tmp"
$parts = 'HxlsNext.exe','UnityPlayer.dll','UnityCrashHandler64.exe','D3D12','HxlsNext_Data','MonoBleedingEdge'
Add-Type -AssemblyName System.IO.Compression.FileSystem

# Package only Windows runtime files. Keep saves, logs and Unity's DoNotShip folder out.
try {
    $zip = [IO.Compression.ZipFile]::Open($temp, 'Create')
    try {
        foreach ($part in $parts) {
            $item = Get-Item -LiteralPath (Join-Path $build $part)
            $files = if ($item.PSIsContainer) { Get-ChildItem -LiteralPath $item.FullName -Recurse -File } else { $item }
            foreach ($file in $files) {
                $entry = $file.FullName.Substring($build.Length + 1).Replace('\','/')
                if ($entry -match 'DoNotShip|[.](pdb|log|tmp)$') { continue }
                [void][IO.Compression.ZipFileExtensions]::CreateEntryFromFile($zip,$file.FullName,$entry)
            }
        }
        [void][IO.Compression.ZipFileExtensions]::CreateEntryFromFile($zip,(Join-Path $root 'docs/play.txt'),'ReadMe.txt')
        foreach ($example in 'examples/lantern-bay.json','examples/prism-bay.json','examples/tidegate.json','examples/bellport.json','examples/breakwater.json','examples/skyreach.json','examples/crosswind.json') {
            [void][IO.Compression.ZipFileExtensions]::CreateEntryFromFile($zip,(Join-Path $root $example),$example)
        }
    } finally {
        $zip.Dispose()
    }
    if (Test-Path -LiteralPath $output) { [IO.File]::Replace($temp,$output,[System.Management.Automation.Language.NullString]::Value) }
    else { [IO.File]::Move($temp,$output) }
    Get-FileHash -LiteralPath $output -Algorithm SHA256 | Format-List Path,Hash
} finally {
    if (Test-Path -LiteralPath $temp) { Remove-Item -LiteralPath $temp }
}
