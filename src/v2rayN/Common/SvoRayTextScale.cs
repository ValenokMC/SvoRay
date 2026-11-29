using System.Windows.Documents;
using System.Windows.Markup;

namespace v2rayN.Common;

/// <summary>
/// The font size setting as SvoRay's window draws it: a factor every SvoRay text size is
/// multiplied by (SvoRayFontScale: 1 for the default). XAML takes a size through
/// <see cref="SvoRayFontSizeExtension"/>, code through <see cref="Bind"/>; both follow a change
/// at once.
/// </summary>
public sealed class SvoRayTextScale : INotifyPropertyChanged
{
    public static SvoRayTextScale Current { get; } = new();

    public event PropertyChangedEventHandler? PropertyChanged;

    private double _scale = 1;

    public double Scale
    {
        get => _scale;
        set
        {
            if (Math.Abs(_scale - value) < 0.001)
            {
                return;
            }
            _scale = value;
            PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(Scale)));
        }
    }

    /// <summary>A binding of a FontSize to <paramref name="size"/> at the current scale.</summary>
    public static Binding Bind(double size) => new(nameof(Scale))
    {
        Source = Current,
        Mode = BindingMode.OneWay,
        Converter = ScaleConverter.Instance,
        ConverterParameter = size,
    };

    /// <summary>Sets <paramref name="element"/>'s font size to <paramref name="size"/> at the current scale.</summary>
    public static void Apply(FrameworkElement element, double size)
        => element.SetBinding(TextElement.FontSizeProperty, Bind(size));

    private sealed class ScaleConverter : IValueConverter
    {
        public static readonly ScaleConverter Instance = new();

        public object Convert(object value, Type targetType, object parameter, CultureInfo culture)
        {
            var size = parameter is double d ? d : System.Convert.ToDouble(parameter, CultureInfo.InvariantCulture);
            if (value is not double scale || Math.Abs(scale - 1) < 0.001)
            {
                return size;
            }
            // Whole and half pixels only: text drawn at 13.37 px blurs at 100 % display scale.
            return Math.Round(size * scale * 2, MidpointRounding.AwayFromZero) / 2;
        }

        public object ConvertBack(object value, Type targetType, object parameter, CultureInfo culture)
            => Binding.DoNothing;
    }
}

/// <summary>
/// A SvoRay text size that follows the font size setting: <c>FontSize="{common:SvoRayFontSize 13}"</c>,
/// in a setter as well (<c>Value="{common:SvoRayFontSize 13}"</c>). 13 is the size as designed,
/// drawn as is at the default setting.
/// </summary>
[MarkupExtensionReturnType(typeof(object))]
public sealed class SvoRayFontSizeExtension : MarkupExtension
{
    public SvoRayFontSizeExtension()
    {
    }

    public SvoRayFontSizeExtension(double size)
    {
        Size = size;
    }

    [ConstructorArgument("size")]
    public double Size { get; set; }

    public override object ProvideValue(IServiceProvider serviceProvider)
        // A binding gives itself to a setter or a template and binds a live element at once.
        => SvoRayTextScale.Bind(Size).ProvideValue(serviceProvider);
}
