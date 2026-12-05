namespace ServiceLib.Tests.Common;

// Inside the namespace: this scope is searched first, so Should() binds to AwesomeAssertions, not to TUnit's global Should().
using AwesomeAssertions;

/// <summary>A local page is opened only when the program SvoRay started is the one listening on its port.</summary>
public class SvoRayTcpListenersTests
{
    private const int Port = 8765;
    private const int Client = 4242;
    private const int Other = 777;

    private static SvoRayTcpListener On(string address, int pid, int port = Port) => new(IPAddress.Parse(address), port, pid);

    [Test]
    public void IsOwnedBy_TheClientOnBothLoopbacks_ShouldBeTrue()
    {
        SvoRayTcpListeners.IsOwnedBy([On("127.0.0.1", Client), On("::1", Client), On("0.0.0.0", Other, 445)], Port, Client)
            .Should().BeTrue();
    }

    [Test]
    public void IsOwnedBy_TheClientOnOneLoopbackOnly_ShouldBeTrue()
    {
        // The client tries both and is content with one; nobody else is on the other.
        SvoRayTcpListeners.IsOwnedBy([On("127.0.0.1", Client)], Port, Client).Should().BeTrue();
    }

    [Test]
    [Arguments("::1")]
    [Arguments("127.0.0.1")]
    [Arguments("0.0.0.0")]
    [Arguments("::")]
    public void IsOwnedBy_AnotherProgramOnThePort_ShouldBeFalse(string address)
    {
        // A browser asking for localhost may reach the other program instead of the client.
        SvoRayTcpListeners.IsOwnedBy([On("127.0.0.1", Client), On(address, Other)], Port, Client).Should().BeFalse();
    }

    [Test]
    public void IsOwnedBy_OnlyAnotherProgram_ShouldBeFalse()
    {
        SvoRayTcpListeners.IsOwnedBy([On("127.0.0.1", Other)], Port, Client).Should().BeFalse();
        SvoRayTcpListeners.IsOwnedBy([], Port, Client).Should().BeFalse();
    }

    [Test]
    public void IsOwnedBy_TheClientOnAWildcardOnly_ShouldBeFalse()
    {
        // The client listens on loopback; a wildcard socket of its pid is not the captcha page.
        SvoRayTcpListeners.IsOwnedBy([On("0.0.0.0", Client)], Port, Client).Should().BeFalse();
    }

    [Test]
    public void IsOwnedBy_AnotherProgramOnAnotherAddress_ShouldNotMatter()
    {
        // A socket on a LAN address is not reached by http://localhost.
        SvoRayTcpListeners.IsOwnedBy([On("127.0.0.1", Client), On("192.168.1.5", Other)], Port, Client).Should().BeTrue();
    }

    [Test]
    public void Current_ShouldFindThisProcesssOwnListener()
    {
        Skip.Unless(OperatingSystem.IsWindows(), "The table of listeners is read on Windows only.");

        var listener = new TcpListener(IPAddress.Loopback, 0);
        listener.Start();
        try
        {
            var port = ((IPEndPoint)listener.LocalEndpoint).Port;
            var pid = Environment.ProcessId;

            SvoRayTcpListeners.Current().Should().Contain(new SvoRayTcpListener(IPAddress.Loopback, port, pid));
            SvoRayTcpListeners.IsOwnedBy(SvoRayTcpListeners.Current(), port, pid).Should().BeTrue();
            SvoRayTcpListeners.IsOwnedBy(SvoRayTcpListeners.Current(), port, pid + 1).Should().BeFalse();
        }
        finally
        {
            listener.Stop();
        }
    }
}
