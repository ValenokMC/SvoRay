namespace ServiceLib.Common;

/// <summary>
/// The order in which a subscription is fetched. A provider's domain is often blocked, and the
/// servers that would get around the block come from that very subscription, so a refresh that
/// goes only one way has no way out: through the running VPN first (the connection that works
/// when the domain is blocked), then direct, then through the VPN again when it was not up at
/// the start but is by the time the direct attempt has failed.
/// </summary>
public static class SvoRaySubscriptionFetch
{
    /// <summary>
    /// Runs <paramref name="download"/> through the proxy and without it in that order and
    /// returns the first answer with content, or null when none had.
    /// </summary>
    /// <param name="resolveProxy">The local proxy of the running core, or null while there is none.</param>
    /// <param name="download">One attempt; a null proxy means a direct connection.</param>
    public static async Task<DownloadStringResult?> FetchAsync(
        Func<Task<IWebProxy?>> resolveProxy,
        Func<IWebProxy?, Task<DownloadStringResult?>> download)
    {
        var proxy = await resolveProxy();
        var proxyTried = false;
        if (proxy is not null)
        {
            proxyTried = true;
            var viaProxy = await download(proxy);
            if (viaProxy?.Content.IsNotEmpty() == true)
            {
                return viaProxy;
            }
        }

        var direct = await download(null);
        if (direct?.Content.IsNotEmpty() == true)
        {
            return direct;
        }

        if (!proxyTried && await resolveProxy() is { } lateProxy)
        {
            var viaLateProxy = await download(lateProxy);
            if (viaLateProxy?.Content.IsNotEmpty() == true)
            {
                return viaLateProxy;
            }
        }

        return direct;
    }

    /// <summary>
    /// Host names of the subscriptions' addresses (and their additional links), as routing
    /// matchers. Only valid names go in: a bare address, a host without a dot and anything with
    /// odd characters are left out, since the list ends up in the core's config.
    /// </summary>
    public static List<string> HostMatchers(IEnumerable<SubItem>? subscriptions)
    {
        var hosts = new List<string>();
        foreach (var sub in subscriptions ?? [])
        {
            var urls = new List<string> { sub.Url };
            urls.AddRange((sub.MoreUrl ?? string.Empty).Split(',', StringSplitOptions.RemoveEmptyEntries));
            foreach (var url in urls)
            {
                var host = ValidHost(url);
                if (host is not null && !hosts.Contains(host, StringComparer.Ordinal))
                {
                    hosts.Add(host);
                }
            }
        }
        return hosts.Select(h => $"domain:{h}").ToList();
    }

    private static string? ValidHost(string? url)
    {
        var text = url.TrimEx();
        if (!Uri.TryCreate(text, UriKind.Absolute, out var uri)
            || (uri.Scheme != Uri.UriSchemeHttps && uri.Scheme != Uri.UriSchemeHttp))
        {
            return null;
        }

        var host = uri.IdnHost.ToLowerInvariant().Trim('.');
        if (host.Length is 0 or > 253 || !host.Contains('.') || IPAddress.TryParse(host, out _))
        {
            return null;
        }

        return host.All(c => char.IsAsciiLetterOrDigit(c) || c is '.' or '-' or '_') && !host.Contains("..")
            ? host
            : null;
    }
}
