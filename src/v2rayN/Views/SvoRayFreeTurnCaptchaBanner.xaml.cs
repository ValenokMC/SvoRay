using System.Windows.Controls;
using ServiceLib.Services;

namespace v2rayN.Views;

/// <summary>
/// The home screen's notice that VK asks for a captcha, with a button that opens the page.
/// Without Explorer at its usual place the button copies the address and shows it instead.
/// </summary>
public partial class SvoRayFreeTurnCaptchaBanner : UserControl
{
    public SvoRayFreeTurnCaptchaBanner()
    {
        InitializeComponent();

        btnOpen.Click += (_, _) => OnOpen();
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
        Visibility = SvoRayFreeTurnCaptcha.IsWaiting() ? Visibility.Visible : Visibility.Collapsed;
        if (Visibility != Visibility.Visible)
        {
            txtAddress.Visibility = Visibility.Collapsed;
        }
    }

    private void OnOpen()
    {
        if (SvoRayFreeTurnCaptcha.Open())
        {
            return;
        }
        // No Explorer at its fixed path: the address goes to the clipboard and stays in view.
        WindowsUtils.SetClipboardData(SvoRayFreeTurnClient.CaptchaPageUrl);
        txtAddress.Text = string.Format(ResUI.SvoRayFreeTurnCaptchaCopied, SvoRayFreeTurnClient.CaptchaPageUrl);
        txtAddress.Visibility = Visibility.Visible;
    }
}
