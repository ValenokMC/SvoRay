using System.Net.Http.Headers;
using System.Net.Mime;

namespace ServiceLib.Manager;

/// <summary>
/// The control APIs of the cores (sing-box's Clash API on <see cref="AppManager.StatePort2"/>)
/// listen on loopback only and ask for <see cref="Secret"/>, a random value made when SvoRay
/// starts and written into every config it builds: another program or a web page cannot switch
/// the core's outbound or read its connections without it. One value for the whole run, so a
/// reload, the pre-socks core and SvoRay's own calls all agree; it is never stored.
/// SvoRay's own calls go through <see cref="Http"/>, which sends the secret only to loopback.
/// </summary>
public sealed class SvoRayCoreApi
{
    private static readonly Lazy<SvoRayCoreApi> _instance = new(() => new());

    public static SvoRayCoreApi Http => _instance.Value;

    public static string Secret { get; } = Convert.ToHexString(RandomNumberGenerator.GetBytes(32)).ToLowerInvariant();

    private readonly HttpClient _client = new(new SocketsHttpHandler { UseCookies = false, UseProxy = false });

    private SvoRayCoreApi()
    {
    }

    /// <summary>Puts the secret on a request to a loopback address, and on nothing else.</summary>
    public static void Authorize(HttpRequestMessage request)
    {
        if (request.RequestUri is { IsLoopback: true })
        {
            request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", Secret);
        }
    }

    /// <summary>
    /// Whether an HTTP request SvoRay serves on loopback (the PAC file) names a loopback host. A web
    /// page that points its own domain at 127.0.0.1 (DNS rebinding) sends that domain as Host, and
    /// is refused. A request without Host (HTTP/1.0) is not from a browser and passes.
    /// </summary>
    public static bool HasLoopbackHost(string requestHead)
    {
        foreach (var line in requestHead.Split('\n').Skip(1))
        {
            var text = line.TrimEnd('\r');
            if (text.Length == 0)
            {
                break;
            }
            if (!text.StartsWith("Host:", StringComparison.OrdinalIgnoreCase))
            {
                continue;
            }
            var host = text["Host:".Length..].Trim();
            if (host.StartsWith('['))
            {
                var end = host.IndexOf(']');
                host = end > 0 ? host[1..end] : host;
            }
            else if (host.LastIndexOf(':') is var colon and > 0)
            {
                host = host[..colon];
            }
            return host.Equals("localhost", StringComparison.OrdinalIgnoreCase)
                   || (IPAddress.TryParse(host, out var ip) && IPAddress.IsLoopback(ip));
        }
        return true;
    }

    public async Task<string?> TryGetAsync(string url)
    {
        try
        {
            using var response = await SendAsync(HttpMethod.Get, url, null, default);
            return await response.Content.ReadAsStringAsync();
        }
        catch
        {
            return null;
        }
    }

    public async Task PutAsync(string url, Dictionary<string, string> body)
    {
        using var _ = await SendAsync(HttpMethod.Put, url, body, default);
    }

    /// <summary>PUTs <paramref name="body"/> as JSON; true only for a success status within the timeout.</summary>
    public async Task<bool> TryPutAsync(string url, Dictionary<string, string> body, TimeSpan timeout)
    {
        try
        {
            using var cts = new CancellationTokenSource(timeout);
            using var response = await SendAsync(HttpMethod.Put, url, body, cts.Token);
            return response.IsSuccessStatusCode;
        }
        catch
        {
            return false;
        }
    }

    public async Task PatchAsync(string url, Dictionary<string, string> body)
    {
        using var _ = await SendAsync(HttpMethod.Patch, url, body, default);
    }

    public async Task DeleteAsync(string url)
    {
        using var _ = await SendAsync(HttpMethod.Delete, url, null, default);
    }

    private async Task<HttpResponseMessage> SendAsync(HttpMethod method, string url, Dictionary<string, string>? body, CancellationToken token)
    {
        using var request = new HttpRequestMessage(method, url);
        if (body != null)
        {
            request.Content = new StringContent(JsonUtils.Serialize(body), Encoding.UTF8, MediaTypeNames.Application.Json);
        }
        Authorize(request);
        return await _client.SendAsync(request, token);
    }
}
