namespace ServiceLib.Handler;

public static class SubscriptionHandler
{
    /// <summary>
    /// Returns true when at least one subscription was actually updated, so callers can
    /// report success or failure instead of assuming the run worked.
    /// </summary>
    public static async Task<bool> UpdateProcess(Config config, string subId, bool blProxy, Func<bool, string, Task> updateFunc)
    {
        await updateFunc?.Invoke(false, ResUI.MsgUpdateSubscriptionStart);
        var subItem = await AppManager.Instance.SubItems();

        if (subItem is not { Count: > 0 })
        {
            await updateFunc?.Invoke(false, ResUI.MsgNoValidSubscription);
            return false;
        }

        var successCount = 0;
        foreach (var item in subItem)
        {
            try
            {
                if (!IsValidSubscription(item, subId))
                {
                    continue;
                }

                var hashCode = $"{item.Remarks}->";
                if (item.Enabled == false)
                {
                    await updateFunc?.Invoke(false, $"{hashCode}{ResUI.MsgSkipSubscriptionUpdate}");
                    continue;
                }

                // Create download handler
                var downloadHandle = CreateDownloadHandler(item, hashCode, updateFunc);
                await updateFunc?.Invoke(false, $"{hashCode}{ResUI.MsgStartGettingSubscriptions}");

                // Get all subscription content (main subscription + additional subscriptions)
                var pending = new ProviderMeta();
                var result = await DownloadAllSubscriptions(config, item, blProxy, downloadHandle, pending);

                // Process download result
                var activeBefore = config.IndexId.IsNotEmpty() ? await AppManager.Instance.GetProfileItem(config.IndexId) : null;
                if (await ProcessDownloadResult(config, item.Id, result, hashCode, updateFunc))
                {
                    successCount++;
                    await ApplyProviderMetaAsync(item.Id, pending);
                    await SvoRaySubscriptionRefresh.MarkSucceededAsync(item.Id, DateTimeOffset.UtcNow.ToUnixTimeSeconds());
                    // The refresh gives the servers new ids, so "same server" is judged by what it is.
                    if (activeBefore is { Subid: var activeSub } && activeSub == item.Id
                        && await AppManager.Instance.GetProfileItem(config.IndexId) is { } switchedTo
                        && (switchedTo.Remarks != activeBefore.Remarks || switchedTo.Address != activeBefore.Address))
                    {
                        await updateFunc?.Invoke(false, string.Format(ResUI.SvoRayActiveServerReplacedNotice, switchedTo.Remarks));
                    }
                }
                else if (await SvoRaySubscriptionRefresh.MarkFailedAsync(item.Id) is { } failed
                         && SvoRaySubscriptionRefresh.ShouldNotify(failed.FailedRefreshCount))
                {
                    await updateFunc?.Invoke(false, SvoRaySubscriptionRefresh.NotUpdatingMessage(failed));
                }

                await updateFunc?.Invoke(false, "-------------------------------------------------------");
            }
            catch (Exception ex)
            {
                var hashCode = $"{item.Remarks}->";
                // SvoRay: an error here can name the subscription's host; the log keeps its type.
                var error = SvoRayLogRedact.Describe(ex);
                Logging.SaveLog($"UpdateSubscription: {error}");
                await updateFunc?.Invoke(false, $"{hashCode}{ResUI.MsgFailedImportSubscription}: {error}");
                await updateFunc?.Invoke(false, "-------------------------------------------------------");
            }
        }

        await updateFunc?.Invoke(successCount > 0, $"{ResUI.MsgUpdateSubscriptionEnd}");
        return successCount > 0;
    }

    private static bool IsValidSubscription(SubItem item, string subId)
    {
        var id = item.Id.TrimEx();
        var url = item.Url.TrimEx();

        if (id.IsNullOrEmpty() || url.IsNullOrEmpty())
        {
            return false;
        }

        if (subId.IsNotEmpty() && item.Id != subId)
        {
            return false;
        }

        if (!url.StartsWith(Global.HttpsProtocol) && !url.StartsWith(Global.HttpProtocol))
        {
            return false;
        }

        return true;
    }

