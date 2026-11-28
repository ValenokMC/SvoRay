using v2rayN.Views.SvoRay;

namespace v2rayN.Views;

/// <summary>
/// The Subscriptions page's way into the home screen's code (<see cref="ISvoRaySubscriptionActions"/>):
/// the same view model calls, the same question before a removal and the same refresh of the
/// home screen afterwards, so a subscription added or removed on either screen ends up the same.
/// </summary>
public partial class MainWindow : ISvoRaySubscriptionActions
{
    /// <inheritdoc />
    async Task<bool> ISvoRaySubscriptionActions.AddSubscriptionAsync(string url)
    {
        if (ViewModel is not { } viewModel)
        {
            return false;
        }
        try
        {
            // The home screen's "Add": downloads at once and drops a new link that brought no
            // servers (MainWindowViewModel.ImportSubscriptionAndRefreshAsync).
            if (!await viewModel.ImportSubscriptionAndRefreshAsync(url, replaceCurrent: false))
            {
                return false;
            }
            var added = (await AppManager.Instance.SubItems() ?? [])
                .FirstOrDefault(item => string.Equals(item.Url.TrimEx(), url.TrimEx(), StringComparison.OrdinalIgnoreCase));
            await MarkRefreshedAsync(added?.Id);
            await RefreshServerRoutingFlagAsync();
            return true;
        }
        catch (Exception ex)
        {
            // The failure kind only: the exception message can echo the private URL.
            Logging.SaveLog($"SvoRay subscriptions page import failed: {ex.GetType().Name}");
            return false;
        }
    }

    /// <inheritdoc />
    async Task<bool> ISvoRaySubscriptionActions.UpdateSubscriptionsAsync(string? subId, bool viaProxy)
    {
        if (ViewModel is not { } viewModel)
        {
            return false;
        }
        try
        {
            // One subscription at a time, as the automatic update does (TaskManager), so the
            // card can say when each one was last refreshed. A download that fails does not
            // throw; the handler reports it through the result. The handler rebuilds the
            // routing and reloads the core only when the config really changed, and the
            // config holds only the selected server, so this does not restart it per list.
            var ids = subId.IsNotEmpty()
                ? [subId!]
                : (await AppManager.Instance.SubItems() ?? []).Select(item => item.Id).ToList();
            var updated = false;
            foreach (var id in ids)
            {
                if (await viewModel.UpdateSubscriptionProcess(id, viaProxy))
                {
                    updated = true;
                    await MarkRefreshedAsync(id);
                }
            }

            // The tail of the home screen's refresh button.
            await viewModel.RefreshSimpleUiAsync(keepCoreIfUnchanged: true);
            await RefreshServerRoutingFlagAsync();
            return updated;
        }
        catch (Exception ex)
        {
            Logging.SaveLog($"SvoRay subscriptions page update failed: {ex.GetType().Name}");
            return false;
        }
    }

    /// <inheritdoc />
    Task ISvoRaySubscriptionActions.RemoveSubscriptionAsync(string subId, string label, int serverCount)
    {
        return RemoveSourceAsync(string.Format(ResUI.SvoRayRemoveSubscriptionConfirm, label, serverCount), subId, null);
    }

    /// <inheritdoc />
    async Task ISvoRaySubscriptionActions.ApplySubscriptionEditAsync()
    {
        if (ViewModel is not { } viewModel)
        {
            return;
        }
        try
        {
            await viewModel.RefreshSimpleUiAsync(keepCoreIfUnchanged: true);
            await RefreshServerRoutingFlagAsync();
        }
        catch (Exception ex)
        {
            Logging.SaveLog("SvoRay subscription edit refresh", ex);
        }
    }

    /// <summary>
    /// Stamps a refresh that worked the way the automatic update stamps its own
    /// (SvoRayAutoUpdate.UpdateTimeAfterAttempt), so the next automatic one counts from it.
    /// </summary>
    private static async Task MarkRefreshedAsync(string? subId)
    {
        if (await AppManager.Instance.GetSubItem(subId) is not { } sub)
        {
            return;
        }
        sub.UpdateTime = SvoRayAutoUpdate.UpdateTimeAfterAttempt(sub, DateTimeOffset.UtcNow.ToUnixTimeSeconds(), success: true);
        await ConfigHandler.AddSubItem(_config, sub);
    }
}
