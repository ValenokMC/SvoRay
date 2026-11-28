using System.Windows.Controls;

namespace v2rayN.Views.SvoRay;

/// <summary>The selectors of the subscription panels: a stored string value shown with a readable text.</summary>
internal static class SubscriptionChoices
{
    /// <summary>One entry: the stored value and what the user reads.</summary>
    private sealed record Choice(string Value, string Text)
    {
        public override string ToString() => Text;
    }

    /// <summary>The values, "None" for the empty one, and the stored value even when it is not among them.</summary>
    public static void Fill(ComboBox box, IEnumerable<string> values, string? current)
    {
        var list = values.Distinct().ToList();
        var value = current ?? string.Empty;
        if (!list.Contains(value))
        {
            list.Add(value);
        }
        var choices = list.Select(item => new Choice(item, item.IsNullOrEmpty() ? ResUI.SvoRaySubsNone : item)).ToList();
        box.ItemsSource = choices;
        box.SelectedItem = choices.First(choice => choice.Value == value);
    }

    /// <summary>The selected value; empty for "None".</summary>
    public static string ValueOf(ComboBox box) => (box.SelectedItem as Choice)?.Value ?? string.Empty;

    /// <summary>The conversion targets of SubEditWindow.</summary>
    public static void FillConvertTargets(ComboBox box, string? current) => Fill(box, Global.SubConvertTargets, current);

    /// <summary>As SubEditWindow: every core but v2rayN itself, and none.</summary>
    public static void FillCores(ComboBox box, string? current)
    {
        var cores = Utils.GetEnumNames<ECoreType>().Where(name => name != nameof(ECoreType.v2rayN)).Prepend(string.Empty);
        Fill(box, cores, current);
    }
}
