namespace ServiceLib.Common;

/// <summary>What the VK sign-in window does with a page it is asked to show.</summary>
public enum ESvoRayVkLoginNavigation
{
    /// <summary>A VK page: shown in the window.</summary>
    Allow,

    /// <summary>Another site the user clicked through to: opened in the user's browser (<see cref="SvoRayUrlOpener"/>), not here.</summary>
    OpenInBrowser,

    Block,
}

/// <summary>
/// The decisions around FreeTurn's VK sign-in window, kept here so they can be tested: when it
/// opens by itself, which pages it shows, and when the sign-in is done.
/// </summary>
/// <remarks>
/// The window (WebView2, an InPrivate session in SvoRay's own profile folder) opens VK's own sign-in
/// page; once the account is signed in, the cookies WebView2 would send to
/// <see cref="CookieUrl"/> go to <see cref="SvoRayVkSession"/> and the window closes. Only VK's
/// pages are shown, over https; a link to another site the user clicks opens in their browser,
/// and nothing a page asks for by itself leaves the window.
/// </remarks>
public static class SvoRayVkLogin
{
    /// <summary>Where the sign-in starts: VK's front page, which offers the sign-in to a signed-out browser.</summary>
    public const string StartUrl = "https://vk.ru/";

    /// <summary>The address whose cookies the FreeTurn client sends (its web_token request goes there).</summary>
    public const string CookieUrl = "https://login.vk.ru/";

    /// <summary>The hosts of VK the window shows, with their subdomains.</summary>
    public static IReadOnlyList<string> VkHosts { get; } = ["vk.ru", "vk.com"];

    /// <summary>VK's sign-in hosts: being on one of them means the sign-in is still going on.</summary>
    private static readonly string[] _signInHosts = ["id.vk.ru", "id.vk.com", "login.vk.ru", "login.vk.com", "oauth.vk.ru", "oauth.vk.com"];

    /// <summary>
    /// The sign-in window's WebView2 profile: SvoRay's own folder in the user's local app data
    /// (<paramref name="localAppData"/>), never the program folder and never one named by an
    /// environment variable (those are removed at startup, <see cref="SvoRayProcessEnvironment"/>).
    /// </summary>
    public static string UserDataFolder(string localAppData) => Path.Combine(localAppData, Global.AppName, "WebView2");

    /// <summary>
    /// Whether the sign-in opens by itself when a FreeTurn client asks for it: only while SvoRay
    /// is on screen (minimised counts) and WebView2 works. From the tray the notification and the
    /// home screen offer it, and nothing pops up unasked.
    /// </summary>
    public static bool OpensByItself(bool windowShown, bool webViewUsable) => windowShown && webViewUsable;

    /// <summary>Whether <paramref name="host"/> is VK's (vk.ru, vk.com or a subdomain).</summary>
    public static bool IsVkHost(string? host)
    {
        return host.IsNotEmpty()
               && VkHosts.Any(vk => host!.Equals(vk, StringComparison.OrdinalIgnoreCase)
                                    || host!.EndsWith("." + vk, StringComparison.OrdinalIgnoreCase));
    }

    /// <summary>
    /// What the window does with <paramref name="url"/>, for itself or (with
    /// <paramref name="isFrame"/>) a frame in it: VK over https is shown; another web address the
    /// user clicked (<paramref name="userInitiated"/>) goes to their browser; the rest is blocked.
    /// </summary>
    public static ESvoRayVkLoginNavigation Check(string? url, bool userInitiated, bool isFrame = false)
    {
        // An empty frame, which pages make for their own scripts; it loads nothing from anywhere.
        if (url is "about:blank" or "about:srcdoc")
        {
            return ESvoRayVkLoginNavigation.Allow;
        }
        if (!Uri.TryCreate(url, UriKind.Absolute, out var uri) || uri.UserInfo.Length > 0)
        {
            return ESvoRayVkLoginNavigation.Block;
        }
        if (uri.Scheme == Uri.UriSchemeHttps && uri.IsDefaultPort && IsVkHost(uri.Host))
        {
            return ESvoRayVkLoginNavigation.Allow;
        }
        if (!isFrame && userInitiated && SvoRayUrlOpener.Normalize(url) is not null)
        {
            return ESvoRayVkLoginNavigation.OpenInBrowser;
        }
        return ESvoRayVkLoginNavigation.Block;
    }

    /// <summary>
    /// Whether the sign-in is done: the window shows a VK page that is not a sign-in page any
    /// more (<paramref name="pageUrl"/>) and the cookies are those of a signed-in account.
    /// </summary>
    public static bool IsDone(string? pageUrl, IEnumerable<KeyValuePair<string, string>>? cookies)
    {
        return Uri.TryCreate(pageUrl, UriKind.Absolute, out var uri)
               && uri.Scheme == Uri.UriSchemeHttps
               && IsVkHost(uri.Host)
               && !_signInHosts.Contains(uri.Host, StringComparer.OrdinalIgnoreCase)
               && SvoRayVkSession.LooksSignedIn(cookies);
    }
}
