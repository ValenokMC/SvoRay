namespace ServiceLib.Common;

/// <summary>One entry of the outbound picker of a routing rule.</summary>
/// <param name="Tag">What goes into the rule's outboundTag: a built-in tag or a profile's name.</param>
/// <param name="Detail">A second line: the protocol and address of a profile; null for a built-in tag.</param>
/// <param name="IsBuiltIn">proxy, direct or block.</param>
/// <param name="IsAmbiguous">Several profiles share this name, so the core may pick another one.</param>
public sealed record SvoRayOutboundChoice(string Tag, string? Detail, bool IsBuiltIn, bool IsAmbiguous);

/// <summary>
/// The searchable list behind a rule's outbound: the built-in tags first, then every profile a
/// rule can name (not custom configs, which have no outbound of their own), by name. Takes the
/// place of v2rayN's profile selection window.
/// </summary>
public static class SvoRayOutboundChoices
{
    /// <summary>More than that is no longer a list anybody reads; the search narrows it.</summary>
    public const int MaxProfiles = 200;

    public static IReadOnlyList<SvoRayOutboundChoice> Filter(IEnumerable<ProfileItemModel>? profiles, string? query)
    {
        var text = query?.Trim() ?? string.Empty;
        bool Matches(string? value) => text.Length == 0
            || (value?.Contains(text, StringComparison.OrdinalIgnoreCase) ?? false);

        var choices = Global.OutboundTags
            .Where(tag => Matches(tag))
            .Select(tag => new SvoRayOutboundChoice(tag, null, true, false))
            .ToList();

        var named = (profiles ?? [])
            .Where(profile => profile.ConfigType != EConfigType.Custom && profile.Remarks.IsNotEmpty())
            // The name exactly as stored: the core finds a rule's outbound by an exact match.
            .GroupBy(profile => profile.Remarks, StringComparer.Ordinal)
            .Where(group => !Global.OutboundTags.Contains(group.Key));
        foreach (var group in named)
        {
            var first = group.First();
            if (!Matches(group.Key) && !Matches(first.Address) && !Matches(first.SubRemarks))
            {
                continue;
            }
            var detail = first.Address.IsNullOrEmpty()
                ? first.ConfigType.ToString()
                : $"{first.ConfigType} · {first.Address}:{first.Port}";
            choices.Add(new SvoRayOutboundChoice(group.Key, detail, false, group.Skip(1).Any()));
            if (choices.Count(choice => !choice.IsBuiltIn) >= MaxProfiles)
            {
                break;
            }
        }
        return choices;
    }
}
