[CmdletBinding()]
param()
$ErrorActionPreference = 'Stop'
$root = Split-Path $PSScriptRoot -Parent
$build = Join-Path $root 'builds/Windows'
$output = Join-Path $root 'builds/HXLS-Next-Windows.zip'
$temp = "$output.$([guid]::NewGuid().ToString('N')).tmp"
$parts = 'HxlsNext.exe','UnityPlayer.dll','UnityCrashHandler64.exe','D3D12','HxlsNext_Data','MonoBleedingEdge'
$examples = 'lantern-bay','prism-bay','tidegate','bellport','breakwater','skyreach','crosswind','moonhook','quay-drill','forkwatch'
Add-Type -AssemblyName System.IO.Compression.FileSystem

# Refuse links before walking a directory, including in an incremental build.
function Get-PlayerFiles([IO.FileSystemInfo] $Item) {
    if ($Item.Attributes -band [IO.FileAttributes]::ReparsePoint) { throw "Linked package input: $Item" }
    if (!$Item.PSIsContainer) { return $Item }
    foreach ($child in Get-ChildItem -LiteralPath $Item.FullName -Force) { Get-PlayerFiles $child }
}

# Unity 6000.3 Windows Mono build. Review new asset or plugin paths before distribution.
$runtime = @(
    '^(HxlsNext\.exe|UnityPlayer\.dll|UnityCrashHandler64\.exe|D3D12/D3D12Core\.dll)$',
    '^HxlsNext_Data/(app\.info|boot\.config|globalgamemanagers|level0|RuntimeInitializeOnLoads\.json|ScriptingAssemblies\.json)$',
    '^HxlsNext_Data/(globalgamemanagers|resources|sharedassets0)\.assets(\.resS)?$',
    '^HxlsNext_Data/Resources/(unity default resources|unity_builtin_extra)$',
    '^HxlsNext_Data/Plugins/x86_64/lib_burst_generated\.dll$',
    '^HxlsNext_Data/Managed/(Unity(Engine)?(\.[\w.]+)?|System(\.[\w.]+)?|mscorlib|netstandard|Mono\.Security|Newtonsoft\.Json)\.dll$',
    '^MonoBleedingEdge/EmbedRuntime/(mono-2\.0-bdwgc|MonoPosixHelper)\.dll$',
    '^MonoBleedingEdge/etc/mono/(browscap\.ini|config|mconfig/config\.xml)$',
    '^MonoBleedingEdge/etc/mono/(2\.0|4\.0|4\.5)/(Browsers/Compat\.browser|DefaultWsdlHelpGenerator\.aspx|machine\.config|settings\.map|web\.config)$'
) -join '|'
# Only the explicitly reviewed asmdefs in this revision may contribute project DLLs.
# Missing output must fail even when Unity left a partial build directory.
$registry = Get-Content -LiteralPath "$root/tools/acceptance/runtime.json" -Raw -Encoding UTF8 | ConvertFrom-Json
$expected = [Collections.Generic.HashSet[string]]::new([StringComparer]::Ordinal)
$required = 'Hxls.Content','Hxls.Simulation','Hxls.Player'
foreach ($property in $registry.PSObject.Properties) {
    $definition = Join-Path $root $property.Value
    if (-not (Test-Path -LiteralPath $definition -PathType Leaf)) { continue }
    $assembly = Get-Content -LiteralPath $definition -Raw -Encoding UTF8 | ConvertFrom-Json
    if ($assembly.name -cne $property.Name) { throw "Invalid assembly name: $definition" }
    [void]$expected.Add("HxlsNext_Data/Managed/$($assembly.name).dll")
    $required += @($assembly.references | Where-Object { $_ -clike 'Hxls.*' })
}
foreach ($name in $required) {
    if (-not $expected.Contains("HxlsNext_Data/Managed/$name.dll")) { throw "Missing runtime definition: $name" }
}
foreach ($directory in 'builds','builds/Windows','docs','examples') {
    if ((Get-Item -LiteralPath "$root/$directory").Attributes -band [IO.FileAttributes]::ReparsePoint) {
        throw "Linked package directory: $directory"
    }
}
try {
    $zip = [IO.Compression.ZipFile]::Open($temp, 'Create')
    try {
        foreach ($part in $parts) {
            $item = Get-Item -LiteralPath (Join-Path $build $part)
            foreach ($file in Get-PlayerFiles $item) {
                $entry = $file.FullName.Substring($build.Length + 1).Replace('\','/')
                if ($entry -match 'DoNotShip|[.](pdb|log|tmp)$') { continue }
                if ($expected.Remove($entry)) {
                    $metadata = [Text.Encoding]::UTF8.GetString([IO.File]::ReadAllBytes($file.FullName))
                    if ($metadata -match '([a-z]:[\\/]|\\\\)[^\x00\r\n]+\.pdb\x00') {
                        throw "Local symbol path in $entry. Rebuild with tools/unity.ps1 Build."
                    }
                } elseif ($entry -cnotmatch $runtime) { throw "Unexpected runtime file: $entry" }
                [void][IO.Compression.ZipFileExtensions]::CreateEntryFromFile($zip,$file.FullName,$entry)
            }
        }
        if ($expected.Count) { throw "Missing runtime files: $($expected -join ', ')" }
        $guide = Get-PlayerFiles (Get-Item -LiteralPath "$root/docs/play.txt")
        [void][IO.Compression.ZipFileExtensions]::CreateEntryFromFile($zip,$guide.FullName,'ReadMe.txt')
        foreach ($name in $examples) {
            $entry = "examples/$name.json"
            $sample = Get-PlayerFiles (Get-Item -LiteralPath "$root/$entry")
            $source = Get-Content -LiteralPath $sample.FullName -Raw -Encoding UTF8
            if (($source | ConvertFrom-Json).id -cne "examples:$name" -or $source -match 'local:|[a-z]:[\\/]') {
                throw "Expected a public example: $entry"
            }
            [void][IO.Compression.ZipFileExtensions]::CreateEntryFromFile($zip,$sample.FullName,$entry)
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
