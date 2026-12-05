using System.Windows.Controls;

namespace v2rayN.Views;

/// <summary>
/// A notice on the home screen that stays until it is answered or stops being true: a title, an
/// optional line under it and up to two buttons. Used for "no response from the server" and for
/// the one-time offer of the RU set.
/// </summary>
public partial class SvoRayActionBanner : UserControl
{
    public SvoRayActionBanner()
    {
        InitializeComponent();
        btnPrimary.Click += (_, _) => PrimaryClicked?.Invoke(this, EventArgs.Empty);
        btnSecondary.Click += (_, _) => SecondaryClicked?.Invoke(this, EventArgs.Empty);
    }

    public event EventHandler? PrimaryClicked;

    public event EventHandler? SecondaryClicked;

    /// <summary>Shows the notice; a button without a caption is not shown, and none leaves no row.</summary>
    public void Show(string title, string? text, string? primary, string? secondary)
    {
        txtTitle.Text = title;
        txtText.Text = text ?? string.Empty;
        txtText.Visibility = text.IsNullOrEmpty() ? Visibility.Collapsed : Visibility.Visible;
        btnPrimary.Content = primary;
        btnPrimary.Visibility = primary.IsNullOrEmpty() ? Visibility.Collapsed : Visibility.Visible;
        btnSecondary.Content = secondary;
        btnSecondary.Visibility = secondary.IsNullOrEmpty() ? Visibility.Collapsed : Visibility.Visible;
        Buttons.Visibility = primary.IsNullOrEmpty() && secondary.IsNullOrEmpty() ? Visibility.Collapsed : Visibility.Visible;
        Visibility = Visibility.Visible;
    }

    public void Hide() => Visibility = Visibility.Collapsed;
}
