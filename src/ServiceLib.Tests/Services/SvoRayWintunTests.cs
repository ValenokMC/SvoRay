namespace ServiceLib.Tests.Services;

using AwesomeAssertions;
using ServiceLib.Services;
using System.Net.NetworkInformation;

public class SvoRayWintunTests
{
    [Test]
    [Arguments("Failed to setup adapter (problem code: 0x1F, ntstatus: 0xC00002F0)")]
    [Arguments("Failed to setup adapter 0xc00002f0")]
    [Arguments("problem code: 0x1f")]
    [Arguments("Timed out waiting for device query")]
    [Arguments("FATAL: create Wintun adapter: timed out")]
    [Arguments("create wintun adapter: 0x1F")]
    [Arguments("configure tun interface: The system cannot find the file specified.")]
    [Arguments("configure tun interface: Не удается найти указанный файл.")]
    [Arguments("configure tun interface: Не удаётся найти указанный файл.")]
    [Arguments("CONFIGURE TUN INTERFACE: 0xC00002F0")]
    public void StuckDriverStopsRestarts(string output)
    {
        var cause = SvoRayCoreExitClassifier.ClassifyExit(output);
        cause.Should().Be(SvoRayCoreExit.WintunStuck);
        var policy = new SvoRayCoreRestartPolicy();
        policy.NextAttempt(DateTime.UtcNow, cause).Should().BeNull();
        policy.Attempts.Should().Be(0);
    }

    [Test]
    [Arguments("Не удается найти указанный файл.")]
    [Arguments("bind: address already in use")]
    [Arguments("The system cannot find the file specified.")]
    [Arguments("create wintun adapter: access denied")]
    [Arguments("Failed to setup adapter: 0x1FF")]
    [Arguments("configure tun interface\nThe system cannot find the file specified")]
    [Arguments("")]
    public void OrdinaryFailuresKeepBackoff(string output)
    {
        var cause = SvoRayCoreExitClassifier.ClassifyExit(output);
        cause.Should().Be(SvoRayCoreExit.Unknown);
        SvoRayCoreExitClassifier.ClassifyExit(null).Should().Be(SvoRayCoreExit.Unknown);
        new SvoRayCoreRestartPolicy().NextAttempt(DateTime.UtcNow, cause).Should().Be(TimeSpan.FromSeconds(2));
    }

    private static readonly WintunServiceStatus Stuck = new(true, true, 31, false);

    [Test]
    public void OnlyStoppedServiceWithError31AndNoOtherUsersCanBeResetOnce()
    {
        SvoRayWintunResetGate.Evaluate(Stuck, false, 0).Should().Be(WintunRecovery.ShowReset);
        foreach (var status in new[] { Stuck with { Exists = false }, Stuck with { IsStopped = false },
            Stuck with { Win32ExitCode = 0 }, Stuck with { IsMarkedForDeletion = true } })
        {
            SvoRayWintunResetGate.Evaluate(status, false, 0).Should().Be(WintunRecovery.NeedReboot);
        }
        SvoRayWintunResetGate.Evaluate(Stuck, true, 0).Should().Be(WintunRecovery.NeedReboot);
        SvoRayWintunResetGate.Evaluate(Stuck, false, 1).Should().Be(WintunRecovery.NeedReboot);
        SvoRayWintunResetGate.Evaluate(Stuck, false, 2).Should().Be(WintunRecovery.NeedReboot);
    }

    [Test]
    public void OnlyOtherActiveWintunAdaptersBlockReset()
    {
        SvoRayWintun.IsOtherActive("other", "a WINTUN device", OperationalStatus.Up).Should().BeTrue();
        SvoRayWintun.IsOtherActive("other", "Wintun", OperationalStatus.Down).Should().BeFalse();
        SvoRayWintun.IsOtherActive("other", "Ethernet", OperationalStatus.Up).Should().BeFalse();
        SvoRayWintun.IsOtherActive("XRAY_TUN", "Wintun", OperationalStatus.Up).Should().BeFalse();
        SvoRayWintun.IsOtherActive("wintunsingbox_tun", "Wintun", OperationalStatus.Up).Should().BeFalse();
    }

    [Test]
    public async Task MissingDevicesSkipRemovalAndAllDelays()
    {
        var host = new Host();
        var tun = new SvoRayWintun(host);
        await tun.RemoveStaleDevices();
        await tun.WaitForRelease();
        host.Events.Should().BeEmpty();
    }

    [Test]
    public async Task RemovalWaitsForDisappearanceThenSettles()
    {
        var host = new Host { PresentUntil = 500 };
        await new SvoRayWintun(host).RemoveStaleDevices();
        host.Events.Should().Equal("remove", "250", "250", "1000");
        host.Logs.Should().Contain(x => x.Contains("exit code 0"));
    }

