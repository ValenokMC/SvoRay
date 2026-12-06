param(
    # The FreeTurn client a release ships (bin\freeturn\freeturn-client.exe of a publish).
    [string]$Exe,
    # The C# file that builds the client's command line (SvoRayFreeTurnLink.BuildArguments).
    [string]$Source = (Join-Path $PSScriptRoot '..\src\ServiceLib\Common\SvoRayFreeTurnLink.cs'),
    # How long the client may take to print its help.
    [int]$TimeoutSeconds = 30
)

# Checks that the FreeTurn client a release ships still takes SvoRay's command line: the exe runs
# on this machine, and its "-h" help lists every flag SvoRayFreeTurnLink.BuildArguments passes.
# A client release that renamed or dropped one of them fails the gate instead of reaching users,
# whose FreeTurn connections would otherwise stop with "flag provided but not defined".
# Offline: "-h" only prints the help (Go's flag package) and exits; nothing reaches VK.
# Verify-Build.ps1 runs it; build\tests\Test-FreeTurnClient.Tests.ps1 dot-sources it for its functions.

$ErrorActionPreference = 'Stop'

# The flags BuildArguments passes ("-name=value" literals in its body). A refactor that leaves
# nothing to find must not make the check pass on an empty list, so a few anchors are required.
function Get-SvoRayFreeTurnFlags {
    param([string]$SourceText)
    $method = [regex]::Match($SourceText, '(?s)\bBuildArguments\s*\(.*?\breturn args;')
    if (-not $method.Success) { throw 'SvoRayFreeTurnLink.BuildArguments was not found (or no longer ends with "return args;").' }
    $flags = @([regex]::Matches($method.Value, '"-([a-z][a-z0-9-]*)=') | ForEach-Object { $_.Groups[1].Value } | Select-Object -Unique)
    foreach ($anchor in @('listen', 'peer', 'provider')) {
        if ($flags -notcontains $anchor) { throw "BuildArguments no longer shows -$anchor as a literal; update Test-FreeTurnClient.ps1." }
    }
    $flags
}

# The flags a Go program's usage text names: lines such as "  -listen string". Descriptions are
# indented with a tab, so a description that starts with a flag's name does not count.
function Get-HelpFlags {
    param([string]$HelpText)
    @([regex]::Matches($HelpText, '(?m)^ {1,4}--?([A-Za-z0-9][A-Za-z0-9_.-]*)') | ForEach-Object { $_.Groups[1].Value } | Select-Object -Unique)
}

# The flags SvoRay passes that the help does not list.
function Get-MissingFlags {
    param([string[]]$Passed, [string[]]$Offered)
    @($Passed | Where-Object { $Offered -cnotcontains $_ })
}

# Runs "<exe> -h" with both streams read (Go prints its usage to stderr) and a time limit. A
# Process object, not "& exe 2>&1": Windows PowerShell turns native stderr into error records.
function Invoke-ClientHelp {
    param([string]$Path, [int]$Seconds)
    $info = New-Object System.Diagnostics.ProcessStartInfo
    $info.FileName = $Path
    $info.Arguments = '-h'
    $info.UseShellExecute = $false
    $info.CreateNoWindow = $true
    $info.RedirectStandardOutput = $true
    $info.RedirectStandardError = $true
    $info.StandardOutputEncoding = [Text.Encoding]::UTF8
    $info.StandardErrorEncoding = [Text.Encoding]::UTF8
    $info.WorkingDirectory = [IO.Path]::GetTempPath()
    $process = [Diagnostics.Process]::Start($info)
    try {
        $stdout = $process.StandardOutput.ReadToEndAsync()
        $stderr = $process.StandardError.ReadToEndAsync()
        if (-not $process.WaitForExit($Seconds * 1000)) {
            $process.Kill()
            throw "$Path -h did not exit within $Seconds s."
        }
        $process.WaitForExit()
        [pscustomobject]@{ ExitCode = $process.ExitCode; Output = $stdout.Result + "`n" + $stderr.Result }
    }
    finally { $process.Dispose() }
}

if ($MyInvocation.InvocationName -eq '.') { return }

if (-not $Exe) { throw 'Give -Exe, the FreeTurn client to check.' }
if (-not (Test-Path -LiteralPath $Exe -PathType Leaf)) { throw "FreeTurn client not found: $Exe" }
$passed = @(Get-SvoRayFreeTurnFlags (Get-Content -LiteralPath $Source -Raw -Encoding utf8))
$help = Invoke-ClientHelp $Exe $TimeoutSeconds
# Go's flag package exits with 0 after -h (2 in programs that set their own usage); anything else
# is a crash or a client that did not start.
if ($help.ExitCode -ne 0 -and $help.ExitCode -ne 2) {
    throw "The FreeTurn client exited with code $($help.ExitCode) on -h:`n$($help.Output)"
}
$offered = @(Get-HelpFlags $help.Output)
$missing = @(Get-MissingFlags $passed $offered)
if ($missing.Count -gt 0) {
    throw "The FreeTurn client's help lacks flags SvoRay passes: -$($missing -join ', -'). Help:`n$($help.Output)"
}
Write-Host "FreeTurn client: its help lists all $($passed.Count) flags SvoRay passes (-$($passed -join ', -'))."
exit 0
