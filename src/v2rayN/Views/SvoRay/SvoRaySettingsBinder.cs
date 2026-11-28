namespace v2rayN.Views.SvoRay;

/// <summary>
/// The config fields one settings page shows, for XAML to bind to. Made by
/// <see cref="SvoRayPage.BindSettings"/>; the page then needs no save or discard code of its own.
/// </summary>
/// <remarks>
/// <para>
/// Why not v2rayN's OptionSettingViewModel or DNSSettingViewModel: they load every field once and
/// save every field, and a page lives for the whole session, so two pages built on them would put
/// back each other's old values. This binder reads the live config each time the page is shown
/// and writes back only the fields the user changed (<see cref="SvoRaySettingsEdit"/>, tested in
/// ServiceLib), never one SvoRay sets on connect.
/// </para>
/// <para>
/// Binding: <c>Text="{Binding Settings[Inbound.LocalPort], ValidatesOnExceptions=True}"</c> with
/// the page as DataContext and a <c>Settings</c> property holding the binder. Text converts to the
/// setting's type; a value that does not convert is refused and shown as a validation error.
/// A setting SvoRay sets on connect is for SvoRay.SettingReadOnly rows only: writing it throws.
/// Visibility of expert fields comes from <see cref="IsVisible"/> or the SvoRay.ExpertGroup style.
/// </para>
/// </remarks>
public sealed class SvoRaySettingsBinder : INotifyPropertyChanged
{
    private readonly SvoRayPage _page;
    private readonly SvoRaySettingsEdit _edit;

    internal SvoRaySettingsBinder(SvoRayPage page, IEnumerable<string> keys)
    {
        _page = page;
        _edit = new SvoRaySettingsEdit(keys);
        _edit.Changed += (_, _) =>
        {
            PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(Binding.IndexerName));
            PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(HasChanges)));
            _page.RefreshHasChanges();
        };
    }

    public event PropertyChangedEventHandler? PropertyChanged;

    /// <summary>The value of a setting, by catalog key ("Inbound.LocalPort").</summary>
    public object? this[string key]
    {
        get => _edit.GetValue(key);
        set => _edit.SetValue(key, value);
    }

    public bool HasChanges => _edit.HasChanges;

    public bool IsReadOnly(string key) => _edit.IsReadOnly(key);

    /// <summary>Whether to show the setting, given the "for experts" switch as it is now.</summary>
    public bool IsVisible(string key) => _edit.IsVisible(key, SvoRayExpertMode.Current.IsOn);

    /// <summary>Takes the live values; the user's unsaved changes stay. The shell calls this on every showing.</summary>
    internal void Load() => _edit.Load(AppManager.Instance.Config);

    internal void Discard() => _edit.Discard();

    /// <summary>
    /// Writes the changed fields into the live config and saves it, as v2rayN's settings windows
    /// do; then the shell refreshes what the status shows and, when a changed field needs it,
    /// reloads a running connection. Throws when the config file could not be written.
    /// </summary>
    internal async Task SaveAsync()
    {
        var config = AppManager.Instance.Config;
        var result = _edit.ApplyTo(config);
        if (result.WrittenKeys.Count == 0)
        {
            return;
        }
        if (await ConfigHandler.SaveConfig(config) != 0)
        {
            throw new IOException("The config file could not be written.");
        }
        if (_page.Shell is { } shell)
        {
            await shell.SettingsSavedAsync(result.ReloadsCore);
        }
    }
}
