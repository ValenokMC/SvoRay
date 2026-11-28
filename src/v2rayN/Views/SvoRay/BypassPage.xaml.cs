namespace v2rayN.Views.SvoRay;

/// <summary>The Bypass section. A placeholder for now; see the page contract in SvoRayPage.cs.</summary>
public partial class BypassPage
{
    public BypassPage()
    {
        InitializeComponent();
        btnOpenClassic.Click += (_, _) => Shell?.Navigate(SvoRayPageKey.Classic);
    }
}
