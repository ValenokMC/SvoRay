using ServiceLib.Tests.CoreConfig;

namespace ServiceLib.Tests.Manager;

// Inside the namespace: this scope is searched first, so Should() binds to AwesomeAssertions, not to TUnit's global Should().
using AwesomeAssertions;

/// <summary>
/// A server switch inside a running sing-box ("Auto (fastest)" moving on, a pick in the list)
/// goes through the core's Clash API, which now answers only with SvoRay's secret. The call must
/// carry it, and a refusal must read as a failed switch so the caller restarts the core instead.
/// </summary>
[NotInParallel(CoreConfigTestFactory.AppManagerConfigKey)]
public class SvoRayServerSwitchApiTests
{
    private sealed record Request(string Line, Dictionary<string, string> Headers, string Body);

    /// <summary>Answers one request on the Clash API's port with <paramref name="status"/>.</summary>
    private static async Task<Request> ServeOnceAsync(TcpListener listener, int status, CancellationToken token)
    {
        using var client = await listener.AcceptTcpClientAsync(token);
        await using var stream = client.GetStream();
        using var reader = new StreamReader(stream, Encoding.ASCII, leaveOpen: true);
        var line = await reader.ReadLineAsync(token) ?? "";
        var headers = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        while (await reader.ReadLineAsync(token) is { Length: > 0 } header)
        {
            var colon = header.IndexOf(':');
            headers[header[..colon]] = header[(colon + 1)..].Trim();
        }
        var length = headers.TryGetValue("Content-Length", out var text) ? int.Parse(text) : 0;
        var body = new char[length];
        var read = 0;
        while (read < length)
        {
            var n = await reader.ReadAsync(body.AsMemory(read), token);
            if (n == 0)
            {
                break;
            }
            read += n;
        }
        var response = $"HTTP/1.1 {status} {(status < 300 ? "OK" : "Unauthorized")}\r\nContent-Length: 0\r\nConnection: close\r\n\r\n";
        await stream.WriteAsync(Encoding.ASCII.GetBytes(response), token);
        await stream.FlushAsync(token);
        // Close gently: shut the sending side and wait for the client to close its own. Disposing
        // at once can reset the connection before the client has read the answer, which then
        // reads as a failed switch (seen once in CI).
        client.Client.Shutdown(SocketShutdown.Send);
        try
        {
            using var drain = CancellationTokenSource.CreateLinkedTokenSource(token);
            drain.CancelAfter(TimeSpan.FromSeconds(5));
            var rest = new byte[256];
            while (await stream.ReadAsync(rest, drain.Token) > 0)
            {
            }
        }
        catch (Exception ex) when (ex is IOException or OperationCanceledException)
        {
            // The client went away or kept the connection: the answer was sent either way.
        }
        return new Request(line, headers, new string(body, 0, read));
    }

    [Test]
    [Arguments(204, true)]
    [Arguments(401, false)]
    public async Task SelectProxy_ShouldSendTheSecretAndReportWhatTheCoreSaid(int status, bool expected)
    {
        var config = CoreConfigTestFactory.CreateConfig(ECoreType.sing_box);
        config.TunModeItem.EnableTun = false;
        CoreConfigTestFactory.BindAppManagerConfig(config);
        var listener = new TcpListener(IPAddress.Loopback, AppManager.Instance.StatePort2);
        listener.Start();
        using var stop = new CancellationTokenSource(TimeSpan.FromSeconds(30));
        try
        {
            var served = ServeOnceAsync(listener, status, stop.Token);

            var selected = await ClashApiManager.Instance.TrySelectProxyAsync(Global.ProxyTag, "node-2", 10000);

            var request = await served;
            selected.Should().Be(expected);
            request.Line.Should().StartWith($"PUT /proxies/{Global.ProxyTag} ");
            request.Headers["Authorization"].Should().Be($"Bearer {SvoRayCoreApi.Secret}");
            JsonNode.Parse(request.Body)!["name"]!.GetValue<string>().Should().Be("node-2");
        }
        finally
        {
            listener.Stop();
        }
    }
}
