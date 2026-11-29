using System.Windows.Automation;
using v2rayN.Manager;
using v2rayN.ViewModels;
using v2rayN.Views.SvoRay;

namespace v2rayN.Views;

/// <summary>
/// The App, Log and Support pages' way into the window (<see cref="ISvoRayAppActions"/>): the
/// home screen's own code for autostart, the language, SvoRay's update and the support link,
/// and the v2rayN view models the window already holds.
/// </summary>
public partial class MainWindow : ISvoRayAppActions
{
    private readonly SvoRayAppUpdateState _appUpdateState = new();

    MainWindowViewModel? ISvoRayAppActions.MainViewModel => ViewModel;

    // The instance of the classic interface's toolbar, so both show the same choice.
    ThemeSettingViewModel? ISvoRayAppActions.ThemeSettings => (pbTheme.Content as ThemeSettingView)?.ViewModel;

    SvoRayAppUpdateState ISvoRayAppActions.AppUpdate => _appUpdateState;

    Task ISvoRayAppActions.RunAppUpdateAsync() => _appUpdateBusy ? Task.CompletedTask : RunAppUpdateAsync();

    Task<bool> ISvoRayAppActions.SetAutoStartAsync(bool enable) => SetAutoStartAsync(enable);

    Task<bool> ISvoRayAppActions.SetLanguageAsync(string language) => ApplyLanguageAsync(language);

    Task ISvoRayAppActions.OpenSupportAsync()
    {
        BtnSupport_Click(this, new RoutedEventArgs());
        return Task.CompletedTask;
    }

    void ISvoRayAppActions.ReloadHotkeys() => HotkeyManager.Instance.ReLoad();

    /// <summary>
    /// The update button at the bottom of the navigation (plan, part 1): an icon with a dot in the
    /// rail, "Update to X.Y.Z" or the download progress in the wide panel. It is there while a
    /// newer release is known or downloading, on every section, so the offer the user put off
    /// with "Later" and an install accepted from the home screen stay in sight; a click does what
    /// the App page's update row does.
    /// </summary>
    private void InitNavUpdate()
    {
        _appUpdateState.PropertyChanged += (_, _) => ShowNavUpdate();
        btnRailUpdate.Click += async (_, _) => await ((ISvoRayAppActions)this).RunAppUpdateAsync();
        btnHomeUpdate.DataContext = _appUpdateState;
        btnHomeUpdate.Click += async (_, _) =>
        {
            if (!_appUpdateBusy)
            {
                await RunAppUpdateAsync(reportUpToDate: true);
            }
        };
        AutomationProperties.SetName(btnHomeUpdate, ResUI.SvoRayCheckForUpdates);
        txtHomeVersion.Text = string.Format(ResUI.SvoRayHomeVersion, CurrentVersion.ToString(3));
        btnDrawerUpdate.Click += async (_, _) => await ((ISvoRayAppActions)this).RunAppUpdateAsync();
        ShowNavUpdate();
    }

    private void ShowNavUpdate()
    {
        var state = _appUpdateState;
        var visible = state.IsNewer || state.IsBusy ? Visibility.Visible : Visibility.Collapsed;
        btnRailUpdate.Visibility = btnDrawerUpdate.Visibility = visible;
        btnRailUpdate.IsEnabled = btnDrawerUpdate.IsEnabled = !state.IsBusy;
        txtDrawerUpdate.Text = state.Text;
        btnRailUpdate.ToolTip = state.Text;
        System.Windows.Automation.AutomationProperties.SetName(btnRailUpdate, state.Text);
        System.Windows.Automation.AutomationProperties.SetName(btnDrawerUpdate, state.Text);
    }

    /// <summary>
    /// The "Proxy/TUN" hotkey: picks the other mode on the home screen's selector, which then
    /// does what a click there does (reconnects a running VPN in the new mode). Nothing happens
    /// while a connection is being made, when the selector is disabled too.
    /// </summary>
    private void SwitchModeByHotkey()
    {
        var target = _config.SvoRayItem.Mode == ESvoRayMode.Tun ? rdoModeProxy : rdoModeTun;
        if (target.IsEnabled)
        {
            target.IsChecked = true;
        }
    }
}
