namespace ServiceLib.Common;

/// <summary>
/// The name of the object that keeps SvoRay to one running copy. Windows keeps names without a
/// prefix per logon session, so a second user (fast user switching, remote desktop) started a
/// second copy that fought the first over the cores, the kill switch filters and the TUN
/// adapter. In the global namespace the name is the same in every session.
/// </summary>
public static class SvoRayInstance
{
    public const string GlobalPrefix = "Global\\";

    /// <param name="exePathKey">The hash of the program's path, which tells builds in different folders apart.</param>
    public static string GlobalName(string exePathKey) => GlobalPrefix + exePathKey;

    /// <summary>
    /// Whether <paramref name="name"/> is in the global namespace, i.e. shared by every logon
    /// session of the computer.
    /// </summary>
    public static bool IsGlobal(string name) =>
        name.StartsWith(GlobalPrefix, StringComparison.OrdinalIgnoreCase);
}
