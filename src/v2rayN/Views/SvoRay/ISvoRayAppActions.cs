using System.Runtime.CompilerServices;
using v2rayN.ViewModels;

namespace v2rayN.Views.SvoRay;

/// <summary>
/// What the App, Log and Support pages ask of the window. Autostart, the language, SvoRay's own
/// update and the support link keep running the code that drove them on the home screen
/// (MainWindow), so they behave as before; only their controls moved to the pages. The window
/// implements it in MainWindow.SvoRayApp.cs; a page reaches it through <see cref="SvoRayPage.Shell"/>.
/// </summary>
public interface ISvoRayAppActions
{
    /// <summary>
    /// The window's view model, for the parts of v2rayN the pages reuse: the log
    /// (MsgViewModel), the sing-box views, the core and geo checker, backup and restore, and the
    /// data commands (open the data folder, clear statistics, restart as administrator).
    /// </summary>
    MainWindowViewModel? MainViewModel { get; }

    /// <summary>The theme, accent and font size, shared with the classic interface's toolbar.</summary>
    ThemeSettingViewModel? ThemeSettings { get; }

    /// <summary>SvoRay's own update, as the App page's update row shows it.</summary>
    SvoRayAppUpdateState AppUpdate { get; }

    /// <summary>The update row's click: checks GitHub when needed and offers the install window.</summary>
    Task RunAppUpdateAsync();

    /// <summary>Registers or removes the logon task; returns whether autostart is on afterwards.</summary>
    Task<bool> SetAutoStartAsync(bool enable);

    /// <summary>Stores the language for the next start; false when it could not be saved.</summary>
    Task<bool> SetLanguageAsync(string language);

    /// <summary>Opens the support bot: the selected subscription's own when it names one, SvoRay's otherwise.</summary>
    Task OpenSupportAsync();

    /// <summary>Binds the global hotkeys again after the App page saved them.</summary>
    void ReloadHotkeys();
}

/// <summary>SvoRay's own update as the App page shows it; MainWindow keeps it current.</summary>
public sealed class SvoRayAppUpdateState : INotifyPropertyChanged
{
    private string _text = ResUI.SvoRayCheckForUpdates;
    private bool _isNewer;
    private bool _isBusy;

    public event PropertyChangedEventHandler? PropertyChanged;

    /// <summary>"Update to X.Y.Z", "Up to date", "Check for updates" or the download progress.</summary>
    public string Text
    {
        get => _text;
        set => Set(ref _text, value);
    }

    /// <summary>A newer release is known.</summary>
    public bool IsNewer
    {
        get => _isNewer;
        set => Set(ref _isNewer, value);
    }

    /// <summary>An installer is downloading; the row does nothing meanwhile.</summary>
    public bool IsBusy
    {
        get => _isBusy;
        set => Set(ref _isBusy, value);
    }

    private void Set<T>(ref T field, T value, [CallerMemberName] string? name = null)
    {
        if (EqualityComparer<T>.Default.Equals(field, value))
        {
            return;
        }
        field = value;
        PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(name));
    }
}
