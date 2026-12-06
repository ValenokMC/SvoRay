# The silent update path: SvoRay starts its installer with the arguments in SvoRayAppUpdate
# (InstallerArguments) and nobody is there to answer a dialog. Checks that SvoRay.iss still
# supports that, without compiling it: an unattended install must be elevated, must not restart
# the machine or leave the old app running, and must start the new version only when told to
# (/LAUNCH=1). Plain PowerShell: runs in pwsh and Windows PowerShell. CI runs it; by hand:
# .\build\tests\Installer-SilentPath.Tests.ps1

$ErrorActionPreference = 'Stop'
$iss = Get-Content -LiteralPath (Join-Path $PSScriptRoot '..\SvoRay.iss') -Raw -Encoding UTF8
$cs = Get-Content -LiteralPath (Join-Path $PSScriptRoot '..\..\src\ServiceLib\Common\SvoRayAppUpdate.cs') -Raw -Encoding UTF8
$failures = 0

function Test-That([string]$Name, [bool]$Condition) {
    if ($Condition) { Write-Host "ok   $Name" }
    else { Write-Host "FAIL $Name"; $script:failures++ }
}

$found = [regex]::Match($cs, 'InstallerArguments\s*=>\s*"([^"]*)"')
Test-That 'the app passes installer arguments' $found.Success
$passed = if ($found.Success) { @($found.Groups[1].Value -split '\s+') } else { @() }
Test-That 'the update runs the installer silently' ($passed -contains '/SILENT' -or $passed -contains '/VERYSILENT')
Test-That 'the update suppresses message boxes' ($passed -contains '/SUPPRESSMSGBOXES')
Test-That 'the update never restarts the machine' ($passed -contains '/NORESTART')
Test-That 'the update asks the installer to start the new version' ($passed -contains '/LAUNCH=1')

Test-That 'the installer is elevated' ($iss -match '(?m)^PrivilegesRequired=admin\s*$')
Test-That 'the installer closes a running SvoRay' ($iss -match '(?m)^CloseApplications=yes\s*$')
Test-That 'the installer does not restart applications by itself' ($iss -match '(?m)^RestartApplications=no\s*$')
Test-That 'the post-install launch box is skipped when silent' ($iss -match '(?m)^Filename:.*postinstall.*skipifsilent')
Test-That 'a silent update starts the app only through the /LAUNCH parameter' (
    ($iss -match '(?m)^Filename:.*skipifnotsilent.*Check:\s*LaunchAfterSilentUpdate') -and
    ($iss -match "\{param:LAUNCH\|0\}'\)\s*=\s*'1'"))

if ($failures -gt 0) { Write-Host "$failures check(s) failed."; exit 1 }
Write-Host 'All checks passed.'
