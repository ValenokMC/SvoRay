namespace v2rayN.Views.SvoRay;

/// <summary>The Servers section. A placeholder for now; see the page contract in SvoRayPage.cs.</summary>
public partial class ServersPage
{
    public ServersPage()
    {
        InitializeComponent();
        btnOpenClassic.Click += (_, _) => Shell?.Navigate(SvoRayPageKey.Classic);
    }
}
