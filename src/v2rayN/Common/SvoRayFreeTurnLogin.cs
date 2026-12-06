using v2rayN.Views;

namespace v2rayN.Common;

/// <summary>
/// Opens FreeTurn's VK sign-in, the one way every button and notification uses: SvoRay's own
/// sign-in window (<see cref="SvoRayVkLoginWindow"/>) over the main window. There is no browser
/// fallback: the session lives in cookies a browser does not hand to another program, so without
/// WebView2 the user is told what is missing instead.
/// </summary>
public static class SvoRayFreeTurnLogin
{
    /// <summary>Whether the sign-in can be shown here: the WebView2 Runtime is installed and works.</summary>
    public static bool CanOpen => SvoRayVkLoginWindow.IsUsable;

    /// <summary>Whether a running FreeTurn client waits for the VK sign-in.</summary>
    public static bool IsWaiting() => SvoRayFreeTurnManager.Instance.IsWaitingForVkLogin();

    /// <summary>
    /// Shows the sign-in over the main window (brought on screen first). False, with a notice
    /// about WebView2, when it cannot be shown.
    /// </summary>
    public static bool Open()
    {
        if (!CanOpen)
        {
            NoticeManager.Instance.Enqueue(ResUI.SvoRayFreeTurnVkNoWebView);
            return false;
        }
        if (Application.Current?.MainWindow is not MainWindow main)
        {
            return false;
        }
        main.ShowHideWindow(true);
        SvoRayVkLoginWindow.ShowOver(main);
        return true;
    }

    /// <summary>Signs out: the saved session is dropped, and a client that starts again waits for a new sign-in.</summary>
    public static void SignOut()
    {
        if (SvoRayVkSession.Instance.Forget())
        {
            NoticeManager.Instance.Enqueue(ResUI.SvoRayFreeTurnVkLoggedOut);
        }
    }
}
