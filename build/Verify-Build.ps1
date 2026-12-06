param(
    [Parameter(Mandatory)][string]$Version,
    [string]$Runtime = 'win-x64'
)

# The gate every automatic release goes through, and the one to run by hand before a release:
#   1. all tests, writing the configs SvoRay generates for each protocol (CoreFixtureConfigTests);
#   2. a release publish with the cores pinned in build\cores.json (downloaded, SHA-256 checked);
#   3. the FreeTurn client that publish ships still takes SvoRay's command line
#      (Test-FreeTurnClient.ps1, offline);
#   4. those configs through the very cores that publish ships (Test-Cores.ps1), and started for
#      real with traffic carried over loopback (Test-CoreSmoke.ps1).
# Leaves dist\SvoRay-<version>-<runtime> ready for BuildInstaller.ps1 -SkipPublish.

$ErrorActionPreference = 'Stop'
$projectRoot = [System.IO.Path]::GetFullPath((Join-Path $PSScriptRoot '..'))
$distRoot = Join-Path $projectRoot 'dist'
$fixtures = Join-Path $distRoot '.fixtures'
$testBin = Join-Path $projectRoot 'src\ServiceLib.Tests\bin\Release'

# The tests write the configs to core-fixtures next to their assembly (CoreFixtureConfigTests).
# Old ones go first, so a protocol that was dropped cannot pass with a stale file.
foreach ($stale in @(Get-ChildItem -LiteralPath $testBin -Directory -Filter 'core-fixtures' -Recurse -ErrorAction SilentlyContinue)) {
    Remove-Item -LiteralPath $stale.FullName -Recurse -Force
}
if (Test-Path -LiteralPath $fixtures) { Remove-Item -LiteralPath $fixtures -Recurse -Force }

$env:SVORAY_CORE_FIXTURES = '1'
# dotnet writes progress to stderr, which Windows PowerShell would turn into a terminating error
# under 'Stop': the exit code decides instead.
$ErrorActionPreference = 'Continue'
# From the repository root: dotnet test finds global.json, which selects the Microsoft.Testing.Platform
# runner TUnit needs, from the current folder. TUnit's report goes to TestResults there (ignored).
Push-Location $projectRoot
try {
    dotnet test --project (Join-Path $projectRoot 'src\ServiceLib.Tests\ServiceLib.Tests.csproj') --configuration Release --nologo
    if ($LASTEXITCODE -ne 0) { throw 'Tests failed.' }
}
finally {
    Pop-Location
    Remove-Item Env:SVORAY_CORE_FIXTURES -ErrorAction SilentlyContinue
    $ErrorActionPreference = 'Stop'
}

$written = @(Get-ChildItem -LiteralPath $testBin -Directory -Filter 'core-fixtures' -Recurse)
if ($written.Count -ne 1) {
    throw "Expected one core-fixtures folder under $testBin, found $($written.Count)."
}
Copy-Item -LiteralPath $written[0].FullName -Destination $fixtures -Recurse

& (Join-Path $PSScriptRoot 'Publish.ps1') -Version $Version -Runtime $Runtime | Out-Null

# FreeTurn profiles start this client; without it they would quietly go nowhere.
$freeTurnFolder = Join-Path $distRoot "SvoRay-$Version-$Runtime\bin\freeturn"
foreach ($name in @('freeturn-client.exe', 'LICENSE.txt')) {
    if (-not (Test-Path -LiteralPath (Join-Path $freeTurnFolder $name) -PathType Leaf)) {
        throw "The release lacks bin\freeturn\$name."
    }
}
# That client runs here and still offers every flag SvoRay starts it with (offline: its -h only).
& (Join-Path $PSScriptRoot 'Test-FreeTurnClient.ps1') -Exe (Join-Path $freeTurnFolder 'freeturn-client.exe')

# FreeTurn's VK sign-in window loads WebView2 through this native loader next to SvoRay.exe; the
# managed part is inside the single-file exe. Without it FreeTurn cannot sign in to VK.
foreach ($name in @('WebView2Loader.dll', 'WebView2-LICENSE.txt')) {
    if (-not (Test-Path -LiteralPath (Join-Path $distRoot "SvoRay-$Version-$Runtime\$name") -PathType Leaf)) {
        throw "The release lacks $name."
    }
}

$binDir = Join-Path $distRoot "SvoRay-$Version-$Runtime\bin"
& (Join-Path $PSScriptRoot 'Test-Cores.ps1') -BinDir $binDir -Fixtures $fixtures

# The same cores started for real: a client core with SvoRay's config carries a request to a local
# target through a server core, on loopback only.
& (Join-Path $PSScriptRoot 'Test-CoreSmoke.ps1') -BinDir $binDir -Fixtures $fixtures

# Every failure above throws. Without this, the exit code of the last program a script ran (a
# core's "version", say) becomes the step's, which once failed a release whose checks had passed.
exit 0
