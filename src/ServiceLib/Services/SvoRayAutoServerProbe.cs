namespace ServiceLib.Services;

/// <summary>
/// Measures the servers of a subscription for <see cref="SvoRayAutoServer"/>: the real ping of
/// the Servers page ("Ping all", <see cref="ESpeedActionType.Realping"/>), without its progress
/// texts and its IP lookups. Each batch runs in a separate test core with one local port per
/// server, so the running connection is not touched; the test core's own traffic leaves past
/// the tunnel like the main core's (TUN protects the core programs, the kill switch trusts them).
/// The results also become the servers' delays on the Servers page.
/// </summary>
public static class SvoRayAutoServerProbe
{
    private static readonly SemaphoreSlim _gate = new(1, 1);

    /// <summary>
    /// The delay of every server in ms; 0 or less for one that did not answer (or whose test
    /// core did not start). Null when a round is already running.
    /// </summary>
    public static async Task<Dictionary<string, int>?> MeasureAsync(Config config, IReadOnlyList<ProfileItem> servers,
        CancellationToken ct = default)
    {
        if (!await _gate.WaitAsync(0, ct))
        {
            return null;
        }
        try
        {
            var results = new ConcurrentDictionary<string, int>();
            var pageSize = config.SpeedTestItem.SpeedTestPageSize ?? Global.SpeedTestPageSize;
            foreach (var batch in Batches(servers, p => AppManager.Instance.GetCoreType(p, p.ConfigType), pageSize))
            {
                ct.ThrowIfCancellationRequested();
                await MeasureBatchAsync(batch, results, ct);
            }
            await ProfileExManager.Instance.SaveTo();
            return servers.ToDictionary(p => p.IndexId, p => results.GetValueOrDefault(p.IndexId, -1));
        }
        finally
        {
            _gate.Release();
        }
    }

    /// <summary>
    /// The servers as test items, one batch per core and at most <paramref name="pageSize"/> per
    /// batch - the same split the Servers page's test makes.
    /// </summary>
    public static List<List<ServerTestItem>> Batches(IReadOnlyList<ProfileItem> servers,
        Func<ProfileItem, ECoreType> coreTypeOf, int pageSize)
    {
        pageSize = Math.Max(pageSize, 1);
        return servers
            .Select((profile, index) => new ServerTestItem
            {
                IndexId = profile.IndexId,
                Address = profile.Address,
                Port = profile.Port,
                ConfigType = profile.ConfigType,
                QueueNum = index,
                Profile = profile,
                CoreType = coreTypeOf(profile) == ECoreType.sing_box ? ECoreType.sing_box : ECoreType.Xray,
            })
            .GroupBy(item => item.CoreType)
            .SelectMany(group => group.Chunk(pageSize).Select(chunk => chunk.ToList()))
            .ToList();
    }

    private static async Task MeasureBatchAsync(List<ServerTestItem> batch, ConcurrentDictionary<string, int> results,
        CancellationToken ct)
    {
        ProcessService? process = null;
        try
        {
            process = await CoreManager.Instance.LoadCoreConfigSpeedtest(batch);
            if (process is null)
            {
                return;
            }
            await Task.Delay(1000, ct);
            if (process.HasExited)
            {
                // It could not take its ports (the Servers page's own test holds them, say).
                // Measuring now would go through whatever answers there - another test core,
                // another server - so the batch counts as unanswered.
                Logging.SaveLog("SvoRay auto server probe: the test core exited before measuring");
                return;
            }

            await Parallel.ForEachAsync(batch, new ParallelOptions { MaxDegreeOfParallelism = batch.Count, CancellationToken = ct },
                async (item, innerCt) =>
                {
                    if (!item.AllowTest || item.IndexId.IsNullOrEmpty())
                    {
                        return;
                    }
                    var delay = await ConnectionHandler.GetRealPingTime(
                        new WebProxy($"socks5://{Global.Loopback}:{item.Port}"), innerCt);
                    results[item.IndexId] = delay;
                    ProfileExManager.Instance.SetTestDelay(item.IndexId, delay);
                });
        }
        catch (OperationCanceledException) when (ct.IsCancellationRequested)
        {
            throw;
        }
        catch (Exception ex)
        {
            Logging.SaveLog("SvoRay auto server probe", ex);
        }
        finally
        {
            if (process is not null)
            {
                await process.StopAsync();
            }
        }
    }
}
