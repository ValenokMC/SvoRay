param(
    # A checkout of the release branch after a release (its CHANGELOG names the version).
    [Parameter(Mandatory)][string]$ReleaseRoot,
    # A checkout of main to bring the pins and the released notes into.
    [Parameter(Mandatory)][string]$MainRoot
)

# After a release from the release branch, main gets exactly two things from it, so the two do not
# drift apart: the Xray, sing-box and FreeTurn client pins in build\cores.json (only where
# release's are newer) and the CHANGELOG sections of releases main does not have yet, placed under
# main's "## Unreleased".
# What those sections list leaves main's Unreleased (a release made from main merged into release
# lists main's own entries), so nothing shows twice; what did not ship stays there, and an
# Unreleased with nothing left stays as an empty heading. Running it again changes nothing.
# Nothing else crosses: main's own unreleased work and its v2rayN pin stay as they are.

$ErrorActionPreference = 'Stop'

function Read-Text([string]$Path) { (Get-Content -LiteralPath $Path -Raw -Encoding utf8) -replace "`r`n", "`n" }

# The entries of a CHANGELOG section body: "### " headings, bullets ("- " with their indented
# continuation lines and nested bullets) and paragraphs, each with its line range and a key that
# ignores line breaks and spacing, so a bullet wrapped differently is still the same entry.
function Get-Entries([string[]]$Lines) {
    $entries = [Collections.Generic.List[object]]::new()
    $i = 0
    while ($i -lt $Lines.Count) {
        $line = $Lines[$i]
        if ($line.Trim() -eq '') { $i++; continue }
        $j = $i + 1
        if ($line -match '^#{3,} ') { $kind = 'heading' }
        elseif ($line -match '^[-*] ') {
            $kind = 'bullet'
            while ($j -lt $Lines.Count) {
                if ($Lines[$j] -match '^\s+\S') { $j++ }
                elseif ($Lines[$j].Trim() -eq '' -and $j + 1 -lt $Lines.Count -and $Lines[$j + 1] -match '^\s+\S') { $j += 2 }
                else { break }
            }
        }
        else {
            $kind = 'paragraph'
            while ($j -lt $Lines.Count -and $Lines[$j].Trim() -ne '' -and $Lines[$j] -notmatch '^(#|[-*] )') { $j++ }
        }
        $key = (($Lines[$i..($j - 1)] -join ' ') -replace '\s+', ' ').Trim()
        $entries.Add([pscustomobject]@{ Kind = $kind; Start = $i; End = $j; Key = $key })
        $i = $j
    }
    $entries
}

# Main's Unreleased body without what the released sections list: a bullet or a paragraph that
# shipped goes, and so does a "### " group once everything in it shipped (its intro line too).
# A group with something that did not ship keeps its heading and its other lines.
function Remove-Shipped([string]$Body, [Collections.Generic.HashSet[string]]$Shipped) {
    $lines = $Body -split "`n"
    # Groups: what comes before the first "### " heading, then each heading with what follows it.
    $groups = [Collections.Generic.List[object]]::new()
    $group = [Collections.Generic.List[object]]::new()
    foreach ($entry in @(Get-Entries $lines)) {
        if ($entry.Kind -eq 'heading' -and $group.Count -gt 0) { $groups.Add($group); $group = [Collections.Generic.List[object]]::new() }
        $group.Add($entry)
    }
    if ($group.Count -gt 0) { $groups.Add($group) }
    $drop = [Collections.Generic.HashSet[int]]::new()
    foreach ($members in $groups) {
        $isGroup = $members[0].Kind -eq 'heading'
        $content = @($members | Where-Object Kind -ne 'heading')
        $gone = @($content | Where-Object { $Shipped.Contains($_.Key) })
        if ($isGroup -and $content.Count -gt 0 -and $gone.Count -eq $content.Count) { $remove = $members }
        # In a group that keeps something, its other lines (an intro) stay with it.
        elseif ($isGroup) { $remove = @($gone | Where-Object Kind -eq 'bullet') }
        else { $remove = $gone }
        foreach ($entry in $remove) { for ($k = $entry.Start; $k -lt $entry.End; $k++) { [void]$drop.Add($k) } }
    }
    if ($drop.Count -eq 0) { return $Body }
    $kept = for ($k = 0; $k -lt $lines.Count; $k++) { if (-not $drop.Contains($k)) { $lines[$k] } }
    ((@($kept) -join "`n") -replace '\n{3,}', "`n`n").Trim()
}

