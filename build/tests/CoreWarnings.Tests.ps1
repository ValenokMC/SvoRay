# Checks build\CoreWarnings.ps1: which sing-box "deprecated" lines fail the release gate and how
# build\core-warnings-allowlist.txt accepts one. Plain PowerShell: runs in pwsh and Windows
# PowerShell. CI runs it; by hand: .\build\tests\CoreWarnings.Tests.ps1

$ErrorActionPreference = 'Stop'
. (Join-Path $PSScriptRoot '..\CoreWarnings.ps1')
$failures = 0

function Test-That([string]$Name, [bool]$Condition) {
    if ($Condition) { Write-Host "ok   $Name" }
    else { Write-Host "FAIL $Name"; $script:failures++ }
}

$dir = Join-Path ([IO.Path]::GetTempPath()) ("svoray-warn-" + [guid]::NewGuid().ToString('N'))
New-Item -ItemType Directory -Path $dir | Out-Null
try {
    $output = "WARN[0000] legacy DNS servers is deprecated in sing-box 1.12.0`nINFO something else`nWARN[0000] inbound field sniff is DEPRECATED and will be removed"
    $none = Join-Path $dir 'missing.txt'

    $found = @(Get-UnallowedDeprecations $output $none)
    Test-That 'without an allowlist every deprecation is reported' ($found.Count -eq 2)
    Test-That 'other lines are not reported' (-not ($found -join "`n").Contains('something else'))
    Test-That 'clean output reports nothing' (@(Get-UnallowedDeprecations "INFO all fine`n" $none).Count -eq 0)

    $list = Join-Path $dir 'allow.txt'
    Set-Content -LiteralPath $list -Value "# a comment`n`nlegacy DNS servers :: the config still uses them until the DNS rewrite"
    $found = @(Get-UnallowedDeprecations $output $list)
    Test-That 'an allowlisted message is accepted' ($found.Count -eq 1 -and $found[0].Contains('sniff'))

    Set-Content -LiteralPath $list -Value 'LEGACY dns SERVERS :: reason'
    Test-That 'the match ignores case' (@(Get-UnallowedDeprecations $output $list).Count -eq 1)

    Set-Content -LiteralPath $list -Value 'legacy DNS servers'
    $threw = $false
    try { Read-CoreWarningAllowlist $list | Out-Null } catch { $threw = $true }
    Test-That 'an entry without a reason is an error' $threw

    Set-Content -LiteralPath $list -Value 'legacy DNS servers :: '
    $threw = $false
    try { Read-CoreWarningAllowlist $list | Out-Null } catch { $threw = $true }
    Test-That 'an empty reason is an error' $threw

    $real = Join-Path $PSScriptRoot '..\core-warnings-allowlist.txt'
    $threw = $false
    try { Read-CoreWarningAllowlist $real | Out-Null } catch { $threw = $true }
    Test-That 'the checked-in allowlist parses' (-not $threw)
}
finally {
    Remove-Item -LiteralPath $dir -Recurse -Force -ErrorAction SilentlyContinue
}

if ($failures -gt 0) { Write-Host "$failures check(s) failed."; exit 1 }
Write-Host 'All checks passed.'
