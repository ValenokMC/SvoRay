namespace ServiceLib.Common;

/// <summary>
/// The searchable server picker that replaces v2rayN's ProfilesSelectWindow where a server is
/// named by its remarks, as a subscription's previous and next proxy are
/// (CoreConfigContextBuilder looks them up with GetProfileItemViaRemarks). Like that window as
/// SubEditViewModel opens it, custom config servers are left out.
/// </summary>
public static class SvoRayProfileSearch
{
    /// <summary>At most this many suggestions, so a list of thousands of servers stays quick to open.</summary>
    public const int MaxResults = 50;

    /// <summary>
    /// Names of the servers whose name contains <paramref name="query"/> (any case), each name
    /// once, in list order; all of them for an empty query.
    /// </summary>
    public static List<string> Remarks(IEnumerable<ProfileItem> profiles, string? query)
    {
        var text = query?.Trim() ?? string.Empty;
        return profiles
            .Where(profile => profile.ConfigType != EConfigType.Custom && profile.Remarks.IsNotEmpty())
            .Select(profile => profile.Remarks)
            .Where(remarks => text.Length == 0 || remarks.Contains(text, StringComparison.OrdinalIgnoreCase))
            .Distinct(StringComparer.Ordinal)
            .Take(MaxResults)
            .ToList();
    }
}
