using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Media;
using MaterialDesignThemes.Wpf;

namespace v2rayN.Views.SvoRay;

/*
    Small pieces the Network and Bypass pages share: how a value reads in a read-only row or a
    list, a text field with a menu of presets (v2rayN's editable combo boxes), and the anchors
    that scroll a page to one of its groups.
*/

/// <summary>
/// A setting's value as text for a read-only row or a list entry: empty is "not set", a switch
/// reads "on" or "off", a list is joined with commas.
/// </summary>
public sealed class SvoRayValueTextConverter : IValueConverter
{
    public object Convert(object? value, Type targetType, object? parameter, CultureInfo culture) => Format(value);

    public object ConvertBack(object? value, Type targetType, object? parameter, CultureInfo culture)
        => Binding.DoNothing;

    public static string Format(object? value) => value switch
    {
        null => ResUI.SvoRayValueNotSet,
        bool on => on ? ResUI.SvoRayValueOn : ResUI.SvoRayValueOff,
        string { Length: 0 } => ResUI.SvoRayValueNotSet,
        string text => text,
        IEnumerable<string> list when !list.Any() => ResUI.SvoRayValueNotSet,
        IEnumerable<string> list => string.Join(", ", list),
        _ => System.Convert.ToString(value, CultureInfo.InvariantCulture) ?? ResUI.SvoRayValueNotSet,
    };
}

/// <summary>
/// A choice in a list where empty is v2rayN's default (no font of its own, say): it reads
/// "Default" rather than as an empty line that looks broken.
/// </summary>
public sealed class SvoRayDefaultTextConverter : IValueConverter
{
    public static readonly SvoRayDefaultTextConverter Instance = new();

    public object Convert(object? value, Type targetType, object? parameter, CultureInfo culture) => value switch
    {
        null or string { Length: 0 } => ResUI.SvoRayValueDefault,
        _ => System.Convert.ToString(value, culture) ?? string.Empty,
    };

    public object ConvertBack(object? value, Type targetType, object? parameter, CultureInfo culture)
        => Binding.DoNothing;
}

/// <summary>
/// The theme selector: null, "" and FollowSystem all show as the one "As in Windows" choice
/// (SvoRayThemeValue.Shown), and a selector without a selection (null) writes nothing back.
/// </summary>
public sealed class SvoRayThemeChoiceConverter : IValueConverter
{
    public static readonly SvoRayThemeChoiceConverter Instance = new();

    public object Convert(object? value, Type targetType, object? parameter, CultureInfo culture)
        => SvoRayThemeValue.Shown(value as string);

    public object ConvertBack(object? value, Type targetType, object? parameter, CultureInfo culture)
        => value is string text ? text : Binding.DoNothing;
}

/// <summary>
/// A list of strings (fragment lengths, intervals) as one line separated by commas, the way
/// v2rayN's settings window shows and reads it.
/// </summary>
public sealed class SvoRayListTextConverter : IValueConverter
{
    public object Convert(object? value, Type targetType, object? parameter, CultureInfo culture)
        => value is IEnumerable<string> list ? Utils.List2String(list.ToList()) : string.Empty;

    public object? ConvertBack(object? value, Type targetType, object? parameter, CultureInfo culture)
        => Utils.String2List(value as string) ?? [];
}

/// <summary>
/// A number field where empty means 0, as in v2rayN's settings window (Hysteria's bandwidth).
/// Anything else goes on to the setting as typed, which converts it or refuses it.
/// </summary>
public sealed class SvoRayEmptyAsZeroConverter : IValueConverter
{
    public object? Convert(object? value, Type targetType, object? parameter, CultureInfo culture)
        => System.Convert.ToString(value, CultureInfo.InvariantCulture);

    public object? ConvertBack(object? value, Type targetType, object? parameter, CultureInfo culture)
        => value is string text && string.IsNullOrWhiteSpace(text) ? 0 : value;
}

