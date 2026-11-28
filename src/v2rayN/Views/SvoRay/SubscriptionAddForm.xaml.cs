namespace v2rayN.Views.SvoRay;

/// <summary>
/// The form of "Add subscription". It checks the link and raises <see cref="AddRequested"/>;
/// the page runs the import (the home screen's) and reports back with <see cref="ShowError"/>.
/// </summary>
public partial class SubscriptionAddForm
{
    public SubscriptionAddForm()
    {
        InitializeComponent();
        btnAdd.Click += BtnAdd_Click;
        txtUrl.TextChanged += (_, _) => txtError.Visibility = Visibility.Collapsed;
        Loaded += (_, _) => txtUrl.Focus();
    }

    /// <summary>Raised with the checked link.</summary>
    public event EventHandler<string>? AddRequested;

    private void BtnAdd_Click(object sender, RoutedEventArgs e)
    {
        var url = txtUrl.Text.TrimEx();
        var problem = SvoRaySubscriptionLink.Check(url) switch
        {
            ESvoRaySubscriptionLinkCheck.Empty => ResUI.SvoRaySubsPasteLink,
            ESvoRaySubscriptionLinkCheck.NotALink => ResUI.SvoRaySubsNotALink,
            ESvoRaySubscriptionLinkCheck.Insecure => ResUI.SvoRaySubsInsecure,
            _ => null
        };
        if (problem is not null)
        {
            ShowError(problem);
            return;
        }
        AddRequested?.Invoke(this, url);
    }

    public void ShowError(string message)
    {
        txtError.Text = message;
        txtError.Visibility = Visibility.Visible;
    }

    public void SetBusy(bool busy)
    {
        btnAdd.IsEnabled = !busy;
        txtUrl.IsEnabled = !busy;
        txtAddButton.Text = busy ? ResUI.SvoRayImporting : ResUI.SvoRaySubsAddButton;
    }

    /// <summary>
    /// Drops the link from the form as far as WPF allows, undo buffer included, as the home
    /// screen does with its own field: a subscription URL is private.
    /// </summary>
    public void Clear()
    {
        txtUrl.Clear();
        txtUrl.IsUndoEnabled = false;
        txtUrl.IsUndoEnabled = true;
        txtError.Visibility = Visibility.Collapsed;
    }
}
