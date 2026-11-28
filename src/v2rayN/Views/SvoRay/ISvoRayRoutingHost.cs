namespace v2rayN.Views.SvoRay;

/// <summary>
/// What the Routing page needs from the window beyond the shell: the connection it may have to
/// rebuild and the home screen's routing summary it has to keep true. The window (MainWindow)
/// implements it in MainWindow.SvoRayRouting.cs.
/// </summary>
public interface ISvoRayRoutingHost
{
    /// <summary>Whether the subscription of the selected server sends a routing profile.</summary>
    bool HasServerRouting { get; }

    /// <summary>
    /// Rebuilds SvoRay's rule set from the routing choices the page has written into the config,
    /// saves the config, updates the home screen's summary and, on a live connection, reloads the
    /// core, which reads the rules at startup only. Throws when something fails.
    /// </summary>
    Task ApplyRoutingAsync();

    /// <summary>
    /// After a v2rayN rule set or the domain strategy changed: refreshes the window's routing
    /// menu and, when the change touches what the core runs (the active set or the strategy),
    /// reloads a live connection.
    /// </summary>
    Task RoutingSetsChangedAsync(bool affectsCore);
}
