param(
    [Parameter(Mandatory)][string]$Version,
    [Parameter(Mandatory)][string]$OutFile,
    # The checkout being released (the Release workflow runs main's copy of this script on it).
    [string]$Root = (Join-Path $PSScriptRoot '..'),
    # The CHANGELOG to read; by default the one in Root. The Release workflow passes a copy in
    # which Set-ChangelogVersion.ps1 has already named the "## Unreleased" section.
    [string]$Changelog
)

# Release notes for SvoRay <version>: docs\RELEASE_NOTES_<version>_RU.md when someone wrote one,
# otherwise that version's CHANGELOG.md section, which has to exist.

$ErrorActionPreference = 'Stop'
$projectRoot = [System.IO.Path]::GetFullPath($Root)
if (-not $Changelog) { $Changelog = Join-Path $projectRoot 'CHANGELOG.md' }
$written = Join-Path $projectRoot "docs\RELEASE_NOTES_$($Version)_RU.md"
if (Test-Path -LiteralPath $written -PathType Leaf) {
    Copy-Item -LiteralPath $written -Destination $OutFile -Force
    return
}

$text = (Get-Content -LiteralPath $Changelog -Raw -Encoding utf8) -replace "`r`n", "`n"
$start = [regex]::Match($text, "(?m)^## $([regex]::Escape($Version))\b.*$")
if (-not $start.Success) {
    # Taking "Unreleased" here would publish notes that stay unreleased in the file, and the next
    # release would carry them again. The Release workflow names the section first
    # (Set-ChangelogVersion.ps1); by hand, rename it before releasing.
    throw "CHANGELOG.md has no '## $Version' section. Run build\Set-ChangelogVersion.ps1, or rename '## Unreleased' to '## $Version $([char]0x2014) <date>'."
}
$rest = $text.Substring($start.Index + $start.Length)
$next = [regex]::Match($rest, '(?m)^## ')
$body = if ($next.Success) { $rest.Substring(0, $next.Index) } else { $rest }
if ([string]::IsNullOrWhiteSpace($body)) {
    $body = "`nCore and maintenance update.`n`nОбновление ядер и технические исправления."
}

$notes = "# SvoRay $Version`n`n" + $body.Trim() + "`n`n" +
    "SvoRay offers this update by itself. Installer checksums: ``SHA256SUMS.txt``.`n`n" +
    "SvoRay предложит это обновление сам. Контрольные суммы установщиков: ``SHA256SUMS.txt``.`n"
Set-Content -LiteralPath $OutFile -Value $notes -Encoding utf8 -NoNewline
