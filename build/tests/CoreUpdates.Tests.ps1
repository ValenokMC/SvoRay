# Checks the core update bot's offline logic: which releases build\Find-StableRelease.ps1 lets
# through, which FreeTurn client release may ship by itself and which waits for a person
# (build\CoreUpdates.ps1), and the CHANGELOG lines. No network: the releases are made up.
# Plain PowerShell: runs in pwsh and Windows PowerShell. CI runs it; by hand: .\build\tests\CoreUpdates.Tests.ps1

$ErrorActionPreference = 'Stop'
. (Join-Path $PSScriptRoot '..\CoreUpdates.ps1')
$find = Join-Path $PSScriptRoot '..\Find-StableRelease.ps1'
$failures = 0

function Test-That([string]$Name, [bool]$Condition) {
    if ($Condition) { Write-Host "ok   $Name" }
    else { Write-Host "FAIL $Name"; $script:failures++ }
}

$repo = 'hackdiaz-dev/free-turn-proxy'
$assetName = 'client-windows-amd64.exe'
# A release as the GitHub API gives it, published HoursAgo hours ago.
function New-Release {
    param([string]$Tag, [int]$HoursAgo = 100, [switch]$Draft, [switch]$Prerelease, [string]$Asset = $assetName,
        [string]$Digest = ('sha256:' + ('a' * 64)), [string]$BaseUrl = "https://github.com/$repo/releases/download")
    [pscustomobject]@{
        tag_name = $Tag; draft = [bool]$Draft; prerelease = [bool]$Prerelease
        published_at = [DateTimeOffset]::UtcNow.AddHours(-$HoursAgo).ToString('o')
        assets = @([pscustomobject]@{ name = $Asset; digest = $Digest; browser_download_url = "$BaseUrl/$Tag/$Asset" })
    }
}
function Find-Fake([object[]]$Releases, [switch]$All) {
    @(& $find -Repo $repo -AssetName { param($v) 'client-windows-amd64.exe' } -Releases $Releases -All:$All 6>$null)
}
function Get-Versions($Pins) { (@($Pins | ForEach-Object { $_.version }) -join ',') }

# Find-StableRelease.ps1: what may ship at all.
$found = Find-Fake @(
    (New-Release 'v6.0.0' -Draft),
    (New-Release 'v5.4.0' -Prerelease),
    (New-Release 'v5.3.0' -HoursAgo 5),
    (New-Release 'v5.2.1' -Asset 'client-linux-amd64'),
    (New-Release 'v5.2.0' -Digest ''),
    (New-Release 'v5.1.9' -BaseUrl 'https://example.com/download'),
    (New-Release 'v5.1.5-beta'),
    (New-Release 'v5.1.2'),
    (New-Release 'v5.1.1'),
    (New-Release 'v4.2.1')) -All
Test-That 'drafts, prereleases, fresh releases, missing assets, digests and foreign hosts are skipped' ((Get-Versions $found) -eq '5.1.2,5.1.1,4.2.1')
Test-That 'a pin carries the URL and the digest' ($found[0].url -eq "https://github.com/$repo/releases/download/v5.1.2/$assetName" -and $found[0].sha256 -eq ('a' * 64))
Test-That 'without -All only the newest comes back' ((Get-Versions (Find-Fake @((New-Release 'v5.1.1'), (New-Release 'v5.2.0'))) ) -eq '5.2.0')
Test-That 'no release that qualifies gives nothing' ((Find-Fake @((New-Release 'v5.2.0' -Draft)) -All).Count -eq 0)

# Select-FreeTurnRelease: a minor or patch release ships, a new major waits.
function New-Pin([string]$Version) { [pscustomobject]@{ version = $Version; url = "https://example.com/$Version"; sha256 = ('b' * 64) } }
$pick = Select-FreeTurnRelease '5.1.0' @((New-Pin '5.2.0'), (New-Pin '5.1.1'), (New-Pin '5.1.0'), (New-Pin '4.2.1'))
Test-That 'the newest release of the same major version is pinned' ($pick.Pin.version -eq '5.2.0' -and -not $pick.NewMajor)
$pick = Select-FreeTurnRelease '5.1.0' @((New-Pin '6.0.0'), (New-Pin '5.2.0'))
Test-That 'a new major version is reported, and the same major still moves' ($pick.Pin.version -eq '5.2.0' -and $pick.NewMajor.version -eq '6.0.0')
$pick = Select-FreeTurnRelease '5.1.0' @((New-Pin '6.0.0'), (New-Pin '7.0.1'), (New-Pin '6.2.0'))
Test-That 'only a new major version: nothing is pinned, the newest is reported' (-not $pick.Pin -and $pick.NewMajor.version -eq '7.0.1')
$pick = Select-FreeTurnRelease '5.1.0' @((New-Pin '5.1.0'), (New-Pin '4.2.1'))
Test-That 'the current pin and older releases change nothing' (-not $pick.Pin -and -not $pick.NewMajor)
$pick = Select-FreeTurnRelease '5.1.0' @()
Test-That 'no releases change nothing' (-not $pick.Pin -and -not $pick.NewMajor)
$pick = Select-FreeTurnRelease '5.10.0' @((New-Pin '5.9.0'), (New-Pin '5.10.1'))
Test-That 'versions compare as numbers' ($pick.Pin.version -eq '5.10.1')

# Add-CoreLines: the FreeTurn client line sits with the core lines and replaces its own older one.
$intro = 'Updated automatically after the generated configs passed the new cores.'
$text = "# Changelog`n`n## Unreleased`n`n### Fixed`n`n- **A fix.**`n`n## 0.8.1`n`n- Old.`n"
$xray = @{ Title = 'Xray'; Line = '- **Xray 26.12.1** (was 26.11.9): https://example.com/xray' }
$ft1 = @{ Title = 'FreeTurn client'; Line = '- **FreeTurn client 5.2.0** (was 5.1.0): https://example.com/ft/v5.2.0' }
$ft2 = @{ Title = 'FreeTurn client'; Line = '- **FreeTurn client 5.3.0** (was 5.1.0): https://example.com/ft/v5.3.0' }
$once = Add-CoreLines $text @($xray, $ft1)
$expected = "# Changelog`n`n## Unreleased`n`n### Fixed`n`n- **A fix.**`n`n### Cores`n`n$intro`n`n$($xray.Line)`n$($ft1.Line)`n`n## 0.8.1`n`n- Old.`n"
Test-That 'core and FreeTurn lines go under Unreleased > Cores' ($once -eq $expected)
$twice = Add-CoreLines $once @($ft2)
$expected = "# Changelog`n`n## Unreleased`n`n### Fixed`n`n- **A fix.**`n`n### Cores`n`n$intro`n`n$($xray.Line)`n$($ft2.Line)`n`n## 0.8.1`n`n- Old.`n"
Test-That 'a later FreeTurn line replaces the unshipped one and keeps the Xray line' ($twice -eq $expected)
$fresh = Add-CoreLines "# Changelog`n`n## 0.8.1`n`n- Old.`n" @($ft1)
Test-That 'a missing Unreleased section is created' ($fresh -eq "# Changelog`n`n## Unreleased`n`n### Cores`n`n$intro`n`n$($ft1.Line)`n`n## 0.8.1`n`n- Old.`n")

if ($failures -gt 0) { Write-Host "$failures check(s) failed."; exit 1 }
Write-Host 'All checks passed.'
