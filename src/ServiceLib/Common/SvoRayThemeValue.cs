namespace ServiceLib.Common;

/// <summary>
/// The theme setting (UIItem.CurrentTheme) as the theme selectors write it. Empty is v2rayN's
/// default, which follows Windows like <see cref="ETheme.FollowSystem"/> does; SvoRay's App page
/// offers it as "Default".
/// </summary>
public static class SvoRayThemeValue
{
    /// <summary>Whether the window takes Windows' light or dark mode, also when Windows changes it.</summary>
    public static bool FollowsSystem(string? theme)
        => theme.IsNullOrEmpty() || theme == nameof(ETheme.FollowSystem);

    /// <summary>
    /// What a selector's value means for the stored theme: the value to write, or null to write
    /// nothing. Null from a selector is no choice at all (a combo box gives it when the stored
    /// theme is not in its list, Avalonia's "Aquatic" say), so it never overwrites the theme; ""
    /// comes only from picking "Default". The same value as stored writes nothing either, and
    /// null and "" stored are the same.
    /// </summary>
    public static string? ToSave(string? picked, string? stored)
    {
        if (picked is null || picked == (stored ?? string.Empty))
        {
            return null;
        }
        return picked;
    }
}
