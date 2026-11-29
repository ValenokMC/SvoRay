namespace v2rayN.Views.SvoRay;

/// <summary>The QR code and the link of one subscription, in the side panel.</summary>
public partial class SubscriptionSharePanel
{
    public SubscriptionSharePanel(string url, ISvoRayShell? shell)
    {
        InitializeComponent();
        imgQrcode.Source = QRCodeWindowsUtils.GetQRCode(url);
        txtLink.Text = url;
        btnCopy.Click += (_, _) =>
        {
            WindowsUtils.SetClipboardData(url);
            shell?.ShowStatus(ResUI.SvoRaySubsCopied, false);
        };
    }
}
