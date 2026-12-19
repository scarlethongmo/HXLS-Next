[CmdletBinding()]
param(
    [ValidateSet('Validate','Test','Build','Smoke','Preview','Studio')]
    [string] $Task = 'Validate',
    [string] $Editor = $env:UNITY_EDITOR,
    [switch] $English,
    [switch] $Headless,
    [int] $StudioWidth = 1440,
    [int] $StudioHeight = 900
)
$ErrorActionPreference = 'Stop'
$root = Split-Path $PSScriptRoot -Parent
$project = Join-Path $root 'unity'
$version = ((Get-Content "$project/ProjectSettings/ProjectVersion.txt" -TotalCount 1) -split ' ')[1]
$logs = Join-Path $root 'local'
New-Item -ItemType Directory -Force -Path $logs | Out-Null
$log = Join-Path $logs "$Task.log"
$results = Join-Path $logs 'EditMode.xml'
if ($Task -in 'Smoke','Preview','Studio') {
    $program = Join-Path $root 'builds/Windows/HxlsNext.exe'
    if (!(Test-Path -LiteralPath $program)) { throw 'Build the Windows player first.' }
    $arguments = @('-batchmode','-nographics','-hxlsSmoke')
    if ($Task -eq 'Preview') {
        $arguments = @('-force-d3d11','-screen-width','1080','-screen-height','675','-screen-fullscreen','0','-hxlsSmoke','-hxlsPreview')
    } elseif ($Task -eq 'Studio') {
        if ($StudioWidth -lt 1 -or $StudioHeight -lt 1) { throw 'Window dimensions must be positive.' }
        $arguments = @('-force-d3d11','-screen-width',$StudioWidth,'-screen-height',$StudioHeight,'-screen-fullscreen','0','-hxlsStudioSmoke','-hxlsPreview')
    }
    if ($Task -eq 'Studio' -and $Headless) { $arguments = @('-batchmode','-nographics','-hxlsStudioSmoke') }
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
$process = Start-Process -FilePath $program -ArgumentList $arguments -WorkingDirectory $root -WindowStyle Hidden -PassThru
$timeout = if ($Task -in 'Smoke','Preview','Studio') { 60000 } else { 1800000 }
if (!$process.WaitForExit($timeout)) { throw "$Task timed out. Inspect PID $($process.Id) and $log" }
if ($process.ExitCode -ne 0) {
    if (Test-Path $log) { Get-Content $log -Tail 30 }
    throw "$Task failed with exit code $($process.ExitCode). See $log"
}
if ($Task -eq 'Test') {
    if ((Get-Item $results).LastWriteTimeUtc -lt $started) { throw 'Test results are stale.' }
    $summary = ([xml](Get-Content $results -Raw)).'test-run'
    if ([int]$summary.passed -lt 1 -or $summary.result -ne 'Passed') { throw "Check $results" }
    Write-Host "Passed $($summary.passed) EditMode tests."
} else {
    $marker = @{Validate='HXLS_VALID'; Build='HXLS_BUILT'; Smoke='HXLS_SMOKE Victory tick=395 defeated=8 health=3'; Preview='HXLS_PREVIEW'; Studio='HXLS_STUDIO Passed'}[$Task]
    if (!(Select-String -Path $log -Pattern $marker -SimpleMatch -Quiet)) { throw "Missing $marker in $log" }
    if ($Task -eq 'Studio' -and !(Select-String -Path $log -Pattern 'HXLS_CATALOG Passed' -SimpleMatch -Quiet)) {
        throw "Map library regression did not pass. See $log"
    }
    if ($Task -eq 'Studio' -and !(Select-String -Path $log -Pattern 'HXLS_IMPORT Passed' -SimpleMatch -Quiet)) {
        throw "Import test did not pass. Check examples/lantern-bay.json and $log"
    }
    if ($Task -eq 'Studio' -and !(Select-String -Path $log -Pattern 'HXLS_TWINWAKE Passed' -SimpleMatch -Quiet)) {
        throw "Twinwake regression did not pass. See $log"
    }
    if ($Task -eq 'Studio' -and !(Select-String -Path $log -Pattern 'HXLS_SITES Passed' -SimpleMatch -Quiet)) {
        throw "Site editing or playtest did not pass. See $log"
    }
    if ($Task -eq 'Studio' -and !(Select-String -Path $log -Pattern 'HXLS_PLAN Passed' -SimpleMatch -Quiet)) {
        throw "Route planning or wave timing did not pass. See $log"
    }
    if ($Task -eq 'Studio' -and !(Select-String -Path $log -Pattern 'HXLS_PATTERN Passed' -SimpleMatch -Quiet)) {
        throw "Wave preset editing or Breakwater replay did not pass. See $log"
    }
    if ($Task -eq 'Studio') {
        foreach ($expected in 'HXLS_ENEMIES Passed types=4 groups=4 version=7',
            'HXLS_CROSSWIND Passed enemies=4 defeat=334 victory=316') {
            if (!(Select-String -Path $log -Pattern $expected -SimpleMatch -Quiet)) { throw "Missing $expected in $log" }
        }
    }
    if ($Task -eq 'Studio' -and !(Select-String -Path $log -Pattern 'HXLS_AIR Passed' -SimpleMatch -Quiet)) {
        throw "Air route editing or Skyreach replay did not pass. See $log"
    }
    if ($Task -eq 'Studio' -and !(Select-String -Path $log -Pattern 'HXLS_SKETCH Passed' -SimpleMatch -Quiet)) {
        throw "Free road creation did not pass. See $log"
    }
    if ($Task -eq 'Studio' -and !(Select-String -Path $log -Pattern 'HXLS_PRISM_IMPORT Passed' -SimpleMatch -Quiet)) {
        throw "Free road example does not match the studio. Check examples/prism-bay.json and $log"
    }
    if ($Task -eq 'Studio' -and (!(Select-String -Path $log -Pattern 'HXLS_LOADOUT Passed' -SimpleMatch -Quiet) -or
        @(Select-String -Path $log -Pattern 'HXLS_DOCKS Passed' -SimpleMatch).Count -lt 3)) {
        throw "Missing deployment or workbench checks. See $log"
    }
    $pictures = @()
    if ($Task -eq 'Preview') { $pictures = @('tideway') }
    if ($Task -eq 'Studio' -and !$Headless) {
        $pictures = @('studio-home', 'studio-home-twinwake', 'studio-folders', 'studio', 'studio-import', 'studio-new', 'studio-error', 'studio-library', 'studio-trial',
            'studio-large', 'lantern-bay', 'studio-twinwake', 'twinwake-deploy', 'twinwake',
            'studio-suggest', 'studio-gate-bend', 'studio-gate', 'studio-gate-slide', 'studio-clearance', 'studio-sites', 'deploy-ground', 'deploy-platform', 'deploy-full', 'tidegate',
            'studio-plan', 'studio-trace', 'studio-waves', 'bellport',
            'studio-first-flight', 'studio-air-library', 'first-flight',
            'studio-air', 'studio-air-waves', 'skyreach', 'skyreach-deploy', 'skyreach-hit',
            'studio-patterns', 'studio-scatter', 'breakwater-pairs', 'breakwater-alternating', 'breakwater-scatter',
            'studio-enemies', 'studio-enemies-air', 'studio-enemy-switch', 'studio-enemy-road',
            'studio-roads', 'studio-unfinished', 'studio-sketch', 'studio-junction', 'prism-bay')
    }
    foreach ($picture in $pictures) {
        $file = Get-Item "$logs/$picture.png"
        if ($file.LastWriteTimeUtc -lt $started) { throw "Stale image: $picture" }
        Add-Type -AssemblyName System.Drawing
        $bitmap = [Drawing.Bitmap]::FromFile($file.FullName)
        try {
            if ($Task -eq 'Studio' -and ($bitmap.Width -ne $StudioWidth -or $bitmap.Height -ne $StudioHeight)) {
                throw "Requested ${StudioWidth}x${StudioHeight}, captured $($bitmap.Width)x$($bitmap.Height). Check the display size."
            }
            $colors = [Collections.Generic.HashSet[int]]::new()
            for ($y = 200; $y -lt [Math]::Min(480,$bitmap.Height); $y += 8) {
                for ($x = 280; $x -lt [Math]::Min(800,$bitmap.Width); $x += 8) {
                    [void]$colors.Add($bitmap.GetPixel($x, $y).ToArgb())
                }
            }
            if ($colors.Count -lt 8) { throw 'Preview has no visible board. Check graphics support.' }
        } finally {
            $bitmap.Dispose()
        }
    }
    if (($Task -in 'Smoke','Preview','Studio') -and (Select-String -Path $log -Pattern 'Exception:|Assertion failed|Error:' -Quiet)) {
        throw "Runtime errors in $log"
    }
    Write-Host "$Task OK. $log"
}
