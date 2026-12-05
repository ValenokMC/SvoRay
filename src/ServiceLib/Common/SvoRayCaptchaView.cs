namespace ServiceLib.Common;

/// <summary>Where a FreeTurn captcha page is shown.</summary>
public enum ESvoRayCaptchaOpen
{
    /// <summary>In SvoRay's own small window (WebView2), which closes once the captcha is solved.</summary>
    InSvoRay,

    /// <summary>In the user's browser, as before: the WebView2 Runtime is missing or did not start.</summary>
    InBrowser,
}

/// <summary>What the captcha window lets a page navigate to.</summary>
public enum ESvoRayCaptchaNavigation
{
    Allow,
    Block,
}

/// <summary>
/// The decisions around FreeTurn's captcha window, kept here so they can be tested: when it opens
/// by itself, where the page is shown, and which pages it may show.
/// </summary>
/// <remarks>
/// The window shows the FreeTurn client's own page (<see cref="SvoRayFreeTurnClient.CaptchaPageUrl"/>,
/// served on loopback), which hands VK's captcha to the user and the token back to the client;
/// under the kill switch and while FreeTurn is the tunnel, that page is all that can load anyway.
/// VK's own pages are let through for a captcha that moves there, over https only. Anything else
/// is blocked, not opened elsewhere: nothing a page asks for reaches a command line.
/// </remarks>
public static class SvoRayCaptchaView
{
    /// <summary>The hosts of VK a captcha may move to, with their subdomains.</summary>
    public static IReadOnlyList<string> VkHosts { get; } = ["vk.com", "vk.ru"];

    /// <summary>
    /// The captcha window's WebView2 profile: SvoRay's own folder in the user's local app data
    /// (<paramref name="localAppData"/>), never the program folder and never one named by an
    /// environment variable (those are removed at startup, <see cref="SvoRayProcessEnvironment"/>).
    /// </summary>
    public static string UserDataFolder(string localAppData) => Path.Combine(localAppData, Global.AppName, "WebView2");

    /// <summary>
    /// Whether the captcha opens by itself when it is asked for: only in SvoRay's window and only
    /// while SvoRay is on screen (minimised counts). From the tray, or without WebView2, the home
    /// screen and the tray notification offer it as before, and nothing pops up unasked.
    /// </summary>
    public static bool OpensByItself(bool windowShown, bool webViewUsable) => windowShown && webViewUsable;

    /// <summary>Where «Открыть капчу» (or the notification) shows the page.</summary>
    public static ESvoRayCaptchaOpen Where(bool webViewUsable)
        => webViewUsable ? ESvoRayCaptchaOpen.InSvoRay : ESvoRayCaptchaOpen.InBrowser;

    /// <summary>Whether the captcha window may show <paramref name="url"/>, for itself or a frame in it.</summary>
    public static ESvoRayCaptchaNavigation Check(string? url)
    {
        // An empty frame, which pages make for their own scripts; it loads nothing from anywhere.
        if (url is "about:blank" or "about:srcdoc")
        {
            return ESvoRayCaptchaNavigation.Allow;
        }
        if (!Uri.TryCreate(url, UriKind.Absolute, out var uri) || uri.UserInfo.Length > 0)
        {
            return ESvoRayCaptchaNavigation.Block;
        }
        if (uri.Scheme == Uri.UriSchemeHttp
            && uri.Port == SvoRayFreeTurnClient.CaptchaPagePort
            && (uri.Host == "localhost" || uri.Host == "127.0.0.1"))
        {
            return ESvoRayCaptchaNavigation.Allow;
        }
        if (uri.Scheme == Uri.UriSchemeHttps && uri.IsDefaultPort
            && VkHosts.Any(host => uri.Host.Equals(host, StringComparison.OrdinalIgnoreCase)
                || uri.Host.EndsWith("." + host, StringComparison.OrdinalIgnoreCase)))
        {
            return ESvoRayCaptchaNavigation.Allow;
        }
        return ESvoRayCaptchaNavigation.Block;
    }
}
