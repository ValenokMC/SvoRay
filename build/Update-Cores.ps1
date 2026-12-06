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

# Looks for newer stable Xray, sing-box and FreeTurn client releases than the ones pinned in
# build\cores.json. For each it takes the newest release that is stable (not a draft, not a
# prerelease, an x.y.z tag), at least MinAgeHours old and has a SHA-256 digest for the Windows
# asset, so a fresh 1.14.6 does not hold back a 1.14.5 that is old enough (Find-StableRelease.ps1,
# which the upstream sync bot uses for v2rayN too). It writes the new version, download and digest
# into cores.json and a line under "## Unreleased" > "### Cores" in CHANGELOG.md.
# The FreeTurn client (free-turn-proxy) moves only within its pinned major version, and its exe is
# downloaded here and its SHA-256 computed, which has to match GitHub's digest. A later major
# version is never pinned: it is reported in the output "freeturn_major" (CoreUpdates.ps1 says why).
# The SvoRay version is not decided here: the Release workflow names the section when it ships.
# Publish.ps1 fetches and checks every pinned download again, and Verify-Build.ps1 decides whether
# they ship. In GitHub Actions it sets the outputs "changed" (true/false), "summary" and
# "freeturn_major" (empty, or the newest later major version of the FreeTurn client).

$ErrorActionPreference = 'Stop'
$Root = [System.IO.Path]::GetFullPath($Root)
$manifestPath = Join-Path $Root 'build\cores.json'
$changelogPath = Join-Path $Root 'CHANGELOG.md'
$manifest = Get-Content -LiteralPath $manifestPath -Raw | ConvertFrom-Json
. (Join-Path $PSScriptRoot 'CoreUpdates.ps1')

function Get-NewestPin {
    param([string]$Repo, [scriptblock]$AssetName, [switch]$All)
    &(Join-Path $PSScriptRoot 'Find-StableRelease.ps1') -Repo $Repo -AssetName $AssetName -MinAgeHours $MinAgeHours -Window $Window -All:$All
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

# The FreeTurn client: a newer release of the pinned major version is pinned like a core.
$freeTurnRepo = 'hackdiaz-dev/free-turn-proxy'
$freeTurnTitle = 'FreeTurn client'
$freeTurnCurrent = $manifest.freeturn
$freeTurn = Select-FreeTurnRelease $freeTurnCurrent.version @(Get-NewestPin $freeTurnRepo { param($v) 'client-windows-amd64.exe' } -All)
if ($freeTurn.Pin) {
    $pin = $freeTurn.Pin
    Write-Host "${freeTurnTitle}: $($freeTurnCurrent.version) -> $($pin.version)"
    # The SHA-256 of the very file a release would ship, which must also be the one GitHub states.
    $download = Join-Path ([IO.Path]::GetTempPath()) "svoray-freeturn-$([guid]::NewGuid().ToString('N')).exe"
    try {
        $ProgressPreference = 'SilentlyContinue'
        Invoke-WebRequest -Uri $pin.url -OutFile $download -UseBasicParsing
        $sha256 = (Get-FileHash -LiteralPath $download -Algorithm SHA256).Hash.ToLowerInvariant()
    }
    finally {
        Remove-Item -LiteralPath $download -Force -ErrorAction SilentlyContinue
    }
    if ($sha256 -ne $pin.sha256) {
        throw "$freeTurnTitle $($pin.version): the download has SHA-256 $sha256, GitHub states $($pin.sha256)."
    }
    $entries += @{
        Title = $freeTurnTitle
        Summary = "$freeTurnTitle $($pin.version) (was $($freeTurnCurrent.version))"
        Line = "- **$freeTurnTitle $($pin.version)** (was $($freeTurnCurrent.version)): " +
            "https://github.com/$freeTurnRepo/releases/tag/v$($pin.version)"
    }
    $manifest.freeturn = [pscustomobject][ordered]@{ version = $pin.version; url = $pin.url; sha256 = $sha256 }
}
else {
    Write-Host "${freeTurnTitle}: $($freeTurnCurrent.version) is current within its major version."
}
$freeTurnMajor = if ($freeTurn.NewMajor) { $freeTurn.NewMajor.version } else { '' }
if ($freeTurnMajor) {
    Write-Host "${freeTurnTitle}: $freeTurnMajor is a new major version; it waits for a person and is not pinned."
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
    "freeturn_major=$freeTurnMajor" | Out-File -FilePath $env:GITHUB_OUTPUT -Append -Encoding utf8
}
exit 0
