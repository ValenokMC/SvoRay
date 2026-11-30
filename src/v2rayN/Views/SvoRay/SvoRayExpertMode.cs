namespace v2rayN.Views.SvoRay;

/// <summary>
/// The "Show settings for experts" switch, as something XAML can bind to. The collapsible
/// "for experts" group (SvoRay.ExpertGroup in Resources/SvoRayPages.xaml) is hidden while it is
/// off; a page that hides more than a group binds to <see cref="IsOn"/> the same way. The value
/// lives in the config (SvoRayItem.ShowExpertSettings), off by default.
/// </summary>
public sealed class SvoRayExpertMode : INotifyPropertyChanged
{
    public static SvoRayExpertMode Current { get; } = new();

    private SvoRayExpertMode()
    {
    }

    public event PropertyChangedEventHandler? PropertyChanged;

    public bool IsOn => AppManager.Instance.Config?.SvoRayItem?.ShowExpertSettings == true;

    /// <summary>Turns the switch on or off and saves the config; the pages follow at once.</summary>
    public async Task SetAsync(bool on)
    {
        var item = AppManager.Instance.Config.SvoRayItem;
        if (item.ShowExpertSettings == on)
        {
            return;
        }
        item.ShowExpertSettings = on;
        Refresh();
        await ConfigHandler.SaveConfig(AppManager.Instance.Config);
    }

    /// <summary>
    /// Tells the bindings the config value may have changed; for a page that saved it through
    /// SvoRaySettingsBinder rather than <see cref="SetAsync"/>.
    /// </summary>
    internal void Refresh() => PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(IsOn)));
}
