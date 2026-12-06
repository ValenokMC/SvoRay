# Functions of the core update bot (Update-Cores.ps1) that need no network, so build\tests can
# check them: where a pin's CHANGELOG line goes, and which FreeTurn client release may ship.
# Dot-source it: . .\build\CoreUpdates.ps1

# Puts the core lines under "## Unreleased" > "### Cores", replacing an earlier line for the same
# core that has not shipped yet. Creates either heading when it is missing. Text uses "`n" only.
function Add-CoreLines {
    param([string]$Text, [hashtable[]]$Entries)
    $intro = 'Updated automatically after the generated configs passed the new cores.'
    $unreleased = [regex]::Match($Text, '(?m)^## Unreleased[ \t]*$')
    if (-not $unreleased.Success) {
        $first = [regex]::Match($Text, '(?m)^## ')
        $at = if ($first.Success) { $first.Index } else { $Text.Length }
        $Text = $Text.Substring(0, $at) + "## Unreleased`n`n" + $Text.Substring($at)
        $unreleased = [regex]::Match($Text, '(?m)^## Unreleased[ \t]*$')
    }
    $bodyStart = $unreleased.Index + $unreleased.Length
    $next = [regex]::Match($Text.Substring($bodyStart), '(?m)^## ')
    $bodyEnd = if ($next.Success) { $bodyStart + $next.Index } else { $Text.Length }
    $body = $Text.Substring($bodyStart, $bodyEnd - $bodyStart)

    $cores = [regex]::Match($body, '(?m)^### Cores[ \t]*$')
    if ($cores.Success) {
        $after = $body.Substring($cores.Index + $cores.Length)
        $end = [regex]::Match($after, '(?m)^#{2,3} ')
        $blockEnd = $cores.Index + $cores.Length + $(if ($end.Success) { $end.Index } else { $after.Length })
        $kept = @($body.Substring($cores.Index + $cores.Length, $blockEnd - $cores.Index - $cores.Length) -split "`n" |
            Where-Object { $_ -match '^- ' } |
            Where-Object { $line = $_; -not ($Entries | Where-Object { $line.StartsWith("- **$($_.Title) ") }) })
        $other = ($body.Substring(0, $cores.Index) + $body.Substring($blockEnd)).Trim()
    }
    else {
        $kept = @()
        $other = $body.Trim()
    }
    # The rest of the section first, the core lines last.
    $lines = @($kept) + @($Entries | ForEach-Object { $_.Line })
    $body = "`n`n" + $(if ($other) { "$other`n`n" }) + "### Cores`n`n$intro`n`n" + ($lines -join "`n") + "`n"
    if ($next.Success) { $body += "`n" }
    $Text.Substring(0, $bodyStart) + $body + $Text.Substring($bodyEnd)
}

# Of the FreeTurn client releases that may ship (Find-StableRelease.ps1 -All: stable, old enough,
# with the Windows asset and its digest), returns
#   Pin:      the newest release of the pinned major version that is newer than the pin, which
#             the bot pins and gates like a core;
#   NewMajor: the newest release of a later major version. That one never ships by itself: client
#             5.0 replaced the captcha with a VK sign-in, and SvoRay had to change with it.
# Either is $null when there is none.
function Select-FreeTurnRelease {
    param([string]$Current, [object[]]$Candidates)
    $pinned = [version]$Current
    $sameMajor = $null
    $newMajor = $null
    foreach ($candidate in @($Candidates | Where-Object { $_ })) {
        $version = [version]$candidate.version
        if ($version.Major -eq $pinned.Major -and $version -gt $pinned) {
            if (-not $sameMajor -or $version -gt [version]$sameMajor.version) { $sameMajor = $candidate }
        }
        elseif ($version.Major -gt $pinned.Major) {
            if (-not $newMajor -or $version -gt [version]$newMajor.version) { $newMajor = $candidate }
        }
    }
    [pscustomobject]@{ Pin = $sameMajor; NewMajor = $newMajor }
}
