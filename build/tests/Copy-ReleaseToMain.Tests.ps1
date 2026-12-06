# Checks build\Copy-ReleaseToMain.ps1 on made-up release and main checkouts: the CHANGELOG main
# ends up with, the pins, and that a second run changes nothing. Plain PowerShell, no modules:
# runs in pwsh and Windows PowerShell. CI runs it; by hand: .\build\tests\Copy-ReleaseToMain.Tests.ps1

$ErrorActionPreference = 'Stop'
$script = [IO.Path]::GetFullPath((Join-Path $PSScriptRoot '..\Copy-ReleaseToMain.ps1'))
$work = Join-Path ([IO.Path]::GetTempPath()) "svoray-copy-release-$([guid]::NewGuid().ToString('N'))"
$failures = 0

function Get-Pins([string]$Xray, [string]$SingBox, [string]$V2rayN, [string]$FreeTurn = '5.1.0') {
    $pin = { param($v) [ordered]@{ version = $v; url = "https://example.com/$v.zip"; sha256 = ('0' * 64) } }
    [ordered]@{ v2rayN = (& $pin $V2rayN); xray = (& $pin $Xray); singbox = (& $pin $SingBox); freeturn = (& $pin $FreeTurn) } | ConvertTo-Json -Depth 5
}

function New-Checkout([string]$Path, [string]$Changelog, [string]$Pins, [switch]$Crlf) {
    New-Item -ItemType Directory -Force -Path (Join-Path $Path 'build') | Out-Null
    if ($Crlf) { $Changelog = $Changelog -replace "`n", "`r`n" }
    [IO.File]::WriteAllText((Join-Path $Path 'CHANGELOG.md'), $Changelog, [Text.UTF8Encoding]::new($true))
    [IO.File]::WriteAllText((Join-Path $Path 'build\cores.json'), $Pins + "`n", [Text.UTF8Encoding]::new($false))
}

function Test-Case {
    param([string]$Name, [string]$Release, [string]$Main, [string]$Expected,
        [string]$ReleasePins = (Get-Pins '26.11.9' '1.14.4' '7.25.6'), [string]$MainPins = (Get-Pins '26.11.9' '1.14.4' '7.25.6'),
        [hashtable]$ExpectedPins = @{ xray = '26.11.9'; singbox = '1.14.4'; v2rayN = '7.25.6' }, [switch]$Crlf)
    $root = Join-Path $work ($Name -replace '\W', '-')
    New-Checkout (Join-Path $root 'release') $Release $ReleasePins
    New-Checkout (Join-Path $root 'main') $Main $MainPins -Crlf:$Crlf
    $path = Join-Path $root 'main\CHANGELOG.md'
    $problems = @()
    foreach ($run in 1, 2) {
        & $script -ReleaseRoot (Join-Path $root 'release') -MainRoot (Join-Path $root 'main') | Out-Null
        $bytes = [IO.File]::ReadAllBytes($path)
        if (-not ($bytes.Length -ge 3 -and $bytes[0] -eq 0xEF -and $bytes[1] -eq 0xBB -and $bytes[2] -eq 0xBF)) { $problems += "run ${run}: the BOM is gone" }
        $text = [IO.File]::ReadAllText($path)
        $hasCrlf = $text.Contains("`r`n")
        if ($Crlf -and ($text -replace "`r`n", '').Contains("`n")) { $problems += "run ${run}: mixed line endings" }
        if (-not $Crlf -and $hasCrlf) { $problems += "run ${run}: CRLF appeared" }
        $text = $text -replace "`r`n", "`n"
        if ($text -ne $Expected) {
            $problems += "run ${run}: CHANGELOG differs.`n--- expected`n$Expected`n--- got`n$text"
        }
    }
    $pins = Get-Content -LiteralPath (Join-Path $root 'main\build\cores.json') -Raw | ConvertFrom-Json
    foreach ($key in $ExpectedPins.Keys) {
        if ($pins.$key.version -ne $ExpectedPins[$key]) { $problems += "pin ${key}: $($pins.$key.version), expected $($ExpectedPins[$key])" }
    }
    if ($problems) {
        $script:failures++
        Write-Host "FAIL  $Name"
        $problems | ForEach-Object { Write-Host "      $_" }
    }
    else { Write-Host "ok    $Name" }
}

