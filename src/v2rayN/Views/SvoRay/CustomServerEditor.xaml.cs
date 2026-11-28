namespace v2rayN.Views.SvoRay;

/// <summary>
/// The editor of a custom config file or a custom outbound, in the window's side panel: what
/// AddServer2Window (v2rayN) shows, on the same AddServer2ViewModel.
/// </summary>
public partial class CustomServerEditor
{
    /// <summary>The server was saved (the view model asked to close).</summary>
    public event EventHandler? Saved;

    /// <summary>"Cancel" was pressed.</summary>
    public event EventHandler? Cancelled;

    /// <summary>The user changed a field since the editor opened (the page asks before closing it).</summary>
    public bool HasEdits { get; private set; }

    public CustomServerEditor(AddServer2ViewModel vm)
    {
        InitializeComponent();

        // As AddServer2Window.InitializeData: the core list differs between the two kinds.
        if (vm.SelectedSource.ConfigType == EConfigType.Outbound)
        {
            cmbCoreType.ItemsSource = Global.CoreTypes;
            pnlOutbound.Visibility = Visibility.Visible;
        }
        else
        {
            cmbCoreType.ItemsSource = Utils.GetEnumNames<ECoreType>().Where(t => t != nameof(ECoreType.v2rayN)).ToList();
            pnlCustom.Visibility = Visibility.Visible;
        }
        cmbCoreType.SetBinding(System.Windows.Controls.ComboBox.TextProperty,
            new Binding(nameof(AddServer2ViewModel.CoreType)) { Mode = BindingMode.TwoWay });
        DataContext = vm;

        vm.BrowseConfigFileInteraction.RegisterHandler(interaction =>
        {
            interaction.SetOutput(UI.OpenFileDialog(out var fileName, "Config|*.json|YAML|*.yaml;*.yml|All|*.*") == true
                ? fileName
                : null);
        });
        vm.RequestClose += (_, _) => Dispatcher.Invoke(() => Saved?.Invoke(this, EventArgs.Empty));
        btnCancel.Click += (_, _) => Cancelled?.Invoke(this, EventArgs.Empty);
        ServerEditor.NameFields(this);
        ServerEditor.TrackEdits(this, () => HasEdits = true);
        Loaded += (_, _) => txtRemarks.Focus();
    }
}
