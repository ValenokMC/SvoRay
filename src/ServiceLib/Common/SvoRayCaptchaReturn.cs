namespace ServiceLib.Common;

/// <summary>What SvoRay does once a FreeTurn captcha is solved in the browser.</summary>
public enum ESvoRayCaptchaReturn
{
    /// <summary>Show the window (restored if it was minimised) and bring it to the front.</summary>
    BringToFront,

    /// <summary>Stay in the tray and say so in a tray notification.</summary>
    TrayNotice,
}

/// <summary>
/// After a FreeTurn captcha the user is left in the browser; SvoRay comes back to the front, but
/// only to where it was: a window that was on screen (or minimised) when the captcha was asked
/// for, or is now, is brought forward; one that sat in the tray stays there. The browser is never
/// touched - it is the user's, with their other tabs.
/// </summary>
public static class SvoRayCaptchaReturn
{
    /// <param name="visibleWhenAsked">The window was shown (minimised counts) when the captcha was asked for.</param>
    /// <param name="visibleNow">The window is shown now (minimised counts), e.g. after a click on the captcha notification.</param>
    public static ESvoRayCaptchaReturn Decide(bool visibleWhenAsked, bool visibleNow)
        => visibleWhenAsked || visibleNow ? ESvoRayCaptchaReturn.BringToFront : ESvoRayCaptchaReturn.TrayNotice;
}
