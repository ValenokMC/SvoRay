namespace ServiceLib.Handler;

/// <summary>
/// SvoRay's rules about v2rayN's rule sets, for the Routing page's expert part. The set SvoRay
/// builds from the user's routing choices (<see cref="SvoRayRoutingHandler.ApplyAsync"/>) is
/// rebuilt on every save and every connect, so a hand edit would be lost: it is shown as
/// automatic and can only be copied, and its name is not given to another set.
/// </summary>
public static class SvoRayRoutingSets
{
    /// <summary>
    /// Whether SvoRay writes this set itself: the one its settings point at, or, while they point
    /// at none, the one under its name (which <see cref="SvoRayRoutingHandler.ApplyAsync"/> would
    /// take over).
    /// </summary>
    public static bool IsAutomatic(RoutingItem? item, SvoRayItem? settings)
    {
        if (item is null)
        {
            return false;
        }
        if (settings?.RoutingId.IsNotEmpty() == true && item.Id == settings.RoutingId)
        {
            return true;
        }
        return IsReservedName(item.Remarks);
    }

    /// <summary>The name of SvoRay's own set, which no other set may take.</summary>
    public static bool IsReservedName(string? remarks) =>
        string.Equals(remarks?.Trim(), SvoRayRoutingHandler.RoutingRemarks, StringComparison.OrdinalIgnoreCase);

    /// <summary>
    /// "Name (copy)", or "Name (copy 2)" and so on while that is taken, so a copy never takes the
    /// name of a set that exists, SvoRay's own included.
    /// </summary>
    public static string CopyName(string? source, IEnumerable<string?> existing, string copyWord)
    {
        var taken = existing.Where(name => name is not null).Select(name => name!.Trim())
            .ToHashSet(StringComparer.OrdinalIgnoreCase);
        var stem = source.IsNullOrEmpty() ? SvoRayRoutingHandler.RoutingRemarks : source!.Trim();
        var name = $"{stem} ({copyWord})";
        for (var i = 2; taken.Contains(name) || IsReservedName(name); i++)
        {
            name = $"{stem} ({copyWord} {i})";
        }
        return name;
    }

    /// <summary>
    /// A new, inactive set with the source's rules and options under a free name, sorted last.
    /// The rules get new ids, so the two sets share nothing.
    /// </summary>
    public static RoutingItem BuildCopy(RoutingItem source, IReadOnlyCollection<RoutingItem> existing, string copyWord)
    {
        var rules = source.RuleSet.IsNullOrEmpty()
            ? []
            : JsonUtils.Deserialize<List<RulesItem>>(source.RuleSet) ?? [];
        foreach (var rule in rules)
        {
            rule.Id = Utils.GetGuid(false);
        }

        return new RoutingItem
        {
            Id = string.Empty,
            Remarks = CopyName(source.Remarks, existing.Select(item => item.Remarks), copyWord),
            Url = source.Url,
            RuleSet = JsonUtils.Serialize(rules, false),
            RuleNum = rules.Count,
            Enabled = true,
            Locked = false,
            CustomIcon = source.CustomIcon,
            CustomRulesetPath4Singbox = source.CustomRulesetPath4Singbox,
            DomainStrategy = source.DomainStrategy,
            DomainStrategy4Singbox = source.DomainStrategy4Singbox,
            Sort = existing.Count == 0 ? 1 : existing.Max(item => item.Sort) + 1,
            IsActive = false,
        };
    }

    /// <summary>Stores a copy of the set; returns it, or null when it could not be saved.</summary>
    public static async Task<RoutingItem?> CopyAsync(Config config, RoutingItem source, string copyWord)
    {
        var items = await AppManager.Instance.RoutingItems() ?? [];
        var copy = BuildCopy(source, items, copyWord);
        return await ConfigHandler.SaveRoutingItem(config, copy) == 0 ? copy : null;
    }
}
