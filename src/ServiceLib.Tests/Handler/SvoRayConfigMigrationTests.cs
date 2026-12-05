using ServiceLib.Handler;

namespace ServiceLib.Tests.Handler;

// Inside the namespace: this scope is searched first, so Should() binds to AwesomeAssertions, not to TUnit's global Should().
using AwesomeAssertions;

[NotInParallel(nameof(SvoRayConfigMigrationTests))]
public class SvoRayConfigMigrationTests
{
    [Test]
    public void MigrateSvoRayItem_ShouldSwitchAnOlderConfigToTunOnce()
    {
        // A 0.4.x config: the user was on the system proxy, and the flag did not exist yet.
        var config = JsonUtils.Deserialize<Config>("""
            { "GuiItem": {}, "SvoRayItem": { "Mode": 1 } }
            """)!;
        config.SvoRayItem.Mode.Should().Be(ESvoRayMode.Proxy);

        ConfigHandler.MigrateSvoRayItem(config);

        config.SvoRayItem.Mode.Should().Be(ESvoRayMode.Tun);
        config.SvoRayItem.TunDefaultMigrated.Should().BeTrue();
    }

    [Test]
    public void MigrateSvoRayItem_ShouldKeepProxyChosenAfterTheMigration()
    {
        var config = new Config
        {
            GuiItem = new(),
            SvoRayItem = new() { Mode = ESvoRayMode.Proxy, TunDefaultMigrated = true },
        };

        ConfigHandler.MigrateSvoRayItem(config);

        config.SvoRayItem.Mode.Should().Be(ESvoRayMode.Proxy);
    }

    [Test]
    public void MigrateSvoRayItem_ShouldMoveHysteriaOffTheOldBrutalDefaultOnce()
    {
        // A 0.6.4 config: v2rayN's 100/100 default, which forced Brutal at 100 Mbps.
        var config = new Config
        {
            GuiItem = new(),
            HysteriaItem = new() { UpMbps = 100, DownMbps = 100 },
            SvoRayItem = new(),
        };

        ConfigHandler.MigrateSvoRayItem(config);

        config.HysteriaItem.UpMbps.Should().Be(0);
        config.HysteriaItem.DownMbps.Should().Be(0);
        config.SvoRayItem.HysteriaBbrMigrated.Should().BeTrue();

        // Set back to 100/100 by the user after the migration: kept on the next start.
        config.HysteriaItem.UpMbps = 100;
        config.HysteriaItem.DownMbps = 100;
        ConfigHandler.MigrateSvoRayItem(config);
        config.HysteriaItem.UpMbps.Should().Be(100);
    }

    [Test]
    public void MigrateSvoRayItem_ShouldKeepAHysteriaSpeedTheUserTyped()
    {
        var config = new Config
        {
            GuiItem = new(),
            HysteriaItem = new() { UpMbps = 50, DownMbps = 500 },
            SvoRayItem = new(),
        };

        ConfigHandler.MigrateSvoRayItem(config);

        config.HysteriaItem.UpMbps.Should().Be(50);
        config.HysteriaItem.DownMbps.Should().Be(500);
    }

    [Test]
    public void MigrateSvoRayItem_ShouldFillAnEmptyFingerprintOnce()
    {
        var config = new Config { GuiItem = new(), CoreBasicItem = new() { DefFingerprint = string.Empty }, SvoRayItem = new() };

        ConfigHandler.MigrateSvoRayItem(config);

        config.CoreBasicItem.DefFingerprint.Should().Be("chrome");
        config.SvoRayItem.DefFingerprintMigrated.Should().BeTrue();

        // Cleared again by the user afterwards: kept empty on the next start.
        config.CoreBasicItem.DefFingerprint = string.Empty;
        ConfigHandler.MigrateSvoRayItem(config);
        config.CoreBasicItem.DefFingerprint.Should().BeEmpty();
    }

    [Test]
    public void MigrateSvoRayItem_ShouldFillAMissingFingerprint()
    {
        var config = new Config { GuiItem = new(), CoreBasicItem = new(), SvoRayItem = new() };

        ConfigHandler.MigrateSvoRayItem(config);

        config.CoreBasicItem.DefFingerprint.Should().Be("chrome");
    }

    [Test]
    [Arguments("firefox")]
    [Arguments("random")]
    public void MigrateSvoRayItem_ShouldNeverOverwriteAChosenFingerprint(string chosen)
    {
        var config = new Config { GuiItem = new(), CoreBasicItem = new() { DefFingerprint = chosen }, SvoRayItem = new() };

        ConfigHandler.MigrateSvoRayItem(config);

        config.CoreBasicItem.DefFingerprint.Should().Be(chosen);
        config.SvoRayItem.DefFingerprintMigrated.Should().BeTrue();
    }
}
