using System.Windows.Automation.Peers;
using System.Windows.Documents;
using System.Windows.Media;

namespace v2rayN.Common;

/// <summary>
/// A path on one line that, when it does not fit, is cut in the middle (SvoRayTextTrim.Middle),
/// so the drive and the folder it leads to both stay in sight. WPF's own trimming only cuts the
/// end, which hides exactly the part that tells two paths apart. Takes the font and colour of
/// its parent like a TextBlock; the full path belongs in a tooltip next to it.
/// </summary>
public sealed class SvoRayPathText : FrameworkElement
{
    public static readonly DependencyProperty TextProperty = DependencyProperty.Register(
        nameof(Text), typeof(string), typeof(SvoRayPathText),
        new FrameworkPropertyMetadata("", FrameworkPropertyMetadataOptions.AffectsMeasure | FrameworkPropertyMetadataOptions.AffectsRender));

    public static readonly DependencyProperty ForegroundProperty = TextElement.ForegroundProperty.AddOwner(
        typeof(SvoRayPathText),
        new FrameworkPropertyMetadata(SystemColors.ControlTextBrush, FrameworkPropertyMetadataOptions.Inherits | FrameworkPropertyMetadataOptions.AffectsRender));

    public static readonly DependencyProperty FontSizeProperty = TextElement.FontSizeProperty.AddOwner(
        typeof(SvoRayPathText),
        new FrameworkPropertyMetadata(SystemFonts.MessageFontSize, FrameworkPropertyMetadataOptions.Inherits | FrameworkPropertyMetadataOptions.AffectsMeasure | FrameworkPropertyMetadataOptions.AffectsRender));

    public static readonly DependencyProperty FontFamilyProperty = TextElement.FontFamilyProperty.AddOwner(
        typeof(SvoRayPathText),
        new FrameworkPropertyMetadata(SystemFonts.MessageFontFamily, FrameworkPropertyMetadataOptions.Inherits | FrameworkPropertyMetadataOptions.AffectsMeasure | FrameworkPropertyMetadataOptions.AffectsRender));

    public string Text
    {
        get => (string)GetValue(TextProperty);
        set => SetValue(TextProperty, value);
    }

    public Brush Foreground
    {
        get => (Brush)GetValue(ForegroundProperty);
        set => SetValue(ForegroundProperty, value);
    }

    public double FontSize
    {
        get => (double)GetValue(FontSizeProperty);
        set => SetValue(FontSizeProperty, value);
    }

    public FontFamily FontFamily
    {
        get => (FontFamily)GetValue(FontFamilyProperty);
        set => SetValue(FontFamilyProperty, value);
    }

    protected override Size MeasureOverride(Size availableSize)
    {
        var full = Format(Text ?? "");
        return new Size(Math.Min(full.WidthIncludingTrailingWhitespace, availableSize.Width), full.Height);
    }

    protected override void OnRender(DrawingContext drawingContext)
    {
        // A transparent background, so the tooltip and the menu answer over the whole line.
        drawingContext.DrawRectangle(Brushes.Transparent, null, new Rect(RenderSize));
        var shown = SvoRayTextTrim.Middle(Text, RenderSize.Width, text => Format(text).WidthIncludingTrailingWhitespace);
        drawingContext.DrawText(Format(shown), new Point(0, 0));
    }

    /// <summary>Screen readers get the whole path, not the shortened one.</summary>
    protected override AutomationPeer OnCreateAutomationPeer() => new PathTextPeer(this);

    private FormattedText Format(string text)
    {
        return new FormattedText(text, CultureInfo.CurrentUICulture, FlowDirection.LeftToRight,
            new Typeface(FontFamily, FontStyles.Normal, FontWeights.Normal, FontStretches.Normal),
            FontSize, Foreground, VisualTreeHelper.GetDpi(this).PixelsPerDip);
    }

    private sealed class PathTextPeer(SvoRayPathText owner) : FrameworkElementAutomationPeer(owner)
    {
        protected override AutomationControlType GetAutomationControlTypeCore() => AutomationControlType.Text;

        protected override string GetClassNameCore() => nameof(SvoRayPathText);

        protected override string GetNameCore() => ((SvoRayPathText)Owner).Text ?? "";
    }
}
