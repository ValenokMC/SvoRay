namespace v2rayN.Views.SvoRay;

/// <summary>The AppSettings section. A placeholder for now; see the page contract in SvoRayPage.cs.</summary>
public partial class AppSettingsPage
{
    public AppSettingsPage()
    {
        InitializeComponent();
        btnOpenClassic.Click += (_, _) => Shell?.Navigate(SvoRayPageKey.Classic);
    }
}
