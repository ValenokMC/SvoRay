namespace v2rayN.Views.SvoRay;

/// <summary>
/// What the Subscriptions page asks of the window. Adding and removing a subscription run the
/// home screen's own code (MainWindow: the import of the simple screen, RemoveSourceAsync with
/// its question), so both places behave the same: a new link that brings no servers is not
/// kept, removing the subscription of the running server moves to the next one or disconnects.
/// The window implements it in MainWindow.SvoRaySubscriptions.cs; the page reaches it through
/// <see cref="SvoRayPage.Shell"/>.
/// </summary>
public interface ISvoRaySubscriptionActions
{
    /// <summary>
    /// Imports a subscription link as the home screen's "Add" does: downloads it at once and
    /// keeps it only when it brought servers. Returns whether it did.
    /// </summary>
    Task<bool> AddSubscriptionAsync(string url);

    /// <summary>
    /// Refreshes one subscription, or every one for a null <paramref name="subId"/>, directly or
    /// through the running connection. Returns whether at least one was refreshed.
    /// </summary>
    Task<bool> UpdateSubscriptionsAsync(string? subId, bool viaProxy);

    /// <summary>
    /// Asks the home screen's question and removes the subscription with all its servers, as its
    /// bin in the server list does. Returns once it is gone or the user said no.
    /// </summary>
    Task RemoveSubscriptionAsync(string subId, string label, int serverCount);

    /// <summary>
    /// After a subscription's settings were saved: refreshes the lists and the home screen, and
    /// rebuilds the connection only when its config changed (previous or next proxy, say).
    /// </summary>
    Task ApplySubscriptionEditAsync();
}
