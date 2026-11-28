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
