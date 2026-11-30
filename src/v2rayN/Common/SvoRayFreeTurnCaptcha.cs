using ServiceLib.Services;
using v2rayN.Views;

namespace v2rayN.Common;

/// <summary>
/// Opens the FreeTurn client's captcha page, the one way every button and notification uses:
/// always SvoRay's own constant address, in SvoRay's captcha window (<see cref="SvoRayCaptchaWindow"/>)
/// or, without WebView2, through the running Explorer from a fixed path, so the browser runs with
/// the user's rights and outside SvoRay's job. Nothing from the client's log reaches the command
/// line, and no browser is started with SvoRay's administrator rights.
/// </summary>
public static class SvoRayFreeTurnCaptcha
{
    /// <summary>A fixed path, like pnputil's in WindowsUtils: nothing an environment can redirect.</summary>
    public const string ExplorerPath = @"C:\Windows\explorer.exe";

    /// <summary>
    /// Whether the page can be opened here: in SvoRay's captcha window, or the browser through
    /// Explorer at its usual place. Without either the address is copied instead.
    /// </summary>
    public static bool CanOpen => SvoRayCaptchaWindow.IsUsable || File.Exists(ExplorerPath);

    /// <summary>The captcha a running FreeTurn client waits for, if any.</summary>
    public static bool IsWaiting()
    {
        return SvoRayFreeTurnManager.Instance.GetStatuses().Any(s =>
            s.State == ESvoRayFreeTurnState.WaitingForCaptcha && s.CaptchaUrl == SvoRayFreeTurnClient.CaptchaPageUrl);
    }

    /// <summary>
    /// Shows the captcha: in SvoRay's own window over the main one (brought on screen first), or,
    /// without a working WebView2, in the browser. False when neither could, and nothing else was tried.
    /// </summary>
    public static bool Open()
    {
        if (SvoRayCaptchaView.Where(SvoRayCaptchaWindow.IsUsable) == ESvoRayCaptchaOpen.InSvoRay
            && Application.Current?.MainWindow is MainWindow main)
        {
            main.ShowHideWindow(true);
            SvoRayCaptchaWindow.ShowOver(main);
            return true;
        }
        return OpenInBrowser();
    }

    /// <summary>Opens the page in the user's browser; false when it could not.</summary>
    public static bool OpenInBrowser()
    {
        if (!File.Exists(ExplorerPath))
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
