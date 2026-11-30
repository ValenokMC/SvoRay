namespace ServiceLib.Tests.Common;

// Inside the namespace: this scope is searched first, so Should() binds to AwesomeAssertions, not to TUnit's global Should().
using AwesomeAssertions;

/// <summary>FreeTurn's captcha window: when it opens, where the page goes without WebView2, what it may show.</summary>
public class SvoRayCaptchaViewTests
{
    [Test]
    [Arguments(true, true, true)]
    [Arguments(false, true, false)]
    [Arguments(true, false, false)]
    [Arguments(false, false, false)]
    public void OpensByItself_OnlyOnScreenAndWithWebView2(bool windowShown, bool webViewUsable, bool expected)
    {
        // From the tray nothing pops up unasked; without WebView2 the browser is not opened unasked either.
        SvoRayCaptchaView.OpensByItself(windowShown, webViewUsable).Should().Be(expected);
    }

    [Test]
    public void Where_ShouldFallBackToTheBrowserWithoutWebView2()
    {
        SvoRayCaptchaView.Where(webViewUsable: true).Should().Be(ESvoRayCaptchaOpen.InSvoRay);
        SvoRayCaptchaView.Where(webViewUsable: false).Should().Be(ESvoRayCaptchaOpen.InBrowser);
    }

    [Test]
    [Arguments("http://localhost:8765/")]
    [Arguments("http://localhost:8765/captcha/chunk.js?x=1")]
    [Arguments("http://127.0.0.1:8765/")]
    [Arguments("https://vk.com/")]
    [Arguments("https://id.vk.com/not_robot_captcha")]
    [Arguments("https://api.vk.ru/method")]
    [Arguments("about:blank")]
    [Arguments("about:srcdoc")]
    public void Check_ShouldAllowTheClientsPageAndVk(string url)
    {
        SvoRayCaptchaView.Check(url).Should().Be(ESvoRayCaptchaNavigation.Allow);
    }

    [Test]
    [Arguments(null)]
    [Arguments("")]
    [Arguments("not a url")]
    [Arguments("http://localhost:8080/")]
    [Arguments("https://localhost:8765/")]
    [Arguments("http://localhost.example.com:8765/")]
    [Arguments("http://192.168.1.1:8765/")]
    [Arguments("http://vk.com/")]
    [Arguments("https://vk.com:8443/")]
    [Arguments("https://evilvk.com/")]
    [Arguments("https://vk.com.example.net/")]
    [Arguments("https://user@vk.com/")]
    [Arguments("https://example.com/")]
    [Arguments("file:///C:/Windows/win.ini")]
    [Arguments("javascript:alert(1)")]
    [Arguments("ms-settings:network")]
    [Arguments("data:text/html,hi")]
    public void Check_ShouldBlockEverythingElse(string? url)
    {
        SvoRayCaptchaView.Check(url).Should().Be(ESvoRayCaptchaNavigation.Block);
    }
}