/// <summary>
/// A text field with a button that offers presets, for the values v2rayN offered in an editable
/// combo box (a TLS fingerprint, a FakeIP range): the user picks one or types their own.
/// </summary>
public sealed class SvoRayPresetField : UserControl
{
    public static readonly DependencyProperty TextProperty = DependencyProperty.Register(
        nameof(Text),
        typeof(string),
        typeof(SvoRayPresetField),
        new FrameworkPropertyMetadata(string.Empty, FrameworkPropertyMetadataOptions.BindsTwoWayByDefault)
        {
            DefaultUpdateSourceTrigger = UpdateSourceTrigger.PropertyChanged
        });

    public static readonly DependencyProperty OptionsProperty = DependencyProperty.Register(
        nameof(Options),
        typeof(IEnumerable<string>),
        typeof(SvoRayPresetField),
        new PropertyMetadata(null));

    /// <summary>The hint the empty field shows (SvoRay.TextField's Tag), such as "https://".</summary>
    public static readonly DependencyProperty HintProperty = DependencyProperty.Register(
        nameof(Hint),
        typeof(string),
        typeof(SvoRayPresetField),
        new PropertyMetadata(null, (d, _) => ((SvoRayPresetField)d).ShowHint()));

    /// <summary>
    /// For a field where empty is v2rayN's default (the TLS fingerprint): what empty means, such
    /// as "Default". The empty field shows it as its hint, unless a Hint is set, and the presets
    /// offer it first, as the empty value.
    /// </summary>
    public static readonly DependencyProperty EmptyLabelProperty = DependencyProperty.Register(
        nameof(EmptyLabel),
        typeof(string),
        typeof(SvoRayPresetField),
        new PropertyMetadata(null, (d, _) => ((SvoRayPresetField)d).ShowHint()));

    private readonly TextBox _box;
    private readonly Button _pick;

    public SvoRayPresetField()
    {
        Focusable = false;

        var box = _box = new TextBox();
        box.SetResourceReference(StyleProperty, "SvoRay.SettingTextField");
        box.SetBinding(TextBox.TextProperty, new Binding(nameof(Text))
        {
            Source = this,
            Mode = BindingMode.TwoWay,
            UpdateSourceTrigger = UpdateSourceTrigger.PropertyChanged
        });
        box.SetBinding(AutomationProperties.NameProperty, new Binding
        {
            Path = new PropertyPath(AutomationProperties.NameProperty),
            Source = this
        });

        _pick = new Button
        {
            Margin = new Thickness(4, 0, 0, 0),
            Width = 34,
            Height = 34,
            ToolTip = ResUI.SvoRayPresetPick,
            Content = new PackIcon { Kind = PackIconKind.ChevronDown, Width = 18, Height = 18 }
        };
        _pick.SetResourceReference(StyleProperty, "SvoRay.IconButton");
        AutomationProperties.SetName(_pick, ResUI.SvoRayPresetPick);
        _pick.Click += (_, _) => OpenPresets();
        Grid.SetColumn(_pick, 1);

        var grid = new Grid();
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        grid.Children.Add(box);
        grid.Children.Add(_pick);
        Content = grid;
    }

    public string Text
    {
        get => (string)GetValue(TextProperty);
        set => SetValue(TextProperty, value);
    }

    public IEnumerable<string>? Options
    {
        get => (IEnumerable<string>?)GetValue(OptionsProperty);
        set => SetValue(OptionsProperty, value);
    }

    public string? Hint
    {
        get => (string?)GetValue(HintProperty);
        set => SetValue(HintProperty, value);
    }

    public string? EmptyLabel
    {
        get => (string?)GetValue(EmptyLabelProperty);
        set => SetValue(EmptyLabelProperty, value);
    }

    private void ShowHint() => _box.Tag = Hint ?? EmptyLabel;

    private void OpenPresets()
    {
        var menu = new ContextMenu
        {
            PlacementTarget = _pick,
            Placement = PlacementMode.Bottom
        };
        menu.SetResourceReference(StyleProperty, "SvoRay.ContextMenu");
        var options = (Options ?? []).ToList();
        if (EmptyLabel is not null && options.Remove(string.Empty))
        {
            options.Insert(0, string.Empty);
        }
        foreach (var option in options)
        {
            var header = option.Length == 0 && EmptyLabel is not null ? EmptyLabel : SvoRayValueTextConverter.Format(option);
            var item = new MenuItem { Header = header };
            item.Click += (_, _) => Text = option;
            menu.Items.Add(item);
        }
        if (menu.Items.Count > 0)
        {
            menu.IsOpen = true;
        }
    }
}

