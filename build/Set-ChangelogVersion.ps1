param(
    # CHANGELOG.md to read.
    [Parameter(Mandatory)][string]$Path,
    [Parameter(Mandatory)][ValidatePattern('^\d+\.\d+\.\d+$')][string]$Version,
    # The release date as the headings write it, e.g. "29 November 2026".
    [Parameter(Mandatory)][string]$Date,
    # Where to write the result; the file itself when empty.
    [string]$OutFile
)

# Names the section a release ships: "## Unreleased" becomes "## <version> - <date>" (with an em
# dash, like the hand-written headings). Used by the Release workflow, which owns the version
# number: once for the release notes, on a copy, and once after publishing, on the release branch.
# A CHANGELOG that already has a "## <version>" section (written by hand) is left as it is; one
# with neither gets a short section, so every release has its heading.

$ErrorActionPreference = 'Stop'
$raw = Get-Content -LiteralPath $Path -Raw -Encoding utf8
$text = $raw -replace "`r`n", "`n"
$heading = "## $Version $([char]0x2014) $Date"
$fallback = 'Core and maintenance update.'

if ([regex]::IsMatch($text, "(?m)^## $([regex]::Escape($Version))\b")) {
    Write-Host "CHANGELOG.md already has a section for $Version."
}
else {
    $unreleased = [regex]::Match($text, '(?m)^## Unreleased[ \t]*$')
    if ($unreleased.Success) {
        $bodyStart = $unreleased.Index + $unreleased.Length
        $next = [regex]::Match($text.Substring($bodyStart), '(?m)^## ')
        $bodyEnd = if ($next.Success) { $bodyStart + $next.Index } else { $text.Length }
        $body = $text.Substring($bodyStart, $bodyEnd - $bodyStart).Trim()
        if (-not $body) { $body = $fallback }
        $section = "$heading`n`n$body`n" + $(if ($next.Success) { "`n" })
        $text = $text.Substring(0, $unreleased.Index) + $section + $text.Substring($bodyEnd)
        Write-Host "Unreleased is now $Version."
    }
    else {
        $first = [regex]::Match($text, '(?m)^## ')
        $at = if ($first.Success) { $first.Index } else { $text.Length }
        $text = $text.Substring(0, $at) + "$heading`n`n$fallback`n`n" + $text.Substring($at)
        Write-Host "No Unreleased section; added a short one for $Version."
    }
}

if (-not $OutFile) { $OutFile = $Path }
# Same line endings and BOM as the file had, so only the heading differs in a diff.
if ($raw -match "`r`n") { $text = $text -replace "`n", "`r`n" }
$bom = [IO.File]::ReadAllBytes((Resolve-Path -LiteralPath $Path)) | Select-Object -First 3
$hasBom = @($bom).Count -eq 3 -and $bom[0] -eq 0xEF -and $bom[1] -eq 0xBB -and $bom[2] -eq 0xBF
[IO.File]::WriteAllText([IO.Path]::GetFullPath($OutFile), $text, [Text.UTF8Encoding]::new($hasBom))
exit 0
