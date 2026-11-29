using ServiceLib.Services;

namespace v2rayN.Common;

/// <summary>
/// Opens the FreeTurn client's captcha page, the one way every button and notification uses:
/// always SvoRay's own constant address, through the running Explorer from a fixed path, so the
/// browser runs with the user's rights and outside SvoRay's job. Nothing from the client's log
/// reaches the command line, and nothing is started with SvoRay's administrator rights.
/// </summary>
public static class SvoRayFreeTurnCaptcha
{
    /// <summary>A fixed path, like pnputil's in WindowsUtils: nothing an environment can redirect.</summary>
    public const string ExplorerPath = @"C:\Windows\explorer.exe";

    /// <summary>Whether the page can be opened here; without Explorer at its usual place the address is copied instead.</summary>
    public static bool CanOpen => File.Exists(ExplorerPath);

    /// <summary>The captcha a running FreeTurn client waits for, if any.</summary>
    public static bool IsWaiting()
    {
        return SvoRayFreeTurnManager.Instance.GetStatuses().Any(s =>
            s.State == ESvoRayFreeTurnState.WaitingForCaptcha && s.CaptchaUrl == SvoRayFreeTurnClient.CaptchaPageUrl);
    }

    /// <summary>Opens the page; false when it could not, and then nothing else was tried.</summary>
    public static bool Open()
    {
        if (!CanOpen)
        {
            return false;
        }
        try
        {
            Process.Start(new ProcessStartInfo(ExplorerPath) { UseShellExecute = false, ArgumentList = { SvoRayFreeTurnClient.CaptchaPageUrl } });
            return true;
        }
        catch (Exception ex) when (ex is Win32Exception or InvalidOperationException)
        {
            Logging.SaveLog("SvoRayFreeTurnCaptcha", ex);
            return false;
        }
    }
}