    private static DownloadService CreateDownloadHandler(SubItem item, string hashCode, Func<bool, string, Task> updateFunc)
    {
        if (!HttpRequestHeadersHelper.TryParse(item.RequestHeaders, out var requestHeaders))
        {
            throw new FormatException(ResUI.SubRequestHeadersInvalid);
        }

        var downloadHandle = new DownloadService
        {
            AcceptHeader = "*/*",
            RequestHeaders = requestHeaders
        };
        downloadHandle.Error += (sender2, args) =>
        {
            // SvoRay: the inner exception comes as an event of its own; neither names the host.
            updateFunc?.Invoke(false, $"{hashCode}{SvoRayLogRedact.Describe(args.GetException(), depth: 1)}");
        };
        return downloadHandle;
    }

    private static async Task<DownloadStringResult?> DownloadSubscriptionContent(DownloadService downloadHandle, string url, bool blProxy, string userAgent)
    {
        // Whatever the caller asked for, a running VPN is tried first and the direct connection
        // second: the provider's domain may be blocked, and then the VPN is the only way to the
        // servers. See SvoRaySubscriptionFetch.
        return await SvoRaySubscriptionFetch.FetchAsync(
            () => downloadHandle.GetRunningCoreProxyAsync(),
            proxy => downloadHandle.TryDownloadStringWithHeaders(url, proxy, userAgent));
    }

    private static async Task<string> DownloadAllSubscriptions(Config config, SubItem item, bool blProxy, DownloadService downloadHandle, ProviderMeta pending)
    {
        // Download main subscription content
        var result = await DownloadMainSubscription(config, item, blProxy, downloadHandle, pending);

        // Process additional subscription links (if any)
        if (item.ConvertTarget.IsNullOrEmpty() && item.MoreUrl.TrimEx().IsNotEmpty())
        {
            result = await DownloadAdditionalSubscriptions(item, result, blProxy, downloadHandle);
        }

        return result;
    }

    private static async Task<string> DownloadMainSubscription(Config config, SubItem item, bool blProxy, DownloadService downloadHandle, ProviderMeta pending)
    {
        // Prepare subscription URL and download directly
        var url = Utils.GetPunycode(item.Url.TrimEx());

        // If conversion is needed
        if (item.ConvertTarget.IsNotEmpty())
        {
            var subConvertUrl = config.ConstItem.SubConvertUrl.IsNullOrEmpty()
                ? Global.SubConvertUrls.FirstOrDefault()
                : config.ConstItem.SubConvertUrl;

            url = string.Format(subConvertUrl!, Utils.UrlEncode(url));

            if (!url.Contains("target="))
            {
                url += $"&target={item.ConvertTarget}";
            }

            if (!url.Contains("config="))
            {
                url += $"&config={Global.SubConvertConfig.FirstOrDefault()}";
            }
        }

        var download = await DownloadSubscriptionContent(downloadHandle, url, blProxy, item.UserAgent);
        var supportUrl = SvoRaySupportUrl.Normalize(download?.GetHeaderValue("Support-Url"));
        var changed = !string.Equals(item.SupportUrl, supportUrl, StringComparison.Ordinal);
        item.SupportUrl = supportUrl;

        // Only an answer that brought servers says anything about routing, usage and the title
        // (see ApplyProviderMetaAsync): a failed, empty or "expired" answer must not wipe what
        // the provider sent last time. They are held here until the servers are accepted.
        if (download?.Content.IsNotEmpty() == true)
        {
            pending.Routing = SvoRayServerRouting.FromSubscription(
                download.GetHeaderValue(SvoRayServerRouting.HeaderName),
                download.GetHeaderValue(SvoRayServerRouting.EnableHeaderName),
                download.Content);
            pending.Usage = SvoRaySubscriptionUsage.Parse(download.GetHeaderValue(SvoRaySubscriptionUsage.HeaderName))?.Serialize();
            pending.Title = SvoRaySubscriptionLabel.ParseTitle(download.GetHeaderValue(SvoRaySubscriptionLabel.HeaderName));
            pending.HasAnswer = true;
        }

        if (changed)
        {
            // The row was read before the download, which takes seconds: the automatic choice of
            // the fastest server may have been turned on or off meanwhile, and the whole-row
            // write would put the old value back.
            if (await AppManager.Instance.GetSubItem(item.Id) is { } fresh)
            {
                item.AutoFastest = fresh.AutoFastest;
            }
            await SQLiteHelper.Instance.UpdateAsync(item);
        }

        return download?.Content ?? string.Empty;
    }

    /// <summary>What the main answer said about routing, usage and the title, until its servers are accepted.</summary>
    private sealed class ProviderMeta
    {
        public bool HasAnswer { get; set; }
        public string? Routing { get; set; }
        public string? Usage { get; set; }
        public string? Title { get; set; }
    }

