namespace v2rayN.Views.SvoRay;

/// <summary>The Log section. A placeholder for now; see the page contract in SvoRayPage.cs.</summary>
public partial class LogPage
{
    public LogPage()
    {
        InitializeComponent();
        btnOpenClassic.Click += (_, _) => Shell?.Navigate(SvoRayPageKey.Classic);
    }
}
