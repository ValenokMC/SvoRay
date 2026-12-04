using System.Diagnostics;
using System.Net;
using System.Net.NetworkInformation;

namespace ServiceLib.Services;

public enum ESvoRayStartFailure
{
    Unknown,
    CoreMissing,
    PortInUse,
    TunAdapter,
}

/// <summary>
/// Turns what is known about a failed start into one sentence that says what to do. The causes
/// are told apart by <see cref="Classify"/>, the holder of a port is looked up by
/// <see cref="FindPortHolder"/>.
/// </summary>
public static class SvoRayStartError
{
    public static ESvoRayStartFailure Classify(bool coreFileMissing, bool portHeldByOther, bool tunMode)
    {
        if (coreFileMissing)
        {
            return ESvoRayStartFailure.CoreMissing;
        }
        if (portHeldByOther)
        {
            return ESvoRayStartFailure.PortInUse;
        }
        return tunMode ? ESvoRayStartFailure.TunAdapter : ESvoRayStartFailure.Unknown;
    }

    public static string TextFor(ESvoRayStartFailure failure, int port, string? holder)
    {
        return failure switch
        {
            ESvoRayStartFailure.CoreMissing => ResUI.SvoRayStartCoreMissing,
            ESvoRayStartFailure.PortInUse => holder.IsNullOrEmpty()
                ? string.Format(ResUI.SvoRayStartPortInUse, port)
                : string.Format(ResUI.SvoRayStartPortInUseBy, port, holder),
            ESvoRayStartFailure.TunAdapter => ResUI.SvoRayStartTunAdapter,
            _ => ResUI.SvoRayConnectionStartFailed,
        };
    }

    /// <summary>Whether something listens on the loopback TCP <paramref name="port"/>.</summary>
    public static bool IsPortListening(int port)
    {
        try
        {
            return IPGlobalProperties.GetIPGlobalProperties().GetActiveTcpListeners().Any(e => e.Port == port);
        }
        catch (Exception ex)
        {
            Logging.SaveLog("SvoRayStartError", ex);
            return false;
        }
    }

    /// <summary>
    /// The name of the program listening on TCP <paramref name="port"/>, from <c>netstat -ano</c>;
    /// null when it cannot be told. Cheap enough for the error path, which runs once.
    /// </summary>
    public static string? FindPortHolder(int port)
    {
        if (!OperatingSystem.IsWindows())
        {
            return null;
        }
        try
        {
            var netstat = Path.Combine(Environment.SystemDirectory, "netstat.exe");
            using var process = Process.Start(new ProcessStartInfo(netstat, "-ano -p TCP")
            {
                RedirectStandardOutput = true,
                UseShellExecute = false,
                CreateNoWindow = true,
            });
            if (process is null)
            {
                return null;
            }
            var output = process.StandardOutput.ReadToEnd();
            process.WaitForExit(3000);
            var pid = ParseListeningPid(output, port);
            return pid is { } id ? Process.GetProcessById(id).ProcessName : null;
        }
        catch (Exception ex)
        {
            Logging.SaveLog("SvoRayStartError", ex);
            return null;
        }
    }

    /// <summary>The owner of the LISTENING line for <paramref name="port"/> in <c>netstat -ano</c> output.</summary>
    public static int? ParseListeningPid(string output, int port)
    {
        foreach (var raw in output.Split('\n'))
        {
            var parts = raw.Split(' ', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
            if (parts.Length >= 5 && parts[0] == "TCP" && parts[3] == "LISTENING"
                && parts[1].EndsWith(":" + port, StringComparison.Ordinal)
                && int.TryParse(parts[4], out var pid))
            {
                return pid;
            }
        }
        return null;
    }
}
