using v2rayN.Manager;

namespace v2rayN.Views;

/// <summary>
/// Holds the FreeTurn panel for now. It opens by itself when a FreeTurn link is added without a
/// VK call link, or when such a profile is connected; one window serves every request.
/// </summary>
public partial class SvoRayFreeTurnWindow : Window
{
    private static SvoRayFreeTurnWindow? _open;

    public SvoRayFreeTurnWindow(string? indexId)
    {
        InitializeComponent();

        panel.SelectIndexId = indexId;
        btnClose.Click += (_, _) => Close();
        SourceInitialized += (_, _) => SvoRayService.ApplyWindowChrome(this);
        Closed += (_, _) => _open = null;
    }

    /// <summary>Shows the panel for <paramref name="indexId"/>, reusing the window that is already open.</summary>
    public static async Task ShowForAsync(string? indexId)
    {
        if (_open is not null)
        {
            await _open.panel.ShowProfileAsync(indexId);
            _open.Activate();
            return;
        }
        _open = new SvoRayFreeTurnWindow(indexId);
        var owner = Application.Current?.MainWindow;
        if (owner is { IsVisible: true })
        {
            _open.Owner = owner;
            _open.WindowStartupLocation = WindowStartupLocation.CenterOwner;
        }
        _open.Show();
        _open.Activate();
    }
}