# Pins.
$releaseManifest = Get-Content -LiteralPath (Join-Path $ReleaseRoot 'build\cores.json') -Raw | ConvertFrom-Json
$mainManifestPath = Join-Path $MainRoot 'build\cores.json'
$mainManifest = Get-Content -LiteralPath $mainManifestPath -Raw | ConvertFrom-Json
$pinsMoved = $false
foreach ($key in 'xray', 'singbox', 'freeturn') {
    $from = $releaseManifest.$key
    if (-not $from -or -not $mainManifest.$key) { continue }
    if ([version]$from.version -gt [version]$mainManifest.$key.version) {
        Write-Host "${key}: $($mainManifest.$key.version) -> $($from.version)"
        $mainManifest.$key = $from
        $pinsMoved = $true
    }
}
if ($pinsMoved) {
    [IO.File]::WriteAllText($mainManifestPath, ($mainManifest | ConvertTo-Json -Depth 5) + "`n", [Text.UTF8Encoding]::new($false))
}

# Released sections main lacks, newest first as in the file.
$releaseText = Read-Text (Join-Path $ReleaseRoot 'CHANGELOG.md')
$mainPath = Join-Path $MainRoot 'CHANGELOG.md'
$mainRaw = Get-Content -LiteralPath $mainPath -Raw -Encoding utf8
$mainText = $mainRaw -replace "`r`n", "`n"
$headings = [regex]::Matches($releaseText, '(?m)^## (\d+\.\d+\.\d+)\b.*$')
$missing = @()
for ($i = 0; $i -lt $headings.Count; $i++) {
    $version = $headings[$i].Groups[1].Value
    if ([regex]::IsMatch($mainText, "(?m)^## $([regex]::Escape($version))\b")) { break }
    $end = if ($i + 1 -lt $headings.Count) { $headings[$i + 1].Index } else { $releaseText.Length }
    $missing += $releaseText.Substring($headings[$i].Index, $end - $headings[$i].Index).Trim()
    Write-Host "CHANGELOG: adding $version"
}
if ($missing.Count -gt 0) {
    # What shipped leaves main's Unreleased.
    $shipped = [Collections.Generic.HashSet[string]]::new([StringComparer]::Ordinal)
    foreach ($section in $missing) {
        $body = @($section -split "`n" | Select-Object -Skip 1)
        foreach ($entry in @(Get-Entries $body)) { if ($entry.Kind -ne 'heading') { [void]$shipped.Add($entry.Key) } }
    }
    $unreleased = [regex]::Match($mainText, '(?m)^## Unreleased[ \t]*$')
    if ($unreleased.Success) {
        $bodyStart = $unreleased.Index + $unreleased.Length
        $next = [regex]::Match($mainText.Substring($bodyStart), '(?m)^## ')
        $bodyEnd = if ($next.Success) { $bodyStart + $next.Index } else { $mainText.Length }
        $body = $mainText.Substring($bodyStart, $bodyEnd - $bodyStart)
        $left = Remove-Shipped $body.Trim() $shipped
        if ($left -ne $body.Trim()) {
            Write-Host 'CHANGELOG: removing what shipped from Unreleased'
            $mainText = $mainText.Substring(0, $bodyStart) + "`n`n" + $(if ($left) { "$left`n`n" }) + $mainText.Substring($bodyEnd)
        }
    }
    # Below main's Unreleased (and anything else above the first released version).
    $first = [regex]::Match($mainText, '(?m)^## \d+\.\d+\.\d+\b')
    $at = if ($first.Success) { $first.Index } else { $mainText.Length }
    $prefix = $mainText.Substring(0, $at).TrimEnd() + "`n`n"
    $suffix = $mainText.Substring($at)
    $mainText = $prefix + ($missing -join "`n`n") + "`n" + $(if ($suffix) { "`n" + $suffix })
    if ($mainRaw -match "`r`n") { $mainText = $mainText -replace "`n", "`r`n" }
    [IO.File]::WriteAllText($mainPath, $mainText, [Text.UTF8Encoding]::new($true))
}
exit 0
