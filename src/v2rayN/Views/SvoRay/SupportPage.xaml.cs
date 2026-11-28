namespace v2rayN.Views.SvoRay;

/// <summary>The Support section. A placeholder for now; see the page contract in SvoRayPage.cs.</summary>
public partial class SupportPage
{
    public SupportPage()
    {
        InitializeComponent();
        btnOpenClassic.Click += (_, _) => Shell?.Navigate(SvoRayPageKey.Classic);
    }
}
