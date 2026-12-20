#requires -Version 7.0
[CmdletBinding()]
param()

# Offline check for this repository's inline Markdown links. No product outputs.
$ErrorActionPreference = 'Stop'
$root = Split-Path -Parent $PSScriptRoot
$start = 'docs/README.md'
$failures = [Collections.Generic.List[string]]::new()
$paths = [Collections.Generic.HashSet[string]]::new([StringComparer]::Ordinal)
$pages = @{}
$links = [Collections.Generic.List[object]]::new()

# Include new files during authoring. Git supplies exact spelling and excludes ignored outputs.
$files = git --no-optional-locks -C $root -c core.quotepath=false ls-files --cached --others --exclude-standard
if ($LASTEXITCODE) { throw 'Cannot list repository files with Git.' }
foreach ($path in $files) {
    $part = $path
    while ($part -and $paths.Add($part)) {
        $part = $part.Substring(0, [Math]::Max(0, $part.LastIndexOf('/')))
    }
}
foreach ($required in 'AGENTS.md', 'README.md', $start) {
    if (!$paths.Contains($required) -or ![IO.File]::Exists((Join-Path $root $required))) {
        throw "Missing $required"
    }
}

foreach ($page in $files) {
    if ($page -cnotin 'AGENTS.md', 'README.md' -and $page -cnotmatch '^docs/.+\.md$') { continue }
    $source = Join-Path $root $page
    if (![IO.File]::Exists($source)) { continue }
    $ids = [Collections.Generic.HashSet[string]]::new([StringComparer]::Ordinal)
    $pages[$page] = @{ Ids = $ids; Out = [Collections.Generic.List[string]]::new() }
    $fence = $null
    $number = 0
    foreach ($line in [IO.File]::ReadLines($source)) {
        $number++
        if ($fence) {
            if ($line -match $fence) { $fence = $null }
            continue
        }
        if ($line -match '^ {0,3}(`{3,}|~{3,})') {
            $fence = '^ {0,3}' + $Matches[1][0] + '{' + $Matches[1].Length + ',}\s*$'
            continue
        }
        $where = "$page($number)"
        $text = $line -replace '`[^`]*`', ''
        foreach ($anchor in [regex]::Matches($text, '<a\s+id="([^"]+)"')) {
            if (!$ids.Add($anchor.Groups[1].Value)) { $failures.Add("$where duplicate anchor $anchor") }
        }
        if ($text -match '^#{1,6}\s+(.+)$') {
            $title = $Matches[1].Trim().ToLowerInvariant() -replace '[^\p{L}\p{M}\p{N} _-]', ''
            [void]$ids.Add($title.Replace(' ', '-'))
        }
        foreach ($match in [regex]::Matches($text, '\]\(([^)]*)\)')) {
            $href = $match.Groups[1].Value.Trim()
            if ($href -match '^(https?://|mailto:)') { continue }
            $links.Add(@{ Page = $page; At = $where; Href = $href })
        }
    }
    if ($fence) { $failures.Add("$page unclosed code fence") }
}

$lengths = @{}
foreach ($link in $links) {
    $where = "$($link.At) $($link.Href)"
    $parts = $link.Href.Split('#', 2)
    $path = [uri]::UnescapeDataString($parts[0])
    $id = [uri]::UnescapeDataString([string]$parts[1])
    if (!$link.Href -or $path -match '[:\\]' -or $path.StartsWith('/')) {
        $failures.Add("$where expected repository-relative path")
        continue
    }
    $target = $link.Page
    if ($path) {
        $dir = [IO.Path]::GetDirectoryName((Join-Path $root $link.Page))
        $full = [IO.Path]::GetFullPath($path, $dir)
        $target = [IO.Path]::GetRelativePath($root, $full).Replace('\', '/').TrimEnd('/')
    }
    if (!$paths.Contains($target) -or !(Test-Path -LiteralPath (Join-Path $root $target))) {
        $failures.Add("$where missing, ignored, outside repository or wrong case")
        continue
    }
    if ($pages.ContainsKey($target)) { $pages[$link.Page].Out.Add($target) }
    if (!$id) { continue }
    if ($id -cmatch '^L(\d+)(?:-L?(\d+))?$' -and [IO.File]::Exists((Join-Path $root $target))) {
        $first = [int]$Matches[1]
        $last = if ($Matches[2]) { [int]$Matches[2] } else { $first }
        if (!$lengths.ContainsKey($target)) {
            $lengths[$target] = [IO.File]::ReadAllLines((Join-Path $root $target)).Length
        }
        if ($first -lt 1 -or $last -lt $first -or $last -gt $lengths[$target]) {
            $failures.Add("$where invalid line range")
        }
    } elseif (!$pages.ContainsKey($target) -or !$pages[$target].Ids.Contains($id)) {
        $failures.Add("$where missing anchor")
    }
}

# Every Markdown page in docs/ must be discoverable without leaving docs/.
foreach ($entry in 'AGENTS.md', 'README.md') {
    if ($start -cnotin $pages[$entry].Out) { $failures.Add("$entry missing link to $start") }
}
$pending = [Collections.Generic.Queue[string]]::new()
$seen = [Collections.Generic.HashSet[string]]::new([StringComparer]::Ordinal)
$pending.Enqueue($start)
while ($pending.Count) {
    $page = $pending.Dequeue()
    if (!$seen.Add($page)) { continue }
    foreach ($next in $pages[$page].Out) {
        if ($next.StartsWith('docs/')) { $pending.Enqueue($next) }
    }
}
foreach ($page in $pages.Keys) {
    if ($page.StartsWith('docs/') -and !$seen.Contains($page)) { $failures.Add("$page unreachable from $start") }
}

if ($failures.Count) { throw ($failures -join [Environment]::NewLine) }
Write-Output "Docs OK. $($pages.Count) pages, $($links.Count) local links, $($seen.Count) reachable under docs/."
