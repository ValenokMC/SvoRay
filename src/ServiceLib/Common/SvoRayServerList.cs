namespace ServiceLib.Common;

/// <summary>
/// Builds the simple screen's server list: every server of every subscription, in the order of
/// the subscriptions, then the servers added on their own. The flat list feeds the tray; the
/// grouped one puts a heading over each source, so a subscription can be removed from the list
/// itself, and ends with a row that adds another source. With <c>autoTitle</c> given, a
/// subscription with at least two servers that can take turns gets an "automatically the fastest"
/// row first among its servers, in both lists (<see cref="SvoRayAutoServer"/>).
/// </summary>
public static class SvoRayServerList
{
    public static (List<SimpleServerItem> Servers, List<SimpleServerItem> Grouped) Build(
        IReadOnlyList<ProfileItemModel> profiles,
        IReadOnlyList<SubItem> subs,
        string standaloneTitle,
        string addTitle,
        string? autoTitle = null)
    {
        var order = subs.Select((sub, index) => (sub.Id, index)).ToDictionary(t => t.Id, t => t.index);
        var labels = subs.ToDictionary(sub => sub.Id, SvoRaySubscriptionLabel.For);
        string? SubIdOf(ProfileItemModel profile) =>
            profile.Subid.IsNotEmpty() && order.ContainsKey(profile.Subid) ? profile.Subid : null;

        var severalSources = profiles.Select(SubIdOf).Distinct().Count() > 1;
        var servers = profiles
            .Select((profile, position) => (profile, position))
            .OrderBy(t => SubIdOf(t.profile) is { } subId ? order[subId] : int.MaxValue)
            .ThenBy(t => t.position)
            .Select(t =>
            {
                var subId = SubIdOf(t.profile);
                var name = t.profile.GetDisplayName();
                var (flag, plainName) = SvoRayFlag.Split(name);
                var text = SvoRaySubscriptionLabel.Compose(subId is null ? null : labels[subId], name, severalSources);
                return new SimpleServerItem
                {
                    Kind = ESimpleServerItemKind.Server,
                    ID = t.profile.IndexId,
                    Text = text,
                    ShortText = SvoRayFlag.Split(text).Text,
                    FlagCode = flag,
                    Icon = SvoRayServerIcon.For(t.profile.ConfigType, t.profile.ProtoExtra, flag),
                    ListText = plainName,
                    SubId = subId,
                    SourceLabel = name,
                    CanRemove = subId is null,
                };
            })
            .ToList();

        // The automatic rows, one per subscription with two servers or more that can take turns.
        var autoRows = new Dictionary<string, SimpleServerItem>();
        if (autoTitle.IsNotEmpty())
        {
            foreach (var sub in subs)
            {
                // The list carries no full server, so this is SvoRayAutoServer.IsCandidate's cheap part.
                var eligible = profiles.Count(p => p.Subid == sub.Id
                    && !p.ConfigType.IsComplexType() && p.ConfigType != EConfigType.WireGuard
                    && p.Port > 0 && p.Address.IsNotEmpty());
                if (eligible < 2)
                {
                    continue;
                }
                var plainLabel = SvoRayFlag.Split(labels[sub.Id]).Text;
                autoRows[sub.Id] = new SimpleServerItem
                {
                    Kind = ESimpleServerItemKind.Auto,
                    ID = SvoRayAutoServer.RowId(sub.Id),
                    Text = $"{labels[sub.Id]} · {autoTitle}",
                    ShortText = $"{plainLabel} · {autoTitle}",
                    ListText = autoTitle!,
                    Icon = ESvoRayServerIcon.Auto,
                    SubId = sub.Id,
                    SourceLabel = labels[sub.Id],
                };
            }
            // Each first among its subscription's servers; both selectors share the objects.
            servers = servers
                .GroupBy(t => t.SubId)
                .SelectMany(group => group.Key is { } subId && autoRows.TryGetValue(subId, out var auto)
                    ? group.Prepend(auto)
                    : group)
                .ToList();
        }

        var grouped = new List<SimpleServerItem>();
        foreach (var sub in subs)
        {
            var own = servers.Where(t => t.SubId == sub.Id && !t.IsAuto).ToList();
            // An empty subscription stays listed while it has a link, so a broken one can still be removed.
            if (own.Count == 0 && sub.Url.IsNullOrEmpty())
            {
                continue;
            }
            var (labelFlag, plainLabel) = SvoRayFlag.Split(labels[sub.Id]);
            grouped.Add(new SimpleServerItem
            {
                Kind = ESimpleServerItemKind.Subscription,
                Text = $"{labels[sub.Id]} · {own.Count}",
                ShortText = $"{plainLabel} · {own.Count}",
                FlagCode = labelFlag,
                ListText = $"{plainLabel} · {own.Count}",
                SubId = sub.Id,
                SourceLabel = labels[sub.Id],
                Count = own.Count,
                CanRemove = true,
            });
            if (autoRows.TryGetValue(sub.Id, out var autoRow))
            {
                grouped.Add(autoRow);
            }
            grouped.AddRange(own);
        }

        var standalone = servers.Where(t => t.SubId is null).ToList();
        if (standalone.Count > 0)
        {
            grouped.Add(new SimpleServerItem
            {
                Kind = ESimpleServerItemKind.Standalone,
                Text = standaloneTitle,
                ListText = standaloneTitle,
                Count = standalone.Count,
            });
            grouped.AddRange(standalone);
        }

        grouped.Add(new SimpleServerItem
        {
            Kind = ESimpleServerItemKind.Add,
            Text = addTitle,
            ListText = addTitle,
        });

        return (servers, grouped);
    }
}
