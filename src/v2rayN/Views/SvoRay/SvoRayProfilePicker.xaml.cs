using System.Windows.Automation;

namespace v2rayN.Views.SvoRay;

/// <summary>
/// A text field for a server's name with a list of matching servers under it. Typing filters the
/// list, Down moves into it, Enter or a click takes a name, Esc closes the list (and only the
/// list: the side panel stays open).
/// </summary>
public partial class SvoRayProfilePicker
{
    private IReadOnlyList<ProfileItem> _profiles = [];
    private bool _settingText;

    /// <summary>Set while focus is handed back to the field after a pick, so the list does not open again.</summary>
    private bool _returningFocus;

    public SvoRayProfilePicker()
    {
        InitializeComponent();
        txtName.TextChanged += (_, _) =>
        {
            if (!_settingText && txtName.IsKeyboardFocused)
            {
                ShowSuggestions();
            }
        };
        txtName.GotKeyboardFocus += (_, _) =>
        {
            if (!_returningFocus)
            {
                ShowSuggestions();
            }
        };
        txtName.PreviewKeyDown += TxtName_PreviewKeyDown;
        lstSuggestions.PreviewKeyDown += LstSuggestions_PreviewKeyDown;
        // A click on a name, not on the list's scroll bar.
        lstSuggestions.PreviewMouseLeftButtonUp += (_, e) =>
        {
            if (e.OriginalSource is DependencyObject source
                && System.Windows.Controls.ItemsControl.ContainerFromElement(lstSuggestions, source) is System.Windows.Controls.ListBoxItem item)
            {
                lstSuggestions.SelectedItem = item.DataContext;
                Pick();
            }
        };
    }

    /// <summary>The servers to suggest from.</summary>
    public IReadOnlyList<ProfileItem> Profiles
    {
        get => _profiles;
        set => _profiles = value ?? [];
    }

    /// <summary>The name in the field as typed; empty for none.</summary>
    public string Text
    {
        get => txtName.Text;
        set
        {
            _settingText = true;
            txtName.Text = value ?? string.Empty;
            _settingText = false;
        }
    }

    /// <summary>The field's name for screen readers.</summary>
    public string AccessibleName
    {
        set => AutomationProperties.SetName(txtName, value);
    }

    private void ShowSuggestions()
    {
        var names = SvoRayProfileSearch.Remarks(_profiles, txtName.Text);
        lstSuggestions.ItemsSource = names;
        popSuggestions.IsOpen = names.Count > 0;
    }

    private void Pick()
    {
        if (lstSuggestions.SelectedItem is string name)
        {
            Text = name;
            txtName.CaretIndex = name.Length;
        }
        popSuggestions.IsOpen = false;
        ReturnFocus();
    }

    private void ReturnFocus()
    {
        _returningFocus = true;
        txtName.Focus();
        _returningFocus = false;
    }

    private void TxtName_PreviewKeyDown(object sender, KeyEventArgs e)
    {
        if (!popSuggestions.IsOpen)
        {
            return;
        }
        if (e.Key == Key.Down && lstSuggestions.Items.Count > 0)
        {
            lstSuggestions.SelectedIndex = 0;
            (lstSuggestions.ItemContainerGenerator.ContainerFromIndex(0) as UIElement)?.Focus();
            e.Handled = true;
        }
        else if (e.Key == Key.Escape)
        {
            popSuggestions.IsOpen = false;
            e.Handled = true;
        }
    }

    private void LstSuggestions_PreviewKeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key == Key.Enter)
        {
            Pick();
            e.Handled = true;
        }
        else if (e.Key == Key.Escape)
        {
            popSuggestions.IsOpen = false;
            ReturnFocus();
            e.Handled = true;
        }
    }
}