/// <summary>The row of anchors at the top of a long page, each scrolling to one group.</summary>
public static class SvoRayPageAnchors
{
    /// <summary>Scrolls the page so the section starts at the top of the view.</summary>
    public static void ScrollTo(ScrollViewer scroll, FrameworkElement section)
    {
        if (scroll.Content is not Visual content || !section.IsVisible)
        {
            return;
        }
        var top = section.TransformToAncestor(content).Transform(new Point(0, 0)).Y;
        scroll.ScrollToVerticalOffset(Math.Max(0, top - 8));
    }

    /// <summary>
    /// Fills the anchor row: one chip per section, in page order. A section hidden at the moment
    /// (an expert one, with the switch off) hides its chip too. The chip of the section the page
    /// is scrolled to is marked current, so the row also says where on the page the user is.
    /// </summary>
    public static void Build(Panel host, ScrollViewer scroll, params (string Title, FrameworkElement Section)[] sections)
    {
        var chips = new List<(Button Chip, FrameworkElement Section)>();
        foreach (var (title, section) in sections)
        {
            var anchor = new Button { Content = title };
            anchor.SetResourceReference(FrameworkElement.StyleProperty, "SvoRay.AnchorChip");
            anchor.SetBinding(UIElement.VisibilityProperty, new Binding(nameof(UIElement.Visibility)) { Source = section });
            anchor.Click += (_, _) => ScrollTo(scroll, section);
            host.Children.Add(anchor);
            chips.Add((anchor, section));
        }

        void MarkCurrent()
        {
            var current = CurrentSection(scroll, chips.Select(chip => chip.Section));
            foreach (var (chip, section) in chips)
            {
                chip.Tag = ReferenceEquals(section, current) ? "current" : null;
            }
        }
        scroll.ScrollChanged += (_, _) => MarkCurrent();
        scroll.Loaded += (_, _) => MarkCurrent();
    }

    /// <summary>
    /// The section the page is scrolled to: the last visible one whose top has reached the upper
    /// part of the view. At the very bottom it is the last visible section, which may be too short
    /// to ever reach the top.
    /// </summary>
    private static FrameworkElement? CurrentSection(ScrollViewer scroll, IEnumerable<FrameworkElement> sections)
    {
        if (scroll.Content is not Visual content)
        {
            return null;
        }
        var visible = sections.Where(section => section.IsVisible).ToList();
        if (visible.Count == 0)
        {
            return null;
        }
        if (scroll.ScrollableHeight > 0 && scroll.VerticalOffset >= scroll.ScrollableHeight - 1)
        {
            return visible[^1];
        }

        var line = scroll.VerticalOffset + Math.Min(120, scroll.ViewportHeight / 3);
        FrameworkElement? current = null;
        foreach (var section in visible)
        {
            var top = section.TransformToAncestor(content).Transform(new Point(0, 0)).Y;
            if (top <= line)
            {
                current = section;
            }
        }
        return current ?? visible[0];
    }
}

/// <summary>Checks a page runs before it saves.</summary>
public static class SvoRayPageChecks
{
    /// <summary>
    /// Whether a field of the page shows a value it refused (a port that is not a number): the
    /// setting still holds the old value then, so saving would quietly drop what the user typed.
    /// Walks the logical tree, which also holds the rows of a closed "for experts" group.
    /// </summary>
    public static bool HasInvalidField(DependencyObject root)
    {
        if (Validation.GetHasError(root))
        {
            return true;
        }
        foreach (var child in LogicalTreeHelper.GetChildren(root))
        {
            if (child is DependencyObject element && HasInvalidField(element))
            {
                return true;
            }
        }
        return false;
    }
}
