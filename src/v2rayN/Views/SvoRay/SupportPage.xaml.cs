using System.Windows.Controls;

namespace v2rayN.Views.SvoRay;

/// <summary>
/// The Support section (plan 2.9): the home screen's support action, the version, "powered by
/// v2rayN" and the websites of the cores SvoRay ships, as v2rayN's Help menu listed them.
/// v2rayN's "Promotion" link is not carried over.
/// </summary>
public partial class SupportPage
{
    public SupportPage()
    {
        InitializeComponent();

        var version = typeof(SupportPage).Assembly.GetName().Version;
        txtVersion.Text = $"{(version is null ? "dev" : version.ToString(3))} · "
            + (Utils.IsAdministrator() ? ResUI.SvoRayAdministrator : ResUI.SvoRayStandardMode);

        btnSupport.Click += async (_, _) =>
        {
            if (Shell is ISvoRayAppActions actions)
            {
                await actions.OpenSupportAsync();
            }
        };
        AddLink(btnProject, SvoRaySupportLinks.SvoRay);
        AddLink(btnPoweredBy, SvoRaySupportLinks.V2rayN);

        foreach (var (name, url) in SvoRaySupportLinks.Cores())
        {
            var link = new Button
            {
                Content = string.Format(ResUI.menuWebsiteItem, name),
                Style = (Style)FindResource("SvoRay.SettingLink")
            };
            AddLink(link, url);
            pnlCores.Children.Add(link);
        }
    }

    /// <summary>A row that opens a fixed address, which it shows (without the scheme) beside its name.</summary>
    private static void AddLink(Button button, string url)
    {
        button.Tag = url.Replace("https://", string.Empty);
        button.Click += (_, _) => ProcUtils.ProcessStart(url);
    }
}
