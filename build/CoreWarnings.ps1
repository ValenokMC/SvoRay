# Which core warnings fail the release gate. sing-box prints "deprecated" messages when a config
# uses an option that a later version will drop; that is the warning to act on before the core
# update breaks the config. Dot-source this file and call Get-UnallowedDeprecations.
#
# build\core-warnings-allowlist.txt lists the messages accepted for now, one per line:
#   <text the message contains> :: <why it is accepted>
# Empty lines and lines starting with # are ignored. A line without a reason is an error, so the
# list cannot grow without saying why.

function Read-CoreWarningAllowlist([string]$Path) {
    $entries = @()
    if (-not (Test-Path -LiteralPath $Path -PathType Leaf)) { return $entries }
    $number = 0
    foreach ($line in Get-Content -LiteralPath $Path -Encoding UTF8) {
        $number++
        $text = "$line".Trim()
        if (-not $text -or $text.StartsWith('#')) { continue }
        $parts = $text -split '\s::\s', 2
        if ($parts.Count -ne 2 -or -not $parts[0].Trim() -or -not $parts[1].Trim()) {
            throw "${Path}:${number}: expected '<text of the message> :: <reason>'."
        }
        $entries += $parts[0].Trim()
    }
    return $entries
}

# The lines of a core's output that mention a deprecation and are not on the allowlist.
function Get-UnallowedDeprecations([string]$Output, [string]$AllowlistPath) {
    $allowed = @(Read-CoreWarningAllowlist $AllowlistPath)
    $result = @()
    foreach ($line in ($Output -split "`r?`n")) {
        if ($line -notmatch '(?i)deprecat') { continue }
        $known = $false
        foreach ($entry in $allowed) {
            if ($line.IndexOf($entry, [StringComparison]::OrdinalIgnoreCase) -ge 0) { $known = $true; break }
        }
        if (-not $known) { $result += $line.Trim() }
    }
    return $result
}
