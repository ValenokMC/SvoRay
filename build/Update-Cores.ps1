param(
    # The checkout whose build\cores.json and CHANGELOG.md are updated. The core update bot runs
    # this script from main's copy against a checkout of the release branch.
    [string]$Root = (Join-Path $PSScriptRoot '..'),
    # A release has to have been out this long before it is taken: Xray has pulled releases
    # within days (v26.10.10, v26.10.17, v26.10.29), and none of those should ship.
    [int]$MinAgeHours = 48,
    # How many of each project's most recent releases are looked at.
    [int]$Window = 30
)

# Looks for newer stable Xray and sing-box releases than the ones pinned in build\cores.json.
# For each core it takes the newest release that is stable (not a draft, not a prerelease, an
# x.y.z tag), at least MinAgeHours old and has a SHA-256 digest for the Windows asset, so a fresh
# 1.14.6 does not hold back a 1.14.5 that is old enough. It writes the new version, download and
# digest into cores.json and a line under "## Unreleased" > "### Cores" in CHANGELOG.md.
# The SvoRay version is not decided here: the Release workflow names the section when it ships.
# Nothing is downloaded: Publish.ps1 fetches and checks the archives, Verify-Build.ps1 decides
# whether they ship. In GitHub Actions it sets the outputs "changed" (true/false) and "summary".

$ErrorActionPreference = 'Stop'
$Root = [System.IO.Path]::GetFullPath($Root)
$manifestPath = Join-Path $Root 'build\cores.json'
$changelogPath = Join-Path $Root 'CHANGELOG.md'
$manifest = Get-Content -LiteralPath $manifestPath -Raw | ConvertFrom-Json

$headers = @{ 'Accept' = 'application/vnd.github+json'; 'User-Agent' = 'svoray-core-update' }
if ($env:GH_TOKEN) { $headers['Authorization'] = "Bearer $env:GH_TOKEN" }

function Get-NewestPin {
    param([string]$Repo, [scriptblock]$AssetName)
    # Invoke-RestMethod hands a JSON array on as one object; the pipe unrolls it into releases.
    $releases = @(Invoke-RestMethod -Uri "https://api.github.com/repos/$Repo/releases?per_page=$Window" -Headers $headers | ForEach-Object { $_ })
    $candidates = foreach ($release in $releases) {
        $version = "$($release.tag_name)".TrimStart('v')
        if ($release.draft -or $release.prerelease -or $version -notmatch '^\d+\.\d+\.\d+$') { continue }
        # pwsh turns ISO dates in JSON into DateTime, Windows PowerShell keeps the string: a cast takes both.
        $age = [DateTimeOffset]::UtcNow - [DateTimeOffset]$release.published_at
        if ($age.TotalHours -lt $MinAgeHours) {
            Write-Host "$Repo $version is $([int]$age.TotalHours)h old; waiting for $MinAgeHours h."
            continue
        }
        $name = & $AssetName $version
        $asset = $release.assets | Where-Object name -eq $name | Select-Object -First 1
        if (-not $asset -or "$($asset.digest)" -notmatch '^sha256:([0-9a-f]{64})$') {
            Write-Host "$Repo $version has no $name with a SHA-256 digest; skipped."
            continue
        }
        $digest = $Matches[1]
        if (-not "$($asset.browser_download_url)".StartsWith("https://github.com/$Repo/releases/download/", [StringComparison]::Ordinal)) {
            Write-Host "$Repo $version offers $name from elsewhere ($($asset.browser_download_url)); skipped."
            continue
        }
        [pscustomobject]@{ version = $version; url = $asset.browser_download_url; sha256 = $digest }
    }
    @($candidates) | Sort-Object { [version]$_.version } -Descending | Select-Object -First 1
}

# Puts the core lines under "## Unreleased" > "### Cores", replacing an earlier line for the same
# core that has not shipped yet. Creates either heading when it is missing.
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

$sources = @(
    @{ Key = 'xray'; Title = 'Xray'; Repo = 'XTLS/Xray-core'; Asset = { param($v) 'Xray-windows-64.zip' } },
    @{ Key = 'singbox'; Title = 'sing-box'; Repo = 'SagerNet/sing-box'; Asset = { param($v) "sing-box-$v-windows-amd64.zip" } }
)

$entries = @()
foreach ($source in $sources) {
    $current = $manifest.($source.Key)
    $newest = Get-NewestPin $source.Repo $source.Asset
    if (-not $newest -or [version]$newest.version -le [version]$current.version) {
        Write-Host "$($source.Title): $($current.version) is current."
        continue
    }
    Write-Host "$($source.Title): $($current.version) -> $($newest.version)"
    $entries += @{
        Title = $source.Title
        Summary = "$($source.Title) $($newest.version) (was $($current.version))"
        Line = "- **$($source.Title) $($newest.version)** (was $($current.version)): " +
            "https://github.com/$($source.Repo)/releases/tag/v$($newest.version)"
    }
    $manifest.($source.Key) = $newest
}

$changed = $entries.Count -gt 0
if ($changed) {
    # Written through .NET so Windows PowerShell and pwsh give the same bytes: cores.json without
    # a BOM, CHANGELOG.md keeps the one it has.
    [IO.File]::WriteAllText($manifestPath, ($manifest | ConvertTo-Json -Depth 5) + "`n", [Text.UTF8Encoding]::new($false))
    $raw = Get-Content -LiteralPath $changelogPath -Raw -Encoding utf8
    $text = Add-CoreLines ($raw -replace "`r`n", "`n") $entries
    # Back to the line endings the checkout uses (CRLF on Windows), so only the new lines differ.
    if ($raw -match "`r`n") { $text = $text -replace "`n", "`r`n" }
    [IO.File]::WriteAllText($changelogPath, $text, [Text.UTF8Encoding]::new($true))
}

if ($env:GITHUB_OUTPUT) {
    "changed=$($changed.ToString().ToLowerInvariant())" | Out-File -FilePath $env:GITHUB_OUTPUT -Append -Encoding utf8
    "summary=$(($entries | ForEach-Object { $_.Summary }) -join '; ')" | Out-File -FilePath $env:GITHUB_OUTPUT -Append -Encoding utf8
}
exit 0
