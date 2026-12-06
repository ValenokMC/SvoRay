using System.Windows.Controls;
using ServiceLib.Services;

namespace v2rayN.Views;

/// <summary>
/// The FreeTurn section of the "Bypassing blocks" page: adds FreeTurn connections, keeps their VK
/// call link, signs in to VK and shows what the FreeTurn client is doing. The work is in
/// <see cref="SvoRayFreeTurnSettings"/> and <see cref="SvoRayFreeTurnLogin"/>; this only shows it.
/// </summary>
public partial class SvoRayFreeTurnPanel : UserControl
{
    private static string? _requested;
    private static event Action? Requested;

    private List<ProfileItem> _profiles = [];

    public SvoRayFreeTurnPanel()
    {
        InitializeComponent();

        btnAdd.Click += async (_, _) => await AddAsync();
        btnSave.Click += async (_, _) => await SaveAsync();
        btnVkLogin.Click += (_, _) => SvoRayFreeTurnLogin.Open();
        btnVkLogout.Click += (_, _) => SvoRayFreeTurnLogin.SignOut();
        cmbProfiles.SelectionChanged += (_, _) => ShowSelected();
        txtCallLink.TextChanged += (_, _) =>
        {
            if (cmbProfiles.SelectedItem is ProfileItem selected)
            {
                ShowVkAccount(selected);
            }
        };
        // Fixed addresses only, as on the Support page; the guide in the language of the UI.
        btnGuideDocs.Click += (_, _) =>
            SvoRayUrlOpener.Open(SvoRaySupportLinks.FreeTurnGuide(CultureInfo.CurrentUICulture.TwoLetterISOLanguageName));
        btnGuideOwnServer.Tag = SvoRaySupportLinks.FreeTurnProject.Replace("https://", string.Empty);
        btnGuideOwnServer.Click += (_, _) => SvoRayUrlOpener.Open(SvoRaySupportLinks.FreeTurnProject);
        Loaded += async (_, _) =>
        {
            SvoRayFreeTurnManager.Instance.Changed += OnClientsChanged;
            SvoRayVkSession.Instance.Changed += OnClientsChanged;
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
            SvoRayVkSession.Instance.Changed -= OnClientsChanged;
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
        txtStatus.Foreground = status?.State switch
        {
            ESvoRayFreeTurnState.Connected => SvoRayPalette.Accent,
            ESvoRayFreeTurnState.Failed => SvoRayPalette.Danger,
            _ => SvoRayPalette.Text,
        };
        ShowVkAccount(profile);
    }

    /// <summary>The VK account part: only for a VK call, which is joined from the user's account.</summary>
    private void ShowVkAccount(ProfileItem profile)
    {
        // The call link as typed counts too: a WorkSpace guest link needs no account.
        var needed = SvoRayFreeTurnSettings.NeedsVkSession(profile, txtCallLink.Text);
        panelVk.Visibility = needed ? Visibility.Visible : Visibility.Collapsed;
        if (!needed)
        {
            return;
        }
        var signedIn = SvoRayVkSession.Instance.Exists();
        var canOpen = SvoRayFreeTurnLogin.CanOpen;
        txtVkAccount.Text = signedIn ? ResUI.SvoRayFreeTurnVkSignedIn
            : canOpen ? ResUI.SvoRayFreeTurnVkSignedOut
            : ResUI.SvoRayFreeTurnVkSignedOut + Environment.NewLine + ResUI.SvoRayFreeTurnVkNoWebView;
        txtVkAccount.Foreground = signedIn ? SvoRayPalette.TextSecondary : SvoRayPalette.Warning;
        btnVkLogin.Visibility = canOpen ? Visibility.Visible : Visibility.Collapsed;
        btnVkLogout.Visibility = signedIn ? Visibility.Visible : Visibility.Collapsed;
    }

    private void OnClientsChanged()
    {
        Dispatcher.BeginInvoke(ShowStatus);
    }

    private static void ShowResult(TextBlock target, string message, bool isError)
    {
        target.Text = message;
        target.Foreground = isError ? SvoRayPalette.Danger : SvoRayPalette.TextSecondary;
        target.Visibility = message.IsNullOrEmpty() ? Visibility.Collapsed : Visibility.Visible;
    }
}
