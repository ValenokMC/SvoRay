# Checks build\Test-FreeTurnClient.ps1, the release gate's check of the FreeTurn client: the flags
# it reads from SvoRay's source and from a client's help, and whole runs against made-up clients
# (batch files that print a help text), so no real client and no network is needed.
# Plain PowerShell: runs in pwsh and Windows PowerShell on Windows. CI runs it; by hand:
# .\build\tests\Test-FreeTurnClient.Tests.ps1

$ErrorActionPreference = 'Stop'
$script = [IO.Path]::GetFullPath((Join-Path $PSScriptRoot '..\Test-FreeTurnClient.ps1'))
. $script
$failures = 0

function Test-That([string]$Name, [bool]$Condition) {
    if ($Condition) { Write-Host "ok   $Name" }
    else { Write-Host "FAIL $Name"; $script:failures++ }
}

# The real command line: what SvoRay passes today has to be found.
$realSource = Join-Path $PSScriptRoot '..\..\src\ServiceLib\Common\SvoRayFreeTurnLink.cs'
$real = @(Get-SvoRayFreeTurnFlags (Get-Content -LiteralPath $realSource -Raw -Encoding utf8))
foreach ($flag in @('listen', 'peer', 'provider', 'mode', 'links', 'dns-mode', 'vk-cookies-file')) {
    Test-That "SvoRay's source passes -$flag" ($real -contains $flag)
}
Test-That 'each flag is listed once' ($real.Count -eq @($real | Select-Object -Unique).Count)

$source = @'
public IReadOnlyList<string> BuildArguments(int listenPort, string? callLink)
{
    var args = new List<string> { $"-listen=127.0.0.1:{listenPort}", $"-peer={Peer}", $"-provider={Provider}", "-mode=udp" };
    if (Streams > 0) { args.Add($"-n={Streams}"); }
    return args;
}
public string Other() => "-not-a-flag=1";
'@
$flags = @(Get-SvoRayFreeTurnFlags $source)
Test-That 'flags come from BuildArguments only' (($flags -join ',') -eq 'listen,peer,provider,mode,n')

$threw = $false
try { Get-SvoRayFreeTurnFlags 'class Nothing { }' | Out-Null } catch { $threw = $true }
Test-That 'a source without BuildArguments is an error' $threw
$threw = $false
try { Get-SvoRayFreeTurnFlags 'BuildArguments() { var a = Join(x); return args; }' | Out-Null } catch { $threw = $true }
Test-That 'a BuildArguments with no flags to find is an error, not a pass' $threw

$help = "Usage of client:`n  -listen string`n    `tlocal ip:port (default `"127.0.0.1:9000`")`n  -n int`n    `t-peer is required`n  -vk-cookies-file string`n    `tpath`n"
$offered = @(Get-HelpFlags $help)
Test-That 'flags are read from the usage lines' (($offered -join ',') -eq 'listen,n,vk-cookies-file')
Test-That 'a flag named only in a description does not count' ($offered -notcontains 'peer')
Test-That 'missing flags are named' ((@(Get-MissingFlags @('listen', 'peer', 'n') $offered) -join ',') -eq 'peer')
Test-That 'names compare exactly' (@(Get-MissingFlags @('Listen') $offered).Count -eq 1)

# Whole runs against made-up clients.
$dir = Join-Path ([IO.Path]::GetTempPath()) ("svoray-freeturn-" + [guid]::NewGuid().ToString('N'))
New-Item -ItemType Directory -Path $dir | Out-Null
function New-FakeClient([string]$Name, [string[]]$Flags, [int]$ExitCode = 0, [switch]$Hang) {
    $lines = @('@echo off', 'echo Usage of client: 1>&2')
    foreach ($flag in $Flags) { $lines += "echo   -$flag string 1>&2"; $lines += "echo     description 1>&2" }
    if ($Hang) { $lines += 'ping -n 6 127.0.0.1 >nul' }
    $lines += "exit /b $ExitCode"
    $path = Join-Path $dir "$Name.cmd"
    [IO.File]::WriteAllText($path, ($lines -join "`r`n") + "`r`n", [Text.Encoding]::ASCII)
    $path
}
function Test-Run([string]$Exe, [int]$Timeout = 30) {
    $src = Join-Path $dir 'Link.cs'
    [IO.File]::WriteAllText($src, $source)
    try { & $script -Exe $Exe -Source $src -TimeoutSeconds $Timeout 6>$null | Out-Null; 'passed' }
    catch { "$_" }
}
try {
    $all = @('listen', 'peer', 'provider', 'mode', 'n', 'debug')
    Test-That 'a client that offers every flag passes' ((Test-Run (New-FakeClient 'good' $all)) -eq 'passed')
    Test-That 'exit code 2 (a custom usage) passes too' ((Test-Run (New-FakeClient 'two' $all -ExitCode 2)) -eq 'passed')
    $result = Test-Run (New-FakeClient 'renamed' @('listen', 'peer', 'provider', 'tunnel-mode', 'n'))
    Test-That 'a client that dropped a flag fails and names it' ($result -like '*lacks flags SvoRay passes: -mode.*')
    $result = Test-Run (New-FakeClient 'crash' $all -ExitCode 3)
    Test-That 'a client that exits with another code fails' ($result -like '*exited with code 3*')
    $result = Test-Run (New-FakeClient 'hang' $all -Hang) 1
    Test-That 'a client that does not exit fails' ($result -like '*did not exit within 1 s*')
    $result = Test-Run (Join-Path $dir 'missing.exe')
    Test-That 'a missing client fails' ($result -like '*not found*')
}
finally {
    Remove-Item -LiteralPath $dir -Recurse -Force -ErrorAction SilentlyContinue
}

if ($failures -gt 0) { Write-Host "$failures check(s) failed."; exit 1 }
Write-Host 'All checks passed.'
