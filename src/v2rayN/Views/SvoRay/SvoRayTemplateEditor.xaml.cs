using System.Windows.Controls;
using System.Windows.Controls.Primitives;

namespace v2rayN.Views.SvoRay;

/// <summary>
/// One core's full config template, for the App page's editor panel. v2rayN's
/// FullConfigTemplateViewModel loads and saves it, as its window did; the templates are rows of
/// the database, not config fields, so no other page holds them.
/// </summary>
public partial class SvoRayTemplateEditor
{
    private const string DocsUrl = "https://github.com/2dust/v2rayN/wiki/Description-of-some-ui#%E5%AE%8C%E6%95%B4%E9%85%8D%E7%BD%AE%E6%A8%A1%E6%9D%BF%E8%AE%BE%E7%BD%AE";

    private readonly FullConfigTemplateViewModel _viewModel = new();

    public SvoRayTemplateEditor(ECoreType core)
    {
        InitializeComponent();
        var xray = core == ECoreType.Xray;
        Bind(togEnabled, ToggleButton.IsCheckedProperty, xray ? nameof(_viewModel.EnableFullConfigTemplate4Ray) : nameof(_viewModel.EnableFullConfigTemplate4Singbox));
        Bind(togProxyOnly, ToggleButton.IsCheckedProperty, xray ? nameof(_viewModel.AddProxyOnly4Ray) : nameof(_viewModel.AddProxyOnly4Singbox));
        Bind(txtDetour, TextBox.TextProperty, xray ? nameof(_viewModel.ProxyDetour4Ray) : nameof(_viewModel.ProxyDetour4Singbox));
        Bind(txtConfig, TextBox.TextProperty, xray ? nameof(_viewModel.FullConfigTemplate4Ray) : nameof(_viewModel.FullConfigTemplate4Singbox));
        Bind(txtTunConfig, TextBox.TextProperty, xray ? nameof(_viewModel.FullTunConfigTemplate4Ray) : nameof(_viewModel.FullTunConfigTemplate4Singbox));
        txtDescription.Text = xray ? ResUI.TbRayFullConfigTemplateDesc : ResUI.TbSBFullConfigTemplateDesc;

        btnDocs.Click += (_, _) => ProcUtils.ProcessStart(DocsUrl);
        btnSave.Command = _viewModel.SaveCmd;
        _viewModel.RequestClose += (_, _) => Saved?.Invoke(this, EventArgs.Empty);
    }

    /// <summary>Both templates were written (the view model saves the two together, as its window did).</summary>
    public event EventHandler? Saved;

    private void Bind(FrameworkElement target, DependencyProperty property, string path)
    {
        target.SetBinding(property, new Binding(path)
        {
            Source = _viewModel,
            Mode = BindingMode.TwoWay,
            UpdateSourceTrigger = UpdateSourceTrigger.PropertyChanged
        });
    }
}
