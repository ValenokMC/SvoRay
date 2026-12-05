namespace ServiceLib.Manager;

public class PacManager
{
    private const string Tag = "PacManager";
    private CancellationTokenSource? _cts;
    private int _pacPort;
    private TcpListener? _tcpListener;
    private byte[] _writeContent = [];

    private static readonly byte[] ForbiddenResponse =
        Encoding.ASCII.GetBytes("HTTP/1.0 403 Forbidden\r\nConnection:close\r\nContent-Length:0\r\n\r\n");

    public async Task StartAsync(int httpPort, int pacPort)
    {
        var content = await InitText(httpPort);
        _writeContent = content;

        if (_tcpListener is not null && _pacPort == pacPort)
        {
            return;
        }

        Stop();
        var cts = new CancellationTokenSource();
        // SvoRay: the PAC file is for this computer's own proxy settings, so loopback only, also
        // with access from the local network on: the file names 127.0.0.1 as the proxy, which on
        // another device is that device itself.
        var listener = new TcpListener(IPAddress.Loopback, pacPort);
        listener.Start();

        _cts = cts;
        _pacPort = pacPort;
        _tcpListener = listener;
        _ = ListenLoopAsync(listener, cts.Token);
    }

    private async Task<byte[]> InitText(int httpPort)
    {
        var customSystemProxyPacPath = AppManager.Instance.Config.SystemProxyItem.CustomSystemProxyPacPath;
        // SvoRay: a path a restored backup can set; a share or device path is not opened.
        var fileName = SvoRayPaths.IsLocalPath(customSystemProxyPacPath) && File.Exists(customSystemProxyPacPath)
            ? customSystemProxyPacPath
            : Path.Combine(Utils.GetConfigPath(), "pac.txt");

        // TODO: temporarily notify which script is being used
        NoticeManager.Instance.SendMessage(fileName);

        if (!File.Exists(fileName))
        {
            var pac = EmbedUtils.GetEmbedText(Global.PacFileName);
            await File.AppendAllTextAsync(fileName, pac);
        }

        var pacText = await File.ReadAllTextAsync(fileName);
        pacText = pacText.Replace("__PROXY__", $"PROXY 127.0.0.1:{httpPort};DIRECT;");

        var sb = new StringBuilder();
        sb.AppendLine("HTTP/1.0 200 OK");
        sb.AppendLine("Content-type:application/x-ns-proxy-autoconfig");
        sb.AppendLine("Connection:close");
        sb.AppendLine("Content-Length:" + Encoding.UTF8.GetByteCount(pacText));
        sb.AppendLine();
        sb.Append(pacText);
        return Encoding.UTF8.GetBytes(sb.ToString());
    }

    /// <summary>SvoRay: how long one client may take to send its request and read the answer.</summary>
    internal static readonly TimeSpan ClientTimeout = TimeSpan.FromSeconds(5);

    /// <summary>SvoRay: requests served at once; more wait in the listen backlog.</summary>
    internal const int MaxClients = 16;

    private Task ListenLoopAsync(TcpListener listener, CancellationToken token)
    {
        return ListenLoopAsync(listener, () => _writeContent, ClientTimeout, token);
    }

    /// <summary>
    /// SvoRay: accepts the clients of <paramref name="listener"/> and answers each on its own, with
    /// <paramref name="timeout"/> for the whole exchange, so a client that connects and sends
    /// nothing (or never reads) holds one slot for a few seconds instead of the whole server.
    /// </summary>
    internal static async Task ListenLoopAsync(TcpListener listener, Func<byte[]> content, TimeSpan timeout, CancellationToken token)
    {
        var slots = new SemaphoreSlim(MaxClients);
        try
        {
            while (!token.IsCancellationRequested)
            {
                await slots.WaitAsync(token).ConfigureAwait(false);
                TcpClient client;
                try
                {
                    client = await listener.AcceptTcpClientAsync(token).ConfigureAwait(false);
                }
                catch
                {
                    slots.Release();
                    throw;
                }
                _ = ServeAsync(client, content(), timeout, slots, token);
            }
        }
        catch (OperationCanceledException) when (token.IsCancellationRequested)
        {
        }
        catch (Exception ex)
        {
            Logging.SaveLog(Tag, ex);
        }
        finally
        {
            listener.Stop();
        }
    }

    private static async Task ServeAsync(TcpClient client, byte[] content, TimeSpan timeout, SemaphoreSlim slots, CancellationToken token)
    {
        try
        {
            using (client)
            {
                await ServeClientAsync(client.GetStream(), content, timeout, token).ConfigureAwait(false);
            }
        }
        catch (Exception ex) when (ex is IOException or SocketException or OperationCanceledException or ObjectDisposedException)
        {
            // A client that hung up, or ran out of time: nothing to answer.
        }
        finally
        {
            slots.Release();
        }
    }

    /// <summary>SvoRay: reads one request from <paramref name="stream"/> and writes the answer, within <paramref name="timeout"/>.</summary>
    internal static async Task ServeClientAsync(Stream stream, byte[] content, TimeSpan timeout, CancellationToken token)
    {
        using var cts = CancellationTokenSource.CreateLinkedTokenSource(token);
        cts.CancelAfter(timeout);
        var buffer = new byte[1024];
        var read = await stream.ReadAsync(buffer, cts.Token).ConfigureAwait(false);
        // SvoRay: a request naming another host is a web page reaching in, see SvoRayCoreApi.
        var answer = SvoRayCoreApi.HasLoopbackHost(Encoding.ASCII.GetString(buffer, 0, read))
            ? content
            : ForbiddenResponse;
        await stream.WriteAsync(answer, cts.Token).ConfigureAwait(false);
        await stream.FlushAsync(cts.Token).ConfigureAwait(false);
    }

    public void Stop()
    {
        _cts?.Cancel();
        _tcpListener?.Stop();
        _cts?.Dispose();
        _cts = null;
        _pacPort = 0;
        _tcpListener = null;
    }
}
