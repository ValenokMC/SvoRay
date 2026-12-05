using System.Windows.Controls;

namespace v2rayN.Views;

/// <summary>
/// The home screen's notice that FreeTurn waits for the VK sign-in, with a button that opens it.
/// Without WebView2 the notice says what is missing instead.
/// </summary>
public partial class SvoRayFreeTurnLoginBanner : UserControl
{
    public SvoRayFreeTurnLoginBanner()
    {
        InitializeComponent();

        btnOpen.Click += (_, _) => SvoRayFreeTurnLogin.Open();
        Loaded += (_, _) =>
        {
            SvoRayFreeTurnManager.Instance.Changed += OnClientsChanged;
            Refresh();
        };
        Unloaded += (_, _) => SvoRayFreeTurnManager.Instance.Changed -= OnClientsChanged;
    }

    private void OnClientsChanged()
    {
        Dispatcher.BeginInvoke(Refresh);
    }

    private void Refresh()
    {
        Visibility = SvoRayFreeTurnLogin.IsWaiting() ? Visibility.Visible : Visibility.Collapsed;
        var canOpen = SvoRayFreeTurnLogin.CanOpen;
        btnOpen.Visibility = canOpen ? Visibility.Visible : Visibility.Collapsed;
        txtNoWebView.Visibility = canOpen ? Visibility.Collapsed : Visibility.Visible;
    }
}
