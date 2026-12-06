namespace ServiceLib.Services;

/// <summary>
/// Brings SvoRay back when its installer does not. The installer starts the new build only after
/// a successful install; when it fails (it rolls back to the old build) nothing would start SvoRay
/// again, and the computer would stay without the VPN and without the kill switch until someone
/// noticed. SvoRay cannot wait for the installer itself - the installer ends it first - so a small
/// hidden Windows PowerShell waits instead: it lives in System32, outside the program folder the
/// installer clears of SvoRay's processes.
/// </summary>
/// <remarks>
/// The script uses .NET calls and language keywords only, no cmdlets, so it loads no module (a
/// module path the user can write to would otherwise run code elevated). It waits for the very
/// process SvoRay started (by id and start time, so a reused id is not mistaken for it), takes its
/// exit code, and starts SvoRay with <see cref="SvoRayUpdateRelaunch.InstallerExitArg"/> when the
/// install failed, or when it succeeded and the new build did not appear within a minute. Only
/// SvoRay's own exe path is passed in, which the installer keeps administrator-only.
/// </remarks>
public static class SvoRayUpdateWatcher
{
    private static readonly string _tag = "SvoRayUpdateWatcher";

    /// <summary>How long a successful installer is given to start the new build before the watcher does.</summary>
    public static readonly TimeSpan RelaunchWait = TimeSpan.FromSeconds(60);

    /// <summary>The script for one installer run, on a single line (it goes on a command line).</summary>
    public static string BuildScript(int installerId, long installerStartFileTimeUtc, string exePath)
    {
        var exe = Quote(exePath);
        var name = Quote(Path.GetFileNameWithoutExtension(exePath));
        var halfSeconds = (int)(RelaunchWait.TotalSeconds * 2);
        string[] lines =
        [
            "$ErrorActionPreference = 'Stop'",
            $"$exe = {exe}",
            $"try {{ $p = [System.Diagnostics.Process]::GetProcessById({installerId}); if ($p.StartTime.ToFileTimeUtc() -ne {installerStartFileTimeUtc}) {{ exit }}; $null = $p.Handle }} catch {{ exit }}",
            "$p.WaitForExit()",
            "$code = $p.ExitCode",
            $"function Test-SvoRay {{ foreach ($q in [System.Diagnostics.Process]::GetProcessesByName({name})) {{ try {{ if ([string]::Equals($q.MainModule.FileName, $exe, [System.StringComparison]::OrdinalIgnoreCase)) {{ return $true }} }} catch {{ }} }}; return $false }}",
            $"if ($code -eq 0) {{ for ($i = 0; $i -lt {halfSeconds}; $i++) {{ if (Test-SvoRay) {{ exit }}; [System.Threading.Thread]::Sleep(500) }} }}",
            $"if (-not (Test-SvoRay)) {{ $null = [System.Diagnostics.Process]::Start($exe, '{SvoRayUpdateRelaunch.InstallerExitArg}' + $code) }}",
        ];
        return string.Join("; ", lines);
    }

    /// <summary>
    /// A PowerShell single-quoted string. Windows PowerShell also ends such a string at the
    /// typographic single quotes, so they are doubled as well.
    /// </summary>
    public static string Quote(string value)
    {
        var text = new StringBuilder("'");
        foreach (var c in value)
        {
            if (c is '\'' or '‘' or '’' or '‚' or '‛')
            {
                text.Append(c);
            }
            text.Append(c);
        }
        return text.Append('\'').ToString();
    }

    /// <summary>Starts the watcher for <paramref name="installer"/>; a failure is logged and the update goes on.</summary>
    [SupportedOSPlatform("windows")]
    public static void TryStart(Process installer, string exePath)
    {
        try
        {
            var system = Environment.SystemDirectory;
            var powershell = Path.Combine(system, "WindowsPowerShell", "v1.0", "powershell.exe");
            var info = new ProcessStartInfo
            {
                FileName = powershell,
                UseShellExecute = false,
                CreateNoWindow = true,
                WorkingDirectory = system,
            };
            foreach (var arg in new[] { "-NoProfile", "-NonInteractive", "-WindowStyle", "Hidden", "-Command",
                         BuildScript(installer.Id, installer.StartTime.ToFileTimeUtc(), exePath) })
            {
                info.ArgumentList.Add(arg);
            }
            // Only the system's own modules, whatever the user's environment says.
            info.Environment["PSModulePath"] = Path.Combine(system, "WindowsPowerShell", "v1.0", "Modules");
            using var _ = Process.Start(info);
        }
        catch (Exception ex)
        {
            Logging.SaveLog($"{_tag}: not started: {ex.GetType().Name}");
        }
    }
}
