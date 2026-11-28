using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Data;
using MaterialDesignThemes.Wpf;

namespace v2rayN.Views.SvoRay;

/// <summary>
/// A text field with a list of suggestions beside it: what v2rayN's editable selectors did (a
/// test address, a rule source, a log filter) in SvoRay's look, whose selector is not editable.
/// The user types anything or picks a suggestion; <see cref="Text"/> is the value either way.
/// </summary>
public sealed class SvoRayPresetField : Grid
{
    public static readonly DependencyProperty TextProperty = DependencyProperty.Register(
        nameof(Text), typeof(string), typeof(SvoRayPresetField),
        new FrameworkPropertyMetadata(string.Empty, FrameworkPropertyMetadataOptions.BindsTwoWayByDefault));

    private readonly TextBox _field;
    private readonly Button _presets;

    public SvoRayPresetField()
    {
        ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

        _field = new TextBox();
        _field.SetResourceReference(StyleProperty, "SvoRay.SettingTextField");
        _field.SetBinding(TextBox.TextProperty, new Binding(nameof(Text))
        {
            Source = this,
            Mode = BindingMode.TwoWay,
            UpdateSourceTrigger = UpdateSourceTrigger.PropertyChanged
        });
        Children.Add(_field);

        _presets = new Button
        {
            Margin = new Thickness(4, 0, -6, 0),
            Content = new PackIcon { Kind = PackIconKind.ChevronDown, Width = 18, Height = 18 },
            ToolTip = ResUI.SvoRayAppPresets
        };
        _presets.SetResourceReference(StyleProperty, "SvoRay.IconButton");
        AutomationProperties.SetName(_presets, ResUI.SvoRayAppPresets);
        _presets.Click += (_, _) => OpenPresets();
        SetColumn(_presets, 1);
        Children.Add(_presets);
    }

    /// <summary>The value; two-way by default.</summary>
    public string? Text
    {
        get => (string?)GetValue(TextProperty);
        set => SetValue(TextProperty, value);
    }

    /// <summary>The suggestions; an empty string reads as "default".</summary>
    public IEnumerable<string>? Presets { get; set; }

    /// <summary>The hint shown while the field is empty.</summary>
    public string? Hint
    {
        get => _field.Tag as string;
        set
        {
            _field.Tag = value;
            AutomationProperties.SetName(_field, value);
        }
    }

    /// <summary>The text field itself, for a page that sets its name or validation.</summary>
    public TextBox Field => _field;

    private void OpenPresets()
    {
        var menu = new ContextMenu
        {
            PlacementTarget = _presets,
            Placement = PlacementMode.Bottom
        };
        if (TryFindResource("SvoRay.ContextMenu") is Style menuStyle)
        {
            menu.Style = menuStyle;
        }
        var itemStyle = TryFindResource("SvoRay.MenuItem") as Style;
        foreach (var preset in (Presets ?? []).Where(p => !string.IsNullOrEmpty(p)).Distinct())
        {
            // A TextBlock, not the string: an underscore in an address is not an access key.
            var item = new MenuItem { Header = new TextBlock { Text = preset }, Style = itemStyle, IsChecked = preset == Text };
            item.Click += (_, _) =>
            {
                Text = preset;
                _field.Focus();
                _field.CaretIndex = _field.Text.Length;
            };
            menu.Items.Add(item);
        }
        if (menu.Items.Count > 0)
        {
            menu.IsOpen = true;
        }
    }
}
