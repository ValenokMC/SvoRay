using Microsoft.Web.WebView2.Core;
using v2rayN.Manager;

namespace v2rayN.Views;

/// <summary>
/// FreeTurn's VK sign-in in a window of SvoRay's own: a WebView2 on VK's page
/// (<see cref="SvoRayVkLogin.StartUrl"/>), where the user signs in to their account. Once VK's
/// page shows a signed-in account (<see cref="SvoRayVkLogin.IsDone"/>), or the user presses
/// "Done", the cookies WebView2 would send to <see cref="SvoRayVkLogin.CookieUrl"/> go to
/// <see cref="SvoRayVkSession"/> and the window closes; the FreeTurn clients waiting for the
/// sign-in start. One at a time.
/// </summary>
/// <remarks>
/// The session is InPrivate: nothing of the sign-in stays in the WebView2 profile, so the session
/// file is the only copy and signing out in SvoRay really signs out. The profile folder is
/// %LOCALAPPDATA%\SvoRay\WebView2, never the program folder, and no WEBVIEW2_* variable chooses
/// it. The window shows VK's pages only (<see cref="SvoRayVkLogin.Check"/>): a link to another
/// site the user clicks opens in their browser through Explorer, anything else is refused, as
/// are new windows, downloads, other apps' links and permission requests; in Release there are
/// no developer tools, context menu or browser shortcuts. Nothing of the pages or the cookies is
/// logged.
/// </remarks>
public partial class SvoRayVkLoginWindow : Window
{
    private const string _tag = "SvoRay VK sign-in window";

    private static SvoRayVkLoginWindow? _open;

    /// <summary>Set once WebView2 failed to start in this session; the sign-in is not offered from then on.</summary>
    private static bool _failed;

    private static readonly Lazy<bool> _runtimeInstalled = new(IsRuntimeInstalled);

    private bool _closed;
    private bool _saving;

    private SvoRayVkLoginWindow()
    {
        InitializeComponent();
        SvoRayService.FollowWindowChrome(this);
        btnDone.Click += async (_, _) => await FinishAsync(byUser: true);
        Loaded += async (_, _) => await StartAsync();
        Closed += (_, _) =>
        {
            _closed = true;
            _open = null;
            webView.Dispose();
        };
    }

    /// <summary>Whether the sign-in can be shown: the WebView2 Runtime is installed and has not failed.</summary>
    public static bool IsUsable => !_failed && _runtimeInstalled.Value;

    public static bool IsOpen => _open is not null;

    /// <summary>Shows the sign-in over <paramref name="owner"/>, or brings the open one forward.</summary>
    public static void ShowOver(Window owner)
    {
        if (_open is { } open)
        {
            open.Activate();
            return;
        }
        _open = new SvoRayVkLoginWindow { Owner = owner };
        _open.Show();
        _open.Activate();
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
        => SvoRayVkLogin.UserDataFolder(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData));

    private async Task StartAsync()
    {
        try
        {
            // WEBVIEW2_* variables would override the profile and the runtime chosen here; they
            // are gone since startup, and this keeps it so whatever ran since.
            SvoRayProcessEnvironment.ScrubCurrentProcess();
            var environment = await CoreWebView2Environment.CreateAsync(null, UserDataFolder());
            var options = environment.CreateCoreWebView2ControllerOptions();
            options.IsInPrivateModeEnabled = true;
            await webView.EnsureCoreWebView2Async(environment, options);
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
            core.NavigationStarting += (_, e) => e.Cancel = !Allowed(e.Uri, e.IsUserInitiated, isFrame: false);
            core.FrameNavigationStarting += (_, e) => e.Cancel = !Allowed(e.Uri, e.IsUserInitiated, isFrame: true);
            core.NewWindowRequested += (_, e) =>
            {
                // No second window: a VK page opens here, another site in the user's browser.
                e.Handled = true;
                if (SvoRayVkLogin.Check(e.Uri, e.IsUserInitiated) == ESvoRayVkLoginNavigation.Allow)
                {
                    core.Navigate(e.Uri);
                }
                else
                {
                    Allowed(e.Uri, e.IsUserInitiated, isFrame: false);
                }
            };
            core.DownloadStarting += (_, e) =>
            {
                e.Cancel = true;
                e.Handled = true;
            };
            core.LaunchingExternalUriScheme += (_, e) => e.Cancel = true;
            core.PermissionRequested += (_, e) => e.State = CoreWebView2PermissionState.Deny;
            core.WindowCloseRequested += (_, _) =>
            {
                if (!_closed)
                {
                    Close();
                }
            };
            core.NavigationCompleted += async (_, _) =>
            {
                txtLoading.Visibility = Visibility.Collapsed;
                webView.Visibility = Visibility.Visible;
                btnDone.IsEnabled = true;
                await FinishAsync(byUser: false);
            };
            core.Navigate(SvoRayVkLogin.StartUrl);
        }
        catch (Exception ex)
        {
            // Only the kind: the message could carry a path of this machine.
            Logging.SaveLog($"{_tag}: WebView2 did not start ({ex.GetType().Name})");
            _failed = true;
            NoticeManager.Instance.Enqueue(ResUI.SvoRayFreeTurnVkNoWebView);
            if (!_closed)
            {
                Close();
            }
        }
    }

    /// <summary>
    /// Takes the sign-in once it is done: by itself when VK's page shows a signed-in account, or
    /// when the user presses "Done" (then whatever VK set is kept; a session VK does not accept
    /// brings the sign-in back).
    /// </summary>
    private async Task FinishAsync(bool byUser)
    {
        if (_closed || _saving || webView.CoreWebView2 is not { } core)
        {
            return;
        }
        _saving = true;
        try
        {
            var cookies = (await core.CookieManager.GetCookiesAsync(SvoRayVkLogin.CookieUrl))
                .Select(cookie => KeyValuePair.Create(cookie.Name, cookie.Value))
                .ToList();
            if (_closed || (!byUser && !SvoRayVkLogin.IsDone(core.Source, cookies)))
            {
                return;
            }
            if (byUser && cookies.Count == 0)
            {
                txtHint.Text = ResUI.SvoRayFreeTurnVkLoginNothing;
                return;
            }
            if (!SvoRayVkSession.Instance.Save(cookies, core.Settings.UserAgent))
            {
                txtHint.Text = ResUI.SvoRayFreeTurnVkLoginFailed;
                return;
            }
            NoticeManager.Instance.Enqueue(ResUI.SvoRayFreeTurnVkLoginDone);
            Close();
        }
        catch (Exception ex) when (ex is COMException or InvalidOperationException or ObjectDisposedException)
        {
            Logging.SaveLog($"{_tag}: the sign-in could not be read ({ex.GetType().Name})");
        }
        finally
        {
            _saving = false;
        }
    }

    private static bool Allowed(string? url, bool userInitiated, bool isFrame)
    {
        switch (SvoRayVkLogin.Check(url, userInitiated, isFrame))
        {
            case ESvoRayVkLoginNavigation.Allow:
                return true;

            case ESvoRayVkLoginNavigation.OpenInBrowser:
                // A site the user clicked through to: in their own browser, with their rights.
                SvoRayUrlOpener.Open(url);
                return false;

            default:
                // Not the address: nothing of the page goes into the log.
                Logging.SaveLog($"{_tag}: a navigation away from VK was blocked");
                return false;
        }
    }
}