$top = "# Changelog`n`nAll notable changes to SvoRay.`n`n"
$old = "## 0.6.6 $([char]0x2014) 27 November 2026`n`n### Changed`n`n- **Older entry.** Shipped before.`n"
$shippedBody = @"
### Added

- **Auto (fastest) for each subscription.** A subscription's card has the switch, and the server
  list gets the row at the top of that subscription.
- **FreeTurn.** A way through mobile whitelists.
  - Nested detail of FreeTurn.

### Changed

- **The light theme changes the whole window.** Light, Dark and As in Windows recolour it.
"@ -replace "`r`n", "`n"
$heading070 = "## 0.7.0 $([char]0x2014) 30 November 2026"

try {
    # main was merged into release as it was and released: everything in Unreleased shipped.
    Test-Case -Name 'main equals release' `
        -Release "$top$heading070`n`n$shippedBody`n`n$old" `
        -Main "$top## Unreleased`n`n$shippedBody`n`n$old" `
        -Expected "$top## Unreleased`n`n$heading070`n`n$shippedBody`n`n$old"

    # The same with CRLF on main (a Windows checkout) and a bullet wrapped differently there.
    $rewrapped = $shippedBody.Replace("switch, and the server`n  list gets", "switch,`n  and the server list gets")
    Test-Case -Name 'main equals release, CRLF and other wrapping' -Crlf `
        -Release "$top$heading070`n`n$shippedBody`n`n$old" `
        -Main "$top## Unreleased`n`n$rewrapped`n`n$old" `
        -Expected "$top## Unreleased`n`n$heading070`n`n$shippedBody`n`n$old"

    # main moved on after release was cut: its new entries stay, in their groups.
    $mainBody = @"
### Added

- **Auto (fastest) for each subscription.** A subscription's card has the switch, and the server
  list gets the row at the top of that subscription.
- **Not shipped yet.** Merged into main after release was cut.
- **FreeTurn.** A way through mobile whitelists.
  - Nested detail of FreeTurn.

### Changed

- **The light theme changes the whole window.** Light, Dark and As in Windows recolour it.

### Fixed

- **A fix on main only.** Also not shipped.
"@ -replace "`r`n", "`n"
    $leftBody = @"
### Added

- **Not shipped yet.** Merged into main after release was cut.

### Fixed