    /// <summary>
    /// Stores the provider's routing profile, usage and title once the answer's servers were
    /// accepted, the same condition under which the server list is replaced. Written on a fresh
    /// copy of the row, which the servers' import has touched meanwhile.
    /// </summary>
    private static async Task ApplyProviderMetaAsync(string id, ProviderMeta meta)
    {
        if (!meta.HasAnswer || await AppManager.Instance.GetSubItem(id) is not { } sub)
        {
            return;
        }

        var changed = !string.Equals(sub.RoutingProfile, meta.Routing, StringComparison.Ordinal)
                      || !string.Equals(sub.UsageInfo, meta.Usage, StringComparison.Ordinal)
                      || !string.Equals(sub.ProfileTitle, meta.Title, StringComparison.Ordinal);
        if (!changed)
        {
            return;
        }

        sub.RoutingProfile = meta.Routing;
        sub.UsageInfo = meta.Usage;
        sub.ProfileTitle = meta.Title;
        await SQLiteHelper.Instance.UpdateAsync(sub);
    }

    private static async Task<string> DownloadAdditionalSubscriptions(SubItem item, string mainResult, bool blProxy, DownloadService downloadHandle)
    {
        var result = mainResult;

        // If main subscription result is Base64 encoded, decode it first
        if (result.IsNotEmpty() && Utils.IsBase64String(result))
        {
            result = Utils.Base64Decode(result);
        }

        // Process additional URL list
        var lstUrl = item.MoreUrl.TrimEx().Split(",") ?? [];
        foreach (var it in lstUrl)
        {
            var url2 = Utils.GetPunycode(it);
            if (url2.IsNullOrEmpty())
            {
                continue;
            }

            var additionalResult = (await DownloadSubscriptionContent(downloadHandle, url2, blProxy, item.UserAgent))?.Content;

            if (additionalResult.IsNotEmpty())
            {
                // Process additional subscription results, add to main result
                if (Utils.IsBase64String(additionalResult))
                {
                    result += Environment.NewLine + Utils.Base64Decode(additionalResult);
                }
                else
                {
                    result += Environment.NewLine + additionalResult;
                }
            }
        }

        return result;
    }

    private static async Task<bool> ProcessDownloadResult(Config config, string id, string result, string hashCode, Func<bool, string, Task> updateFunc)
    {
        if (result.IsNullOrEmpty())
        {
            await updateFunc?.Invoke(false, $"{hashCode}{ResUI.MsgSubscriptionDecodingFailed}");
            return false;
        }

        await updateFunc?.Invoke(false, $"{hashCode}{ResUI.MsgGetSubscriptionSuccessfully}");

        // A short answer is normally a plain-text message from the subscription server
        // ("expired", "quota exceeded") and is worth showing. It can also be a single
        // profile link, and those carry credentials, so anything URI-shaped is withheld.
        if (result.Length < 99 && !LooksLikeProfileContent(result))
        {
            await updateFunc?.Invoke(false, $"{hashCode}{result}");
        }

        await updateFunc?.Invoke(false, $"{hashCode}{ResUI.MsgStartParsingSubscription}");

        // Add servers to configuration
        var ret = await ConfigHandler.AddBatchServers(config, result, id, true);
        if (ret == ConfigHandler.RejectedTooSmall)
        {
            await updateFunc?.Invoke(false, $"{hashCode}{ResUI.SvoRaySubscriptionListTooSmall}");
        }
        if (ret <= 0)
        {
            // Upstream wrote the whole downloaded payload here. That payload is a list of
            // profile links with UUIDs and passwords in them, and guiLogs is a plain file
            // users attach to bug reports, so only its shape is recorded.
            Logging.SaveLog($"FailedImportSubscription, {result.Length} chars received");
        }

        // Update completion message
        await updateFunc?.Invoke(false, ret > 0
                ? $"{hashCode}{ResUI.MsgUpdateSubscriptionEnd}"
                : $"{hashCode}{ResUI.MsgFailedImportSubscription}");

        return ret > 0;
    }

    /// <summary>
    /// True when the text looks like profile data rather than a human-readable server
    /// message. Every supported profile format is a URI, so a scheme separator is enough.
    /// </summary>
    private static bool LooksLikeProfileContent(string content)
    {
        return content.Contains("://");
    }
}
