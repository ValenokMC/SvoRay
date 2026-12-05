using Microsoft.Web.WebView2.Core;
using ServiceLib.Services;
using v2rayN.Manager;

namespace v2rayN.Views;

/// <summary>
/// FreeTurn's captcha in a small window of SvoRay's own: a WebView2 on the FreeTurn client's
/// captcha page (always <see cref="SvoRayFreeTurnClient.CaptchaPageUrl"/>), which the user solves
/// by hand. It closes by itself once the client has the token, or the captcha is gone otherwise
/// (the client restarted). One at a time; when WebView2 is missing or fails, the page opens in the
/// user's browser as before (<see cref="SvoRayFreeTurnCaptcha"/>).
/// </summary>
/// <remarks>
/// The page may show only itself and VK (<see cref="SvoRayCaptchaView.Check"/>); new windows,
/// downloads, other apps' links and permission requests are refused, and in Release there are no
/// developer tools, context menu or browser shortcuts. Its profile lives in
/// %LOCALAPPDATA%\SvoRay\WebView2, never in the program folder. Nothing of the page is logged.
/// </remarks>
public partial class SvoRayCaptchaWindow : Window
{
    private const string _tag = "SvoRay captcha window";

    private static SvoRayCaptchaWindow? _open;

    /// <summary>Set once WebView2 failed to start in this session; the browser is used from then on.</summary>
    private static bool _failed;

    private SvoRayCaptchaWindow()
    {
        InitializeComponent();
        SvoRayService.FollowWindowChrome(this);
        Loaded += async (_, _) => await StartAsync();
        Closed += (_, _) =>
        {
            _closed = true;
            SvoRayFreeTurnManager.Instance.Changed -= OnClientsChanged;
            _open = null;
            webView.Dispose();
        };
        SvoRayFreeTurnManager.Instance.Changed += OnClientsChanged;
    }

    private static readonly Lazy<bool> _runtimeInstalled = new(IsRuntimeInstalled);

    private bool _closed;

    /// <summary>Whether the captcha can be shown here: the WebView2 Runtime is installed and has not failed.</summary>
    public static bool IsUsable => !_failed && _runtimeInstalled.Value;

    public static bool IsOpen => _open is not null;

    /// <summary>Shows the captcha over <paramref name="owner"/>, or brings the open one forward.</summary>
    public static void ShowOver(Window owner)
    {
        if (_open is { } open)
        {
            open.Activate();
            return;
        }
        _open = new SvoRayCaptchaWindow { Owner = owner };
        _open.Show();
        _open.Activate();
    }

    /// <summary>Closes the window, if one is open: the captcha is solved.</summary>
    public static void CloseIfOpen()
    {
        _open?.Close();
    }

    private static bool IsRuntimeInstalled()
    {
        try
        {
            return !string.IsNullOrEmpty(CoreWebView2Environment.GetAvailableBrowserVersionString());
        }
        catch (Exception)
        {
            // WebView2RuntimeNotFoundException, or a loader that cannot be used here.
            return false;
        }
    }

    private static string UserDataFolder()
        => SvoRayCaptchaView.UserDataFolder(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData));

    private async Task StartAsync()
    {
        try
        {
            // WEBVIEW2_* variables would override the profile and the runtime chosen here; they
            // are gone since startup, and this keeps it so whatever ran since.
            SvoRayProcessEnvironment.ScrubCurrentProcess();
            var environment = await CoreWebView2Environment.CreateAsync(null, UserDataFolder());
            await webView.EnsureCoreWebView2Async(environment);
            var core = webView.CoreWebView2;
            var settings = core.Settings;
            settings.IsStatusBarEnabled = false;
            settings.IsPasswordAutosaveEnabled = false;
            settings.IsGeneralAutofillEnabled = false;
            settings.AreHostObjectsAllowed = false;
            settings.IsWebMessageEnabled = false;
#if !DEBUG
            settings.AreDevToolsEnabled = false;
            settings.AreDefaultContextMenusEnabled = false;
            settings.AreBrowserAcceleratorKeysEnabled = false;
#endif
            core.NavigationStarting += (_, e) => e.Cancel = !Allowed(e.Uri);
            core.FrameNavigationStarting += (_, e) => e.Cancel = !Allowed(e.Uri);
            core.NewWindowRequested += (_, e) => e.Handled = true;
            core.DownloadStarting += (_, e) =>
            {
                e.Cancel = true;
                e.Handled = true;
            };
            core.LaunchingExternalUriScheme += (_, e) => e.Cancel = true;
            core.PermissionRequested += (_, e) => e.State = CoreWebView2PermissionState.Deny;
            // A page that closes itself once it is done closes the window.
            core.WindowCloseRequested += (_, _) =>
            {
                if (!_closed)
                {
                    Close();
                }
            };
            core.NavigationCompleted += (_, _) =>
            {
                txtLoading.Visibility = Visibility.Collapsed;
                webView.Visibility = Visibility.Visible;
            };
            core.Navigate(SvoRayFreeTurnClient.CaptchaPageUrl);
        }
        catch (Exception ex)
        {
            // Only the kind: the message could carry a path of this machine.
            Logging.SaveLog($"{_tag}: WebView2 did not start ({ex.GetType().Name}); the browser shows the captcha");
            _failed = true;
            if (!_closed)
            {
                Close();
            }
            SvoRayFreeTurnCaptcha.OpenInBrowser();
        }
    }

    private static bool Allowed(string? url)
    {
        if (SvoRayCaptchaView.Check(url) == ESvoRayCaptchaNavigation.Allow)
        {
            return true;
        }
        // Not the address: nothing of the page goes into the log.
        Logging.SaveLog($"{_tag}: a navigation away from the captcha was blocked");
        return false;
    }

    private void OnClientsChanged()
    {
        // The captcha went away without SvoRay's help (the client restarted, or it was solved):
        // the page left behind would answer nothing.
        Dispatcher.BeginInvoke(() =>
        {
            if (!_closed && !SvoRayFreeTurnCaptcha.IsWaiting())
            {
                Close();
            }
        });
    }
}
