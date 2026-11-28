namespace v2rayN.Views.SvoRay;

/// <summary>The Subscriptions section. A placeholder for now; see the page contract in SvoRayPage.cs.</summary>
public partial class SubscriptionsPage
{
    public SubscriptionsPage()
    {
        InitializeComponent();
        btnOpenClassic.Click += (_, _) => Shell?.Navigate(SvoRayPageKey.Classic);
    }
}
