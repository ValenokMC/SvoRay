param(
    # A checkout of the release branch after a release (its CHANGELOG names the version).
    [Parameter(Mandatory)][string]$ReleaseRoot,
    # A checkout of main to bring the pins and the released notes into.
    [Parameter(Mandatory)][string]$MainRoot
)

# After a release from the release branch, main gets exactly two things from it, so the two do not
# drift apart: the Xray and sing-box pins in build\cores.json (only where release's are newer) and
# the CHANGELOG sections of releases main does not have yet, placed under main's "## Unreleased".
# Nothing else crosses: main's own unreleased work and its v2rayN pin stay as they are (a v2rayN
# update that shipped from release reaches main by the upstream sync bot's own pull request).

$ErrorActionPreference = 'Stop'

function Read-Text([string]$Path) { (Get-Content -LiteralPath $Path -Raw -Encoding utf8) -replace "`r`n", "`n" }

# Pins.
$releaseManifest = Get-Content -LiteralPath (Join-Path $ReleaseRoot 'build\cores.json') -Raw | ConvertFrom-Json
$mainManifestPath = Join-Path $MainRoot 'build\cores.json'
$mainManifest = Get-Content -LiteralPath $mainManifestPath -Raw | ConvertFrom-Json
$pinsMoved = $false
foreach ($key in 'xray', 'singbox') {
    $from = $releaseManifest.$key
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
