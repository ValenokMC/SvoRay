namespace ServiceLib.Tests.Manager;

// Inside the namespace: this scope is searched first, so Should() binds to AwesomeAssertions, not to TUnit's global Should().
using AwesomeAssertions;

/// <summary>
/// The PAC server answers every client on its own and within a time limit: a program that connects
/// and sends nothing cannot keep the system proxy's PAC file from other programs.
/// </summary>
public class PacManagerTests
{
    private static readonly byte[] Pac = Encoding.ASCII.GetBytes("HTTP/1.0 200 OK\r\nContent-Length:2\r\n\r\nok");

    [Test]
    public async Task ServeClient_SilentClient_ShouldGiveUpAfterTheTimeout()
    {
        await using var stream = new DuplexStream(null, Stream.Null);
        var watch = Stopwatch.StartNew();

        var serve = () => PacManager.ServeClientAsync(stream, Pac, TimeSpan.FromMilliseconds(200), CancellationToken.None);

        await serve.Should().ThrowAsync<OperationCanceledException>();
        watch.Elapsed.Should().BeLessThan(TimeSpan.FromSeconds(10));
    }

    [Test]
    public async Task ServeClient_LoopbackHost_ShouldGetThePac()
    {
        var output = new MemoryStream();
        await using var stream = new DuplexStream(new MemoryStream(Encoding.ASCII.GetBytes("GET / HTTP/1.1\r\nHost: 127.0.0.1:10810\r\n\r\n")), output);

        await PacManager.ServeClientAsync(stream, Pac, TimeSpan.FromSeconds(5), CancellationToken.None);

        output.ToArray().Should().Equal(Pac);
    }

    [Test]
    public async Task ServeClient_ForeignHost_ShouldBeRefused()
    {
        var output = new MemoryStream();
        await using var stream = new DuplexStream(new MemoryStream(Encoding.ASCII.GetBytes("GET / HTTP/1.1\r\nHost: rebind.example:10810\r\n\r\n")), output);

        await PacManager.ServeClientAsync(stream, Pac, TimeSpan.FromSeconds(5), CancellationToken.None);

        Encoding.ASCII.GetString(output.ToArray()).Should().StartWith("HTTP/1.0 403");
    }

    [Test]
    public async Task ListenLoop_SilentClient_ShouldNotHoldUpTheNext()
    {
        var listener = new TcpListener(IPAddress.Loopback, 0);
        listener.Start();
        var port = ((IPEndPoint)listener.LocalEndpoint).Port;
        using var cts = new CancellationTokenSource();
        var loop = PacManager.ListenLoopAsync(listener, () => Pac, TimeSpan.FromSeconds(30), cts.Token);
        try
        {
            using var silent = new TcpClient();
            await silent.ConnectAsync(IPAddress.Loopback, port);

            using var asking = new TcpClient();
            await asking.ConnectAsync(IPAddress.Loopback, port);
            var stream = asking.GetStream();
            await stream.WriteAsync(Encoding.ASCII.GetBytes("GET / HTTP/1.1\r\nHost: localhost\r\n\r\n"));

            using var wait = new CancellationTokenSource(TimeSpan.FromSeconds(10));
            var answer = new MemoryStream();
            await stream.CopyToAsync(answer, wait.Token);

            answer.ToArray().Should().Equal(Pac, "the silent client has 30 s left and must not block this one");
        }
        finally
        {
            cts.Cancel();
            await loop;
        }
    }

    [Test]
    public async Task ListenLoop_SilentClient_ShouldBeDisconnectedAfterTheTimeout()
    {
        var listener = new TcpListener(IPAddress.Loopback, 0);
        listener.Start();
        var port = ((IPEndPoint)listener.LocalEndpoint).Port;
        using var cts = new CancellationTokenSource();
        var loop = PacManager.ListenLoopAsync(listener, () => Pac, TimeSpan.FromMilliseconds(200), cts.Token);
        try
        {
            using var silent = new TcpClient();
            await silent.ConnectAsync(IPAddress.Loopback, port);

            using var wait = new CancellationTokenSource(TimeSpan.FromSeconds(10));
            var read = await silent.GetStream().ReadAsync(new byte[16], wait.Token);

            read.Should().Be(0, "the server closes a client that sent nothing in time");
        }
        finally
        {
            cts.Cancel();
            await loop;
        }
    }

    /// <summary>A stream that reads from one stream (or waits for ever without one) and writes to another.</summary>
    private sealed class DuplexStream(Stream? input, Stream output) : Stream
    {
        public override bool CanRead => true;
        public override bool CanSeek => false;
        public override bool CanWrite => true;
        public override long Length => throw new NotSupportedException();
        public override long Position { get => throw new NotSupportedException(); set => throw new NotSupportedException(); }

        public override void Flush() => output.Flush();

        public override Task FlushAsync(CancellationToken cancellationToken) => output.FlushAsync(cancellationToken);

        public override int Read(byte[] buffer, int offset, int count) => input?.Read(buffer, offset, count) ?? throw new NotSupportedException();

        public override async ValueTask<int> ReadAsync(Memory<byte> buffer, CancellationToken cancellationToken = default)
        {
            if (input is null)
            {
                await Task.Delay(Timeout.Infinite, cancellationToken);
            }
            return await input!.ReadAsync(buffer, cancellationToken);
        }

        public override void Write(byte[] buffer, int offset, int count) => output.Write(buffer, offset, count);

        public override ValueTask WriteAsync(ReadOnlyMemory<byte> buffer, CancellationToken cancellationToken = default)
            => output.WriteAsync(buffer, cancellationToken);

        public override long Seek(long offset, SeekOrigin origin) => throw new NotSupportedException();

        public override void SetLength(long value) => throw new NotSupportedException();
    }
}
