using ServiceLib.Helper;

namespace v2rayN.Views.SvoRay;

/// <summary>
/// The form of "Add subscription": a link with its options, or a group without a link. It checks
/// what was typed and raises <see cref="AddRequested"/> or <see cref="GroupRequested"/>; the page
/// runs the action and reports back with <see cref="ShowError"/>.
/// </summary>
public partial class SubscriptionAddForm
{
    public SubscriptionAddForm()
    {
        InitializeComponent();
        SubscriptionChoices.FillConvertTargets(cmbConvertTarget, null);
        btnAdd.Click += BtnAdd_Click;
        btnCreateGroup.Click += BtnCreateGroup_Click;
        btnShowGroup.Click += (_, _) => ShowGroupForm(true);
        btnShowLink.Click += (_, _) => ShowGroupForm(false);
        txtUrl.TextChanged += (_, _) => txtLinkError.Visibility = Visibility.Collapsed;
        txtGroupName.TextChanged += (_, _) => txtGroupError.Visibility = Visibility.Collapsed;
        Loaded += (_, _) => txtUrl.Focus();
    }

    /// <summary>Raised with the checked link and its options.</summary>
    public event EventHandler<(string Url, SvoRaySubscriptionOptions Options)>? AddRequested;

    /// <summary>Raised with the name of a group to create.</summary>
    public event EventHandler<string>? GroupRequested;

    private bool IsGroupForm => pnlGroup.Visibility == Visibility.Visible;

    private void ShowGroupForm(bool group)
    {
        pnlLink.Visibility = group ? Visibility.Collapsed : Visibility.Visible;
        pnlGroup.Visibility = group ? Visibility.Visible : Visibility.Collapsed;
        btnAdd.IsDefault = !group;
        btnCreateGroup.IsDefault = group;
        (group ? txtGroupName : txtUrl).Focus();
    }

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
        if (problem is null && !HttpRequestHeadersHelper.TryParse(txtRequestHeaders.Text, out _))
        {
            expOptions.IsExpanded = true;
            problem = ResUI.SubRequestHeadersInvalid;
        }
        if (problem is not null)
        {
            ShowError(problem);
            return;
        }
        var options = new SvoRaySubscriptionOptions(
            txtUserAgent.Text,
            txtRequestHeaders.Text,
            SubscriptionChoices.ValueOf(cmbConvertTarget),
            txtFilter.Text);
        AddRequested?.Invoke(this, (url, options));
    }

    private void BtnCreateGroup_Click(object sender, RoutedEventArgs e)
    {
        var name = txtGroupName.Text.TrimEx();
        if (name.IsNullOrEmpty())
        {
            ShowError(ResUI.SvoRaySubsNameRequired);
            return;
        }
        GroupRequested?.Invoke(this, name);
    }

    /// <summary>Shows a message under the form that is open.</summary>
    public void ShowError(string message)
    {
        var target = IsGroupForm ? txtGroupError : txtLinkError;
        target.Text = message;
        target.Visibility = Visibility.Visible;
    }

    public void SetBusy(bool busy)
    {
        IsEnabled = !busy;
        txtAddButton.Text = busy ? ResUI.SvoRayImporting : ResUI.SvoRaySubsAddButton;
    }

    /// <summary>
    /// Drops what was typed as far as WPF allows, undo buffers included, as the home screen does
    /// with its own field: a subscription link and its headers are private.
    /// </summary>
    public void Clear()
    {
        foreach (var box in new[] { txtUrl, txtUserAgent, txtRequestHeaders, txtFilter, txtGroupName })
        {
            box.Clear();
            box.IsUndoEnabled = false;
            box.IsUndoEnabled = true;
        }
        SubscriptionChoices.FillConvertTargets(cmbConvertTarget, null);
        txtLinkError.Visibility = Visibility.Collapsed;
        txtGroupError.Visibility = Visibility.Collapsed;
    }
}
