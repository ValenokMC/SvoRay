param(
    # owner/name on GitHub, e.g. XTLS/Xray-core or 2dust/v2rayN.
    [Parameter(Mandatory)][string]$Repo,
    # The Windows asset of a release, given its version (x.y.z, without "v").
    [Parameter(Mandatory)][scriptblock]$AssetName,
    # A release has to have been out this long before it is taken: Xray has pulled releases
    # within days (v26.10.10, v26.10.17, v26.10.29), and none of those should ship.
    [int]$MinAgeHours = 48,
    # How many of the project's most recent releases are looked at.
    [int]$Window = 30,
    # Every release that qualifies, newest first, instead of only the newest (the FreeTurn client
    # needs the newest of its pinned major version and of any later one).
    [switch]$All,
    # The releases to choose from (GitHub API objects) instead of asking GitHub; for tests.
    [object[]]$Releases
)

# The newest release of Repo that may ship: stable (not a draft, not a prerelease, an x.y.z tag
# with or without "v"), at least MinAgeHours old, with the Windows asset on GitHub's own download
# host and a SHA-256 digest for it. A fresh 1.14.6 does not hold back a 1.14.5 that is old enough.
# Returns { version; url; sha256 }, or nothing when no release qualifies. Nothing is downloaded.
# Used by the core update bot (Update-Cores.ps1) and the upstream sync bot (v2rayN), so both
# follow the same maturity rule.

$ErrorActionPreference = 'Stop'
$headers = @{ 'Accept' = 'application/vnd.github+json'; 'User-Agent' = 'svoray-release-bots' }
if ($env:GH_TOKEN) { $headers['Authorization'] = "Bearer $env:GH_TOKEN" }

# Invoke-RestMethod hands a JSON array on as one object; the pipe unrolls it into releases.
if (-not $PSBoundParameters.ContainsKey('Releases')) {
    $Releases = @(Invoke-RestMethod -Uri "https://api.github.com/repos/$Repo/releases?per_page=$Window" -Headers $headers | ForEach-Object { $_ })
}
$candidates = foreach ($release in @($Releases)) {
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
$sorted = @(@($candidates) | Sort-Object { [version]$_.version } -Descending)
if ($All) { $sorted } else { $sorted | Select-Object -First 1 }
