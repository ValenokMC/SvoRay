namespace ServiceLib.Tests.Common;

// Inside the namespace: this scope is searched first, so Should() binds to AwesomeAssertions, not to TUnit's global Should().
using AwesomeAssertions;

/// <summary>FreeTurn's VK sign-in window: when it opens, which pages it shows, when the sign-in is done.</summary>
public class SvoRayVkLoginTests
{
    private static readonly KeyValuePair<string, string>[] SignedIn = [KeyValuePair.Create("remixsid", "placeholder")];

    [Test]
    [Arguments(true, true, true)]
    [Arguments(true, false, false)]
    [Arguments(false, true, false)]
    [Arguments(false, false, false)]
    public void OpensByItself_OnlyOnScreenAndWithWebView2(bool windowShown, bool webViewUsable, bool expected)
    {
        SvoRayVkLogin.OpensByItself(windowShown, webViewUsable).Should().Be(expected);
    }

    [Test]
    [Arguments("https://vk.ru/")]
    [Arguments("https://id.vk.ru/auth?return=x")]
    [Arguments("https://login.vk.com/?act=login")]
    [Arguments("https://m.vk.com/feed")]
    [Arguments("about:blank")]
    public void Check_VkOverHttps_ShouldBeShown(string url)
    {
        SvoRayVkLogin.Check(url, userInitiated: false).Should().Be(ESvoRayVkLoginNavigation.Allow);
        SvoRayVkLogin.Check(url, userInitiated: false, isFrame: true).Should().Be(ESvoRayVkLoginNavigation.Allow);
    }

    [Test]
    [Arguments("http://vk.ru/")]
    [Arguments("https://vk.ru:8443/")]
    [Arguments("https://user@vk.ru/")]
    [Arguments("https://vk.ru.example.com/")]
    [Arguments("https://notvk.ru/")]
    [Arguments("file:///C:/Windows/win.ini")]
    [Arguments("javascript:alert(1)")]
    [Arguments("ms-settings:privacy")]
    [Arguments("")]
    [Arguments(null)]
    public void Check_AnythingElseByItself_ShouldBeBlocked(string? url)
    {
        SvoRayVkLogin.Check(url, userInitiated: false).Should().Be(ESvoRayVkLoginNavigation.Block);
    }

    [Test]
    public void Check_AnotherSiteTheUserClicked_ShouldOpenInTheirBrowserButNeverInAFrame()
    {
        SvoRayVkLogin.Check("https://example.com/help", userInitiated: true).Should().Be(ESvoRayVkLoginNavigation.OpenInBrowser);
        SvoRayVkLogin.Check("https://example.com/help", userInitiated: true, isFrame: true).Should().Be(ESvoRayVkLoginNavigation.Block);
        SvoRayVkLogin.Check("ms-settings:privacy", userInitiated: true).Should().Be(ESvoRayVkLoginNavigation.Block,
            "only web addresses go to the browser");
    }

    [Test]
    [Arguments("https://vk.ru/feed", true)]
    [Arguments("https://vk.com/im", true)]
    [Arguments("https://id.vk.ru/auth", false)]
    [Arguments("https://login.vk.ru/", false)]
    [Arguments("https://example.com/", false)]
    [Arguments("http://vk.ru/feed", false)]
    public void IsDone_ShouldNeedASignedInAccountOnAVkPageOutsideTheSignIn(string page, bool expected)
    {
        SvoRayVkLogin.IsDone(page, SignedIn).Should().Be(expected);
        SvoRayVkLogin.IsDone(page, [KeyValuePair.Create("remixsid", "DELETED")]).Should().BeFalse();
        SvoRayVkLogin.IsDone(page, []).Should().BeFalse();
    }

    [Test]
    public void Addresses_ShouldBeVksOwnOverHttps()
    {
        SvoRayVkLogin.Check(SvoRayVkLogin.StartUrl, userInitiated: false).Should().Be(ESvoRayVkLoginNavigation.Allow);
        // The client's web_token request goes to login.vk.ru: its cookies are the ones it needs.
        SvoRayVkLogin.CookieUrl.Should().Be("https://login.vk.ru/");
    }
}