- **A fix on main only.** Also not shipped.
"@ -replace "`r`n", "`n"
    Test-Case -Name 'main has unreleased entries of its own' `
        -Release "$top$heading070`n`n$shippedBody`n`n$old" `
        -Main "$top## Unreleased`n`n$mainBody`n`n$old" `
        -Expected "$top## Unreleased`n`n$leftBody`n`n$heading070`n`n$shippedBody`n`n$old"

    # A core-only release: release's Unreleased was empty, so its section is the fallback line.
    # main's Unreleased keeps everything, and the newer core pin comes along.
    $heading071 = "## 0.7.1 $([char]0x2014) 1 December 2026"
    $core = "$heading071`n`nCore and maintenance update.`n`n"
    $ownBody = "### Added`n`n- **Work on main.** Not in any release.`n"
    Test-Case -Name 'core-only release with the fallback line' `
        -Release "$top$core$heading070`n`n$shippedBody`n`n$old" `
        -Main "$top## Unreleased`n`n$ownBody`n$heading070`n`n$shippedBody`n`n$old" `
        -Expected "$top## Unreleased`n`n$ownBody`n$core$heading070`n`n$shippedBody`n`n$old" `
        -ReleasePins (Get-Pins '26.12.1' '1.14.4' '7.25.6') -MainPins (Get-Pins '26.11.9' '1.14.4' '7.26.0') `
        -ExpectedPins @{ xray = '26.12.1'; singbox = '1.14.4'; v2rayN = '7.26.0' }

    # A core release with the bot's "### Cores" group, after main's Unreleased was emptied: the
    # group is added below, the empty Unreleased stays.
    $cores = "$heading071`n`n### Cores`n`nUpdated automatically after the generated configs passed the new cores.`n`n- **Xray 26.12.1** (was 26.11.9): https://example.com/xray`n`n"
    Test-Case -Name 'core release with a Cores group, empty Unreleased' `
        -Release "$top$cores$heading070`n`n$shippedBody`n`n$old" `
        -Main "$top## Unreleased`n`n$heading070`n`n$shippedBody`n`n$old" `
        -Expected "$top## Unreleased`n`n$cores$heading070`n`n$shippedBody`n`n$old"

    # A FreeTurn client release from the core update bot: the newer pin comes to main. A pin main
    # moved further by hand (a new major version) stays.
    $freeTurnCores = "$heading071`n`n### Cores`n`nUpdated automatically after the generated configs passed the new cores.`n`n- **FreeTurn client 5.2.0** (was 5.1.0): https://example.com/freeturn`n`n"
    Test-Case -Name 'FreeTurn client pin comes to main' `
        -Release "$top$freeTurnCores$heading070`n`n$shippedBody`n`n$old" `
        -Main "$top## Unreleased`n`n$heading070`n`n$shippedBody`n`n$old" `
        -Expected "$top## Unreleased`n`n$freeTurnCores$heading070`n`n$shippedBody`n`n$old" `
        -ReleasePins (Get-Pins '26.11.9' '1.14.4' '7.25.6' '5.2.0') `
        -ExpectedPins @{ xray = '26.11.9'; singbox = '1.14.4'; v2rayN = '7.25.6'; freeturn = '5.2.0' }
    Test-Case -Name 'a newer FreeTurn client pin on main stays' `
        -Release "$top$freeTurnCores$heading070`n`n$shippedBody`n`n$old" `
        -Main "$top## Unreleased`n`n$heading070`n`n$shippedBody`n`n$old" `
        -Expected "$top## Unreleased`n`n$freeTurnCores$heading070`n`n$shippedBody`n`n$old" `
        -ReleasePins (Get-Pins '26.11.9' '1.14.4' '7.25.6' '5.2.0') -MainPins (Get-Pins '26.11.9' '1.14.4' '7.25.6' '6.0.0') `
        -ExpectedPins @{ freeturn = '6.0.0' }

    # A "### Cores" group in main's Unreleased that only partly shipped keeps its intro line.
    $mainCores = "### Cores`n`nUpdated automatically after the generated configs passed the new cores.`n`n- **Xray 26.12.1** (was 26.11.9): https://example.com/xray`n- **sing-box 1.14.6** (was 1.14.4): https://example.com/sing-box`n"
    $leftCores = "### Cores`n`nUpdated automatically after the generated configs passed the new cores.`n`n- **sing-box 1.14.6** (was 1.14.4): https://example.com/sing-box`n"
    Test-Case -Name 'partly shipped group keeps its intro' `
        -Release "$top$cores$heading070`n`n$shippedBody`n`n$old" `
        -Main "$top## Unreleased`n`n$mainCores`n$heading070`n`n$shippedBody`n`n$old" `
        -Expected "$top## Unreleased`n`n$leftCores`n$cores$heading070`n`n$shippedBody`n`n$old"
}
finally {
    Remove-Item -LiteralPath $work -Recurse -Force -ErrorAction SilentlyContinue
}

if ($failures) { Write-Host "$failures case(s) failed."; exit 1 }
Write-Host 'All cases passed.'
exit 0
