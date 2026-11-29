namespace v2rayN.Views.SvoRay;

/// <summary>
/// What a row of the Servers page shows of a <see cref="ProfileItemModel"/>; the wording is
/// SvoRayServerRows' (ServiceLib, tested). Parameter "flag" is the flag picture, "icon" the
/// icon shown when there is no flag, "name" the name without it, "subtitle" the line under it.
/// </summary>
public sealed class ServerRowTextConverter : IValueConverter
{
    private readonly SvoRayFlagConverter _flags = new();

    /// <summary>Adds the subscription to the line under the name, for the «All» chip.</summary>
    public bool ShowSource { get; set; }

    /// <summary>Subscription id to its name as the chips show it.</summary>
    public IReadOnlyDictionary<string, string> SourceLabels { get; set; } = new Dictionary<string, string>();

    public object? Convert(object? value, Type targetType, object? parameter, CultureInfo culture)
    {
        if (value is not ProfileItemModel profile)
        {
            return null;
        }
        switch (parameter as string)
        {
            case "flag":
                return _flags.Convert(SvoRayServerRows.NameOf(profile).FlagCode, targetType, null, culture);

            case "icon":
                return SvoRayServerIconConverter.KindOf(SvoRayServerIcon.For(profile));

            case "subtitle":
                var source = ShowSource ? SourceLabelOf(profile) : null;
                return SvoRayServerRows.Subtitle(profile, source);

            default:
                return SvoRayServerRows.NameOf(profile).Name;
        }
    }

    public string? SourceLabelOf(ProfileItemModel profile) =>
        profile.Subid.IsNotEmpty() && SourceLabels.TryGetValue(profile.Subid, out var label) ? label : null;

    public object ConvertBack(object? value, Type targetType, object? parameter, CultureInfo culture)
        => throw new NotSupportedException();
}

/// <summary>Delay and DelayVal of a row to its text (parameter "text") or its colour (anything else).</summary>
public sealed class ServerDelayConverter : IMultiValueConverter
{
    public object Convert(object[] values, Type targetType, object? parameter, CultureInfo culture)
    {
        var delay = values.Length > 0 && values[0] is int d ? d : 0;
        var delayVal = values.Length > 1 ? values[1] as string : null;
        var (level, text) = SvoRayServerRows.Delay(delay, delayVal, ResUI.SvoRayMilliseconds, ResUI.SvoRayDelayFailed);
        if (parameter as string == "text")
        {
            return text;
        }
        return level switch
        {
            ESvoRayDelayLevel.Fast => SvoRayPalette.Accent,
            ESvoRayDelayLevel.Usable => SvoRayPalette.Warning,
            ESvoRayDelayLevel.Slow or ESvoRayDelayLevel.Failed => SvoRayPalette.Danger,
            _ => SvoRayPalette.TextMuted,
        };
    }

    public object[] ConvertBack(object value, Type[] targetTypes, object? parameter, CultureInfo culture)
        => throw new NotSupportedException();
}

/// <summary>A row's SpeedVal with its unit.</summary>
public sealed class ServerSpeedConverter : IValueConverter
{
    public object Convert(object? value, Type targetType, object? parameter, CultureInfo culture)
        => SvoRayServerRows.Speed(value as string, ResUI.SvoRaySpeedMegabytes);

    public object ConvertBack(object? value, Type targetType, object? parameter, CultureInfo culture)
        => throw new NotSupportedException();
}

/// <summary>An empty choice of a selector (no TLS, no flow) reads "None" instead of a blank line.</summary>
public sealed class EmptyChoiceConverter : IValueConverter
{
    public object Convert(object? value, Type targetType, object? parameter, CultureInfo culture)
        => value is string { Length: > 0 } text ? text : ResUI.SvoRayNone;

    public object ConvertBack(object? value, Type targetType, object? parameter, CultureInfo culture)
        => throw new NotSupportedException();
}

/// <summary>Null or empty text to Collapsed, anything else to Visible.</summary>
public sealed class TextToVisibilityConverter : IValueConverter
{
    public object Convert(object? value, Type targetType, object? parameter, CultureInfo culture)
        => value is string { Length: > 0 } ? Visibility.Visible : Visibility.Collapsed;

    public object ConvertBack(object? value, Type targetType, object? parameter, CultureInfo culture)
        => throw new NotSupportedException();
}
