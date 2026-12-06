# Checks build\Stop-SvoRayProcesses.ps1, which the installer runs before it replaces or removes
# SvoRay: it picks only the processes whose program lies inside the SvoRay folder. Every case runs
# with -ListOnly, so nothing is ever stopped. Plain PowerShell, no modules: runs in pwsh and
# Windows PowerShell. CI runs it; by hand: .\build\tests\Stop-SvoRayProcesses.Tests.ps1

$ErrorActionPreference = 'Stop'
$script = [IO.Path]::GetFullPath((Join-Path $PSScriptRoot '..\Stop-SvoRayProcesses.ps1'))
$iss = [IO.Path]::GetFullPath((Join-Path $PSScriptRoot '..\SvoRay.iss'))
$failures = 0

function New-Process([int]$Id, [string]$Path) {
    [pscustomobject]@{ ProcessId = $Id; ExecutablePath = $Path }
}

function Test-Case([string]$Name, [string]$AppDir, [object[]]$Processes, [int[]]$Expected) {
    $actual = @(& $script -AppDir $AppDir -ListOnly -Processes $Processes)
    $got = ($actual | ForEach-Object { [int]$_ }) -join ','
    $want = $Expected -join ','
    if ($got -ne $want) {
        Write-Host "FAIL ${Name}: expected [$want], got [$got]"
        $script:failures++
    } else {
        Write-Host "ok   $Name"
    }
}

$app = 'C:\Program Files\SvoRay'
$running = @(
    (New-Process 40 "$app\bin\xray\xray.exe"),
    (New-Process 41 "$app\bin\sing_box\sing-box.exe"),
    (New-Process 42 "$app\bin\freeturn\freeturn-client.exe"),
    (New-Process 10 "$app\SvoRay.exe"),
    # Another program's cores, and a copy of SvoRay elsewhere: never stopped.
    (New-Process 50 'C:\Tools\xray\xray.exe'),
    (New-Process 51 'C:\Program Files\OtherVpn\sing-box.exe'),
    (New-Process 52 'C:\Users\someone\Downloads\SvoRay\SvoRay.exe'),
    # A folder whose name only starts like the SvoRay folder.
    (New-Process 53 'C:\Program Files\SvoRay2\xray.exe'),
    # Another program inside the folder, and a process whose path cannot be read.
    (New-Process 54 "$app\bin\other.exe"),
    (New-Process 55 $null)
)

Test-Case 'only SvoRay''s own processes, the GUI first' $app $running @(10, 40, 41, 42)
Test-Case 'a trailing separator and another case' 'c:\program files\svoray\' $running @(10, 40, 41, 42)
Test-Case 'a relative path through ..' 'C:\Program Files\SvoRay\bin\..' $running @(10, 40, 41, 42)
Test-Case 'nothing running' $app @() @()
Test-Case 'a drive''s root is never the SvoRay folder' 'C:\' $running @()
Test-Case 'another folder' 'C:\Program Files\SvoRay3' $running @()

# The real process list, for a folder nothing runs from: lists nothing and stops nothing.
$empty = Join-Path ([IO.Path]::GetTempPath()) "svoray-stop-test-$([guid]::NewGuid().ToString('N'))"
$real = @(& $script -AppDir $empty -ListOnly)
if ($real.Count -ne 0) {
    Write-Host "FAIL the real process list: expected nothing for $empty, got [$($real -join ',')]"
    $failures++
} else {
    Write-Host 'ok   the real process list'
}

# The installer stops processes only through the script, never by image name.
$setup = [IO.File]::ReadAllText($iss)
if ($setup -match '(?i)taskkill') {
    Write-Host 'FAIL SvoRay.iss still stops processes by image name (taskkill)'
    $failures++
} elseif ($setup -notmatch 'Stop-SvoRayProcesses\.ps1') {
    Write-Host 'FAIL SvoRay.iss does not run Stop-SvoRayProcesses.ps1'
    $failures++
} else {
    Write-Host 'ok   SvoRay.iss uses the script'
}

if ($failures -gt 0) {
    throw "$failures Stop-SvoRayProcesses test(s) failed"
}
Write-Host 'All Stop-SvoRayProcesses tests passed'
