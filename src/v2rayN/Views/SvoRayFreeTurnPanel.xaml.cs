using System.Windows.Controls;
using ServiceLib.Services;

namespace v2rayN.Views;

/// <summary>
/// The FreeTurn section of the "Bypassing blocks" page: adds FreeTurn connections, keeps their VK
/// call link and shows what the FreeTurn client is doing. The work is in
/// <see cref="SvoRayFreeTurnSettings"/>; this only shows it.
/// </summary>
public partial class SvoRayFreeTurnPanel : UserControl
{
    /// <summary>A fixed path, like pnputil's in WindowsUtils: nothing an environment can redirect.</summary>
    private const string ExplorerPath = @"C:\Windows\explorer.exe";

    private static string? _requested;
    private static event Action? Requested;

    private List<ProfileItem> _profiles = [];
    private string? _captchaUrl;

    public SvoRayFreeTurnPanel()
    {
        InitializeComponent();

        btnAdd.Click += async (_, _) => await AddAsync();
        btnSave.Click += async (_, _) => await SaveAsync();
        btnCaptcha.Click += (_, _) => OpenCaptcha();
        btnCopyCaptcha.Click += (_, _) => CopyCaptchaAddress();
        cmbProfiles.SelectionChanged += (_, _) => ShowSelected();
        Loaded += async (_, _) =>
        {
            SvoRayFreeTurnManager.Instance.Changed += OnClientsChanged;
            Requested += OnRequested;
            borderMissingClient.Visibility = SvoRayFreeTurnManager.Instance.InstalledClientExe() is null
                ? Visibility.Visible
                : Visibility.Collapsed;
            var requested = Interlocked.Exchange(ref _requested, null);
            await ReloadAsync(requested);
            if (requested is not null)
            {
                BringIntoView();
            }
        };
        Unloaded += (_, _) =>
        {
            SvoRayFreeTurnManager.Instance.Changed -= OnClientsChanged;
            Requested -= OnRequested;
        };
    }

    /// <summary>
    /// Asks the panel to show <paramref name="indexId"/>: at once when it is on screen, else as
    /// soon as the page that holds it opens.
    /// </summary>
    public static void Request(string? indexId)
    {
        _requested = indexId;
        Requested?.Invoke();
    }

    private async void OnRequested()
    {
        await ReloadAsync(Interlocked.Exchange(ref _requested, null));
        BringIntoView();
    }

    private async Task ReloadAsync(string? selectIndexId)
    {
        var keep = selectIndexId ?? (cmbProfiles.SelectedItem as ProfileItem)?.IndexId;
        _profiles = await SvoRayFreeTurnSettings.LoadProfilesAsync();
        cmbProfiles.ItemsSource = _profiles;
        cmbProfiles.SelectedItem = _profiles.FirstOrDefault(p => p.IndexId == keep) ?? _profiles.FirstOrDefault();

        var any = _profiles.Count > 0;
        txtNoProfiles.Visibility = any ? Visibility.Collapsed : Visibility.Visible;
        panelProfile.Visibility = any ? Visibility.Visible : Visibility.Collapsed;
        ShowSelected();
    }

    private async Task AddAsync()
    {
        btnAdd.IsEnabled = false;
        try
        {
            var (profile, message) = await SvoRayFreeTurnSettings.ImportAsync(AppManager.Instance.Config, txtLink.Text, null);
            ShowResult(txtAddResult, message, profile is null);
            if (profile is not null)
            {
                txtLink.Clear();
                await ReloadAsync(profile.IndexId);
                txtCallLink.Focus();
            }
        }
        finally
        {
            btnAdd.IsEnabled = true;
        }
    }

