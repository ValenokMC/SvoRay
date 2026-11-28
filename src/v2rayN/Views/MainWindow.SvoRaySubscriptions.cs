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
    async Task<ESvoRaySubscriptionAddResult> ISvoRaySubscriptionActions.AddSubscriptionAsync(string url, SvoRaySubscriptionOptions options)
    {
        if (ViewModel is not { } viewModel)
        {
            return ESvoRaySubscriptionAddResult.NoServers;
        }
        string? createdId = null;
        try
        {
            var existing = await FindSubscriptionAsync(url);
            var lastBefore = existing?.LastSuccessTime ?? 0;
            if (existing is null)
            {
                // Stored before the first download, with what the provider may need for it
                // (User-Agent, headers, conversion); v2rayN's own add names it as usual.
                if (await ConfigHandler.AddSubItem(_config, url) != 0
                    || await FindSubscriptionAsync(url) is not { } created)
                {
                    return ESvoRaySubscriptionAddResult.NoServers;
                }
                options.ApplyTo(created);
                await ConfigHandler.AddSubItem(_config, created);
                createdId = created.Id;
            }

            // The home screen's "Add": downloads, picks the new provider's first server, reloads.
            var imported = await viewModel.ImportSubscriptionAndRefreshAsync(url, replaceCurrent: false);
            var after = await FindSubscriptionAsync(url);
            var result = SvoRaySubscriptionAdd.Outcome(existing is not null, imported, lastBefore, after?.LastSuccessTime ?? 0);

            if (result == ESvoRaySubscriptionAddResult.NoServers && createdId is not null)
            {
                // As the import does for a link it added itself: an empty entry is not kept.
                await DropEmptyAsync(viewModel, createdId);
            }
            else if (SvoRaySubscriptionAdd.CountsAsRefresh(result))
            {
                await MarkRefreshedAsync(after?.Id);
            }
            await RefreshServerRoutingFlagAsync();
            return result;
        }
        catch (Exception ex)
        {
            // The failure kind only: the exception message can echo the private URL.
            Logging.SaveLog($"SvoRay subscriptions page import failed: {ex.GetType().Name}");
            if (createdId is not null)
            {
                await DropEmptyAsync(viewModel, createdId);
            }
            return ESvoRaySubscriptionAddResult.NoServers;
        }
    }

    /// <inheritdoc />
    async Task<bool> ISvoRaySubscriptionActions.CreateGroupAsync(string name)
    {
        try
        {
            if (await ConfigHandler.AddSubItem(_config, new SubItem { Id = string.Empty, Remarks = name, Url = string.Empty }) != 0)
            {
                return false;
            }
            await ((ISvoRaySubscriptionActions)this).ApplySubscriptionEditAsync();
            return true;
        }
        catch (Exception ex)
        {
            Logging.SaveLog("SvoRay create subscription group", ex);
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
            // Only those UpdateProcess would download: a turned-off one or a group without a
            // link is skipped there and would only count as a failure here.
            var now = DateTimeOffset.Now;
            var ids = (await AppManager.Instance.SubItems() ?? [])
                .Where(item => subId.IsNullOrEmpty() || item.Id == subId)
                .Where(item => SvoRaySubscriptionCard.For(item, 0, now).CanUpdate)
                .Select(item => item.Id)
                .ToList();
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

    /// <summary>The subscription with this link, matched as the home screen's import matches it.</summary>
    private static async Task<SubItem?> FindSubscriptionAsync(string url)
    {
        return (await AppManager.Instance.SubItems() ?? [])
            .FirstOrDefault(item => string.Equals(item.Url.TrimEx(), url.TrimEx(), StringComparison.OrdinalIgnoreCase));
    }

    private static async Task DropEmptyAsync(MainWindowViewModel viewModel, string subId)
    {
        try
        {
            if (await ConfigHandler.RemoveSubscriptionIfEmpty(_config, subId))
            {
                await viewModel.RefreshSimpleUiAsync(keepCoreIfUnchanged: true);
            }
        }
        catch (Exception ex)
        {
            Logging.SaveLog("SvoRay drop empty subscription", ex);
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
