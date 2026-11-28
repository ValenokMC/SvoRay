namespace v2rayN.Views.SvoRay;

/// <summary>The Routing section. A placeholder for now; see the page contract in SvoRayPage.cs.</summary>
public partial class RoutingPage
{
    public RoutingPage()
    {
        InitializeComponent();
        btnOpenClassic.Click += (_, _) => Shell?.Navigate(SvoRayPageKey.Classic);
    }
}