    private async Task SaveAsync()
    {
        if (cmbProfiles.SelectedItem is not ProfileItem profile)
        {
            return;
        }
        btnSave.IsEnabled = false;
        try
        {
            var (saved, reconnect, message) = await SvoRayFreeTurnSettings.SaveCallLinkAsync(
                AppManager.Instance.Config, profile, txtCallLink.Text);
            ShowResult(txtCallResult, message, !saved);
            if (reconnect)
            {
                SvoRayFreeTurnManager.ReloadRequested.Publish();
            }
            ShowStatus();
        }
        finally
        {
            btnSave.IsEnabled = true;
        }
    }

    private void ShowSelected()
    {
        if (cmbProfiles.SelectedItem is not ProfileItem profile)
        {
            return;
        }
        txtCallLink.Text = profile.GetProtocolExtra().FreeTurnCallLink ?? string.Empty;
        txtCallResult.Text = ResUI.SvoRayFreeTurnCallLinkHelp;
        txtCallResult.Foreground = SvoRayPalette.TextSecondary;
        var clientId = SvoRayFreeTurnSettings.DescribeClientId(profile);
        txtClientId.Text = clientId ?? string.Empty;
        txtClientId.Visibility = clientId is null ? Visibility.Collapsed : Visibility.Visible;
        ShowStatus();
    }

    private void ShowStatus()
    {
        if (cmbProfiles.SelectedItem is not ProfileItem profile)
        {
            return;
        }
        var status = SvoRayFreeTurnManager.Instance.GetStatus(profile);
        txtStatus.Text = SvoRayFreeTurnSettings.DescribeState(profile, status);
        txtStatus.Foreground = status?.State == ESvoRayFreeTurnState.Connected ? SvoRayPalette.Accent : SvoRayPalette.Text;
        _captchaUrl = status?.State == ESvoRayFreeTurnState.WaitingForCaptcha ? status.CaptchaUrl : null;
        var showCaptcha = _captchaUrl == SvoRayFreeTurnClient.CaptchaPageUrl;
        panelCaptcha.Visibility = showCaptcha ? Visibility.Visible : Visibility.Collapsed;
        if (!showCaptcha)
        {
            btnCopyCaptcha.Content = ResUI.SvoRayFreeTurnCopy;
        }
        else
        {
            txtCaptchaAddress.Text = SvoRayFreeTurnClient.CaptchaPageUrl;
            // Explorer is started from a fixed path only; without it the button would do nothing.
            btnCaptcha.Visibility = File.Exists(ExplorerPath) ? Visibility.Visible : Visibility.Collapsed;
        }
    }

    private void OnClientsChanged()
    {
        Dispatcher.BeginInvoke(ShowStatus);
    }

    private void OpenCaptcha()
    {
        // Only the client's own page on this computer, and always SvoRay's constant for it: nothing
        // from the log reaches the command line.
        // Windows on another drive: the address below with its copy button is the way then; no
        // other launch is tried.
        if (_captchaUrl != SvoRayFreeTurnClient.CaptchaPageUrl || !File.Exists(ExplorerPath))
        {
            return;
        }
        try
        {
            // Through the running Explorer, so the browser opens with the user's rights, not
            // with SvoRay's administrator rights, and outside SvoRay's job.
            Process.Start(new ProcessStartInfo(ExplorerPath) { UseShellExecute = false, ArgumentList = { SvoRayFreeTurnClient.CaptchaPageUrl } });
        }
        catch (Exception ex) when (ex is Win32Exception or InvalidOperationException)
        {
            // Never with SvoRay's own rights instead.
            Logging.SaveLog("SvoRayFreeTurnPanel", ex);
        }
    }

    private void CopyCaptchaAddress()
    {
        WindowsUtils.SetClipboardData(SvoRayFreeTurnClient.CaptchaPageUrl);
        btnCopyCaptcha.Content = ResUI.SvoRayFreeTurnCopied;
    }

    private static void ShowResult(TextBlock target, string message, bool isError)
    {
        target.Text = message;
        target.Foreground = isError ? SvoRayPalette.Danger : SvoRayPalette.TextSecondary;
        target.Visibility = message.IsNullOrEmpty() ? Visibility.Collapsed : Visibility.Visible;
    }
}
