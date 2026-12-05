namespace ServiceLib.Common;

/// <summary>
/// Environment variables SvoRay does not take over from whoever started it. SvoRay runs as
/// administrator, but its environment comes from the user (their own variables included), and
/// these would change which browser engine its VK sign-in window loads and with what arguments and
/// profile (<c>WEBVIEW2_*</c>), or load extra code into a .NET program
/// (<c>DOTNET_STARTUP_HOOKS</c>). They are removed from SvoRay's own process at startup, so no
/// program it starts inherits them, and again from the start info of the cores and the FreeTurn
/// client.
/// </summary>
public static class SvoRayProcessEnvironment
{
    public const string WebView2Prefix = "WEBVIEW2_";
    public const string StartupHooks = "DOTNET_STARTUP_HOOKS";

    /// <summary>Whether the variable <paramref name="name"/> is one SvoRay does not pass on.</summary>
    public static bool IsUnsafe(string? name)
    {
        return name is not null
            && (name.StartsWith(WebView2Prefix, StringComparison.OrdinalIgnoreCase)
                || name.Equals(StartupHooks, StringComparison.OrdinalIgnoreCase));
    }

    /// <summary>The names in <paramref name="environment"/> (as from <see cref="Environment.GetEnvironmentVariables()"/>) that are unsafe.</summary>
    public static IReadOnlyList<string> UnsafeNames(System.Collections.IDictionary environment)
    {
        return environment.Keys.OfType<string>().Where(IsUnsafe).ToList();
    }

    /// <summary>
    /// Removes the unsafe variables from SvoRay's own process, so the WebView2 it creates and
    /// every program it starts from now on is without them. Returns their names (never values).
    /// </summary>
    public static IReadOnlyList<string> ScrubCurrentProcess()
    {
        var names = UnsafeNames(Environment.GetEnvironmentVariables());
        foreach (var name in names)
        {
            Environment.SetEnvironmentVariable(name, null);
        }
        return names;
    }

    /// <summary>Removes the unsafe variables from the environment <paramref name="info"/> starts a program with.</summary>
    public static void Scrub(ProcessStartInfo info)
    {
        foreach (var name in info.Environment.Keys.Where(IsUnsafe).ToList())
        {
            info.Environment.Remove(name);
        }
    }
}
