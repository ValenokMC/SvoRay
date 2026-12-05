<#
Stops SvoRay and the programs it runs before the installer replaces or removes them: only the
processes whose program lies inside the SvoRay folder (-AppDir). Another program's xray.exe or
sing-box.exe, or a copy of SvoRay in some other folder, keeps running.

build\SvoRay.iss runs it, elevated, before an install and before an uninstall. -ListOnly prints
the process ids it would stop and stops nothing; -Processes replaces the list of running
processes (objects with ProcessId and ExecutablePath). The tests in build\tests use both.
Plain ASCII, so Windows PowerShell 5.1 reads it without a BOM.
#>
param(
    [Parameter(Mandatory = $true)][string]$AppDir,
    [switch]$ListOnly,
    [object[]]$Processes
)

$ErrorActionPreference = 'Stop'

# The GUI first: once it is gone it cannot start a core again. The FreeTurn client ends with the
# GUI's job; it is listed for one still exiting, which would hold its EXE open.
$names = @('SvoRay.exe', 'xray.exe', 'sing-box.exe', 'freeturn-client.exe')

function Get-SvoRayProcessIds([object[]]$Candidates, [string]$Folder) {
    try {
        $root = [IO.Path]::GetFullPath($Folder).TrimEnd('\') + '\'
    } catch {
        return @()
    }
    if ($root.Length -le 4) {
        # A drive's root is never the SvoRay folder; everything would be inside it.
        return @()
    }
    $picked = foreach ($candidate in $Candidates) {
        $path = [string]$candidate.ExecutablePath
        if (-not $path) { continue }
        try { $full = [IO.Path]::GetFullPath($path) } catch { continue }
        $name = [IO.Path]::GetFileName($full)
        $rank = -1
        for ($i = 0; $i -lt $names.Count; $i++) {
            if ($names[$i] -ieq $name) { $rank = $i }
        }
        if ($rank -lt 0) { continue }
        if (-not $full.StartsWith($root, [StringComparison]::OrdinalIgnoreCase)) { continue }
        [pscustomobject]@{ Id = [int]$candidate.ProcessId; Rank = $rank }
    }
    return @($picked | Sort-Object Rank, Id | ForEach-Object { $_.Id })
}

if ($null -eq $Processes) {
    $filter = ($names | ForEach-Object { "Name='$_'" }) -join ' OR '
    try {
        $Processes = @(Get-CimInstance -ClassName Win32_Process -Filter $filter)
    } catch {
        Write-Output "Could not list the processes: $($_.Exception.GetType().Name)"
        $Processes = @()
    }
}

$ids = @(Get-SvoRayProcessIds $Processes $AppDir)
if ($ListOnly) {
    $ids
    return
}
foreach ($id in $ids) {
    try {
        Stop-Process -Id $id -Force -ErrorAction Stop
    } catch {
        # Already gone, or exiting: the installer's own retry covers a file still in use.
    }
}
