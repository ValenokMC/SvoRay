namespace v2rayN.Views.SvoRay;

/// <summary>The Network section. A placeholder for now; see the page contract in SvoRayPage.cs.</summary>
public partial class NetworkPage
{
    public NetworkPage()
    {
        InitializeComponent();
        btnOpenClassic.Click += (_, _) => Shell?.Navigate(SvoRayPageKey.Classic);
    }
}
