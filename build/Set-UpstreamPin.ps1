param(
    [Parameter(Mandatory)][string]$From,
    [Parameter(Mandatory)][string]$To,
    [Parameter(Mandatory)][string]$Url,
    [Parameter(Mandatory)][ValidatePattern('^[0-9a-f]{64}$')][string]$Sha256,
    # The checkout to change; by default the one this script is in. The upstream sync bot runs
    # main's copy against a checkout of the release branch.
    [string]$Root = (Join-Path $PSScriptRoot '..'),
    # Also add "Updated to v2rayN <To>" under the CHANGELOG's "## Unreleased" > "### Upstream", for
    # a replay that ships by itself (the Release workflow gives that section its version).
    [switch]$Changelog,
    # The v2rayN version users run now, for the line's "was": the latest release's pin. From when
    # it is not given.
    [string]$Was
)

# Moves the v2rayN pin to a new upstream release once its code is in src/: the bundle in
# build\cores.json and the version shown in the READMEs. Used by the upstream sync bot for a clean
# replay and after Claude resolved the conflicts of one.

$ErrorActionPreference = 'Stop'
$projectRoot = [System.IO.Path]::GetFullPath($Root)
if ($Url -notlike 'https://github.com/2dust/v2rayN/releases/download/*') {
    throw "Not an official v2rayN download: $Url"
}
if ($To -notmatch '^\d+\.\d+\.\d+$' -or $From -notmatch '^\d+\.\d+\.\d+$') { throw "Not v2rayN versions: $From -> $To" }
if (-not $Was) { $Was = $From }
if ($Was -notmatch '^\d+\.\d+\.\d+$') { throw "Not a v2rayN version: $Was" }

$manifestPath = Join-Path $projectRoot 'build\cores.json'
$manifest = Get-Content -LiteralPath $manifestPath -Raw | ConvertFrom-Json
$manifest.v2rayN = [pscustomobject]@{ version = $To; url = $Url; sha256 = $Sha256 }
[IO.File]::WriteAllText($manifestPath, ($manifest | ConvertTo-Json -Depth 5) + "`n", [Text.UTF8Encoding]::new($false))

foreach ($name in 'README.md', 'README_RU.md') {
    $path = Join-Path $projectRoot $name
    $bytes = [IO.File]::ReadAllBytes($path)
    # README_RU.md starts with a BOM and README.md does not; each keeps what it has.
    $hasBom = $bytes.Length -ge 3 -and $bytes[0] -eq 0xEF -and $bytes[1] -eq 0xBB -and $bytes[2] -eq 0xBF
    $text = [IO.File]::ReadAllText($path)
    # Only the version that follows a mention of v2rayN on the same line (text, badge, link).
    $text = [regex]::Replace($text, '(?<=v2rayN[^\r\n]{0,80}?)' + [regex]::Escape($From), $To)
    [IO.File]::WriteAllText($path, $text, [Text.UTF8Encoding]::new($hasBom))
}

if (-not $Changelog) { exit 0 }

# One line in both languages under "## Unreleased" > "### Upstream". An earlier v2rayN line that
# has not shipped yet (a release that failed) is replaced. Either heading is created when it is
# missing.
$changelogPath = Join-Path $projectRoot 'CHANGELOG.md'
$raw = [IO.File]::ReadAllText($changelogPath)
$text = $raw -replace "`r`n", "`n"
$unreleased = [regex]::Match($text, '(?m)^## Unreleased[ \t]*$')
if (-not $unreleased.Success) {
    $first = [regex]::Match($text, '(?m)^## ')
    $at = if ($first.Success) { $first.Index } else { $text.Length }
    $text = $text.Substring(0, $at) + "## Unreleased`n`n" + $text.Substring($at)
    $unreleased = [regex]::Match($text, '(?m)^## Unreleased[ \t]*$')
}
$bodyStart = $unreleased.Index + $unreleased.Length
$next = [regex]::Match($text.Substring($bodyStart), '(?m)^## ')
$bodyEnd = if ($next.Success) { $bodyStart + $next.Index } else { $text.Length }
$body = $text.Substring($bodyStart, $bodyEnd - $bodyStart)

$kept = @()
$block = [regex]::Match($body, '(?m)^### Upstream[ \t]*$')
if ($block.Success) {
    $after = $body.Substring($block.Index + $block.Length)
    $end = [regex]::Match($after, '(?m)^#{2,3} ')
    $blockEnd = $block.Index + $block.Length + $(if ($end.Success) { $end.Index } else { $after.Length })
    foreach ($line in ($body.Substring($block.Index + $block.Length, $blockEnd - $block.Index - $block.Length) -split "`n")) {
        if ($line -notmatch '^- ') { continue }
        if ($line.StartsWith('- **Updated to v2rayN ')) { continue }
        $kept += $line
    }
    $other = ($body.Substring(0, $block.Index) + $body.Substring($blockEnd)).Trim()
}
else {
    $other = $body.Trim()
}
# The Russian half as code points ("v2rayN obnovlyon do X", "byl" = was), so this file stays ASCII
# and reads the same in every PowerShell.
$ru = -join ([char[]](0x43E, 0x431, 0x43D, 0x43E, 0x432, 0x43B, 0x451, 0x43D, 0x20, 0x434, 0x43E))
$ruWas = -join ([char[]](0x431, 0x44B, 0x43B))
$line = "- **Updated to v2rayN $To** (was $Was) $([char]0xB7) **v2rayN $ru $To** ($ruWas $Was): " +
    "https://github.com/2dust/v2rayN/releases/tag/$To"
$intro = "Brought in automatically: upstream's changes applied with no conflict and passed every check."
$lines = @($kept) + $line
$body = "`n`n" + $(if ($other) { "$other`n`n" }) + "### Upstream`n`n$intro`n`n" + ($lines -join "`n") + "`n"
if ($next.Success) { $body += "`n" }
$text = $text.Substring(0, $bodyStart) + $body + $text.Substring($bodyEnd)

# Same line endings and BOM as the file had, so only the new lines differ.
if ($raw -match "`r`n") { $text = $text -replace "`n", "`r`n" }
$bytes = [IO.File]::ReadAllBytes($changelogPath)
$hasBom = $bytes.Length -ge 3 -and $bytes[0] -eq 0xEF -and $bytes[1] -eq 0xBB -and $bytes[2] -eq 0xBF
[IO.File]::WriteAllText($changelogPath, $text, [Text.UTF8Encoding]::new($hasBom))
exit 0