    [Test]
    public async Task TimeoutWarnsAndReturns()
    {
        var host = new Host { PresentUntil = int.MaxValue, ExitCode = null };
        await new SvoRayWintun(host).RemoveStaleDevices();
        host.Elapsed.Should().Be(5000);
        host.Logs.Should().Contain(x => x.Contains("timeout"));
        host.Logs.Should().Contain(x => x.Contains("Warning"));
    }

    [Test]
    public async Task RegistryOnlyDeviceSkipsReleaseWaitButStillGetsCleanedUp()
    {
        var host = new Host { RegistryUntil = 250 };
        var tun = new SvoRayWintun(host);
        await tun.WaitForRelease();
        host.PresenceChecks.Should().Be(2);
        host.Events.Should().BeEmpty();

        await tun.RemoveStaleDevices();
        host.Events.Should().Equal("remove", "250", "1000");
    }

    [Test]
    [Arguments(300, 300)]
    [Arguments(5000, 1500)]
    public async Task CleanSwitchOnlyPolls(int duration, int expected)
    {
        var host = new Host { PresentUntil = duration };
        await new SvoRayWintun(host).WaitForRelease();
        host.Elapsed.Should().Be(expected);
        host.Events.Should().OnlyContain(x => x == "150");
    }

    [Test]
    public async Task ResetRechecksBeforeDeletingAndCleansOnlyOnSuccess()
    {
        var host = new Host { PresentUntil = 250 };
        var tun = new SvoRayWintun(host);
        tun.Diagnose(0).Should().Be(WintunRecovery.ShowReset);
        host.OtherActive = true;
        (await tun.ResetWintunService(0)).Should().BeFalse();
        host.Events.Should().BeEmpty();
        host.OtherActive = false;
        (await tun.ResetWintunService(0)).Should().BeTrue();
        (await tun.ResetWintunService(1)).Should().BeFalse();
        host.Events.Should().Equal("delete", "remove", "250", "1000");
    }

    [Test]
    public async Task IncompleteDiagnosticsNeverAllowDeletion()
    {
        var host = new Host { CannotEnumerate = true };
        var tun = new SvoRayWintun(host);
        tun.Diagnose(0).Should().Be(WintunRecovery.NeedReboot);
        (await tun.ResetWintunService(0)).Should().BeFalse();
        host.Events.Should().BeEmpty();
    }

    [Test]
    public async Task AlreadyMarkedServiceDoesNotTriggerCleanup()
    {
        var host = new Host { DeleteError = 1072, PresentUntil = 250 };
        (await new SvoRayWintun(host).ResetWintunService(0)).Should().BeFalse();
        host.Events.Should().Equal("delete");
        host.Logs.Should().Contain(x => x.Contains("1072"));
    }

    [Test]
    public void MarkerSurvivesUntilCleanStop()
    {
        var folder = Directory.CreateTempSubdirectory();
        try
        {
            string PathForTest() => Path.Combine(folder.FullName, "wintun.running");
            var marker = new SvoRayTunMarker(PathForTest);
            marker.Exists.Should().BeFalse();
            marker.Set(true);
            var next = new SvoRayTunMarker(PathForTest);
            next.Exists.Should().BeTrue();
            next.Set(true);
            next.Set(false);
            marker.Exists.Should().BeFalse();
        }
        finally
        {
            folder.Delete(true);
        }
    }

    private sealed class Host : ISvoRayWintunHost
    {
        public int PresentUntil;
        public int? RegistryUntil;
        public int PresenceChecks;
        public int Elapsed;
        public int? ExitCode = 0;
        public int DeleteError;
        public bool OtherActive;
        public bool CannotEnumerate;
        public List<string> Events = [];
        public List<string> Logs = [];
        private string? _device;

        public bool DeviceExists(string id) => (_device ??= id) == id && Elapsed < (RegistryUntil ?? PresentUntil);

        public bool IsDevicePresent(string deviceId)
        {
            PresenceChecks++;
            return (_device ??= deviceId) == deviceId && Elapsed < PresentUntil;
        }

        public Task<int?> RemoveDevice(string id)
        {
            Events.Add("remove");
            return Task.FromResult(ExitCode);
        }

        public Task Delay(int milliseconds)
        {
            Events.Add(milliseconds.ToString());
            Elapsed += milliseconds;
            return Task.CompletedTask;
        }

        public WintunServiceStatus QueryService() => Stuck;
        public bool HasOtherActiveAdapters() => CannotEnumerate ? throw new InvalidOperationException() : OtherActive;
        public int DeleteStoppedService()
        {
            Events.Add("delete");
            return DeleteError;
        }
        public void Log(string message) => Logs.Add(message);
        public void Warn(string message) => Logs.Add("Warning: " + message);
    }
}
