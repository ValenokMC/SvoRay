using ServiceLib.Tests.CoreConfig;

namespace ServiceLib.Tests.Handler;

// Inside the namespace: this scope is searched first, so Should() binds to AwesomeAssertions, not to TUnit's global Should().
using AwesomeAssertions;

/// <summary>
/// A subscription's server list is replaced only by an answer that really holds servers, and the
/// refreshes that bring none are counted so the user is told.
/// </summary>
[NotInParallel(CoreConfigTestFactory.AppManagerConfigKey)]
public class SubscriptionSafeReplaceTests
{
    private static string Links(int count, string prefix)
    {
        return string.Join("\n", Enumerable.Range(0, count).Select(i =>
            $"vless://00000000-0000-0000-0000-{i:D12}@{prefix}{i}.example.com:443?type=tcp&security=none#{prefix}{i}"));
    }

    private static async Task<(Config Config, string SubId)> SubscriptionWithAsync(int servers)
    {
        var config = CoreConfigTestFactory.CreateConfig();
        CoreConfigTestFactory.BindAppManagerConfig(config);
        SQLiteHelper.Instance.CreateTable<SubItem>();
        SQLiteHelper.Instance.CreateTable<ProfileItem>();
        var subId = $"sub-{Guid.NewGuid():N}";
        await SQLiteHelper.Instance.ReplaceAsync(new SubItem { Id = subId, Remarks = "sub", Url = "http://127.0.0.1/sub" });
        (await ConfigHandler.AddBatchServers(config, Links(servers, "old"), subId, true)).Should().Be(servers);
        return (config, subId);
    }

    private static async Task<List<string>> RemarksAsync(string subId)
    {
        return (await AppManager.Instance.ProfileItems(subId) ?? []).Select(t => t.Remarks).Order().ToList();
    }

    [Test]
    [Arguments("<html><body>Service unavailable</body></html>")]
    [Arguments("expired")]
    [Arguments("dmxlc3M6Ly8wMDAwMDAwMC0wMDAwLTAwMDAtMDAwMA")] // truncated base64
    public async Task BadAnswer_KeepsTheExistingList(string answer)
    {
        var (config, subId) = await SubscriptionWithAsync(3);
        var before = await RemarksAsync(subId);

        var ret = await ConfigHandler.AddBatchServers(config, answer, subId, true);

        ret.Should().BeLessThanOrEqualTo(0);
        (await RemarksAsync(subId)).Should().Equal(before);
    }

    [Test]
    public async Task EmptyAnswer_KeepsTheExistingList()
    {
        var (config, subId) = await SubscriptionWithAsync(3);

        var ret = await ConfigHandler.AddBatchServers(config, "", subId, true);

        ret.Should().BeLessThanOrEqualTo(0);
        (await RemarksAsync(subId)).Should().HaveCount(3);
    }

    [Test]
    public async Task MuchSmallerList_IsNotTaken()
    {
        var (config, subId) = await SubscriptionWithAsync(30);

        var ret = await ConfigHandler.AddBatchServers(config, Links(3, "new"), subId, true);

        ret.Should().Be(ConfigHandler.RejectedTooSmall);
        var remarks = await RemarksAsync(subId);
        remarks.Should().HaveCount(30);
        remarks.Should().OnlyContain(r => r.StartsWith("old"));
    }

    [Test]
    public async Task ValidAnswer_ReplacesTheList()
    {
        var (config, subId) = await SubscriptionWithAsync(5);

        var ret = await ConfigHandler.AddBatchServers(config, Links(4, "new"), subId, true);

        ret.Should().Be(4);
        var remarks = await RemarksAsync(subId);
        remarks.Should().HaveCount(4);
        remarks.Should().OnlyContain(r => r.StartsWith("new"));
    }

    [Test]
    public async Task ShortOldList_MayShrinkFreely()
    {
        var (config, subId) = await SubscriptionWithAsync(5);

        var ret = await ConfigHandler.AddBatchServers(config, Links(1, "new"), subId, true);

        ret.Should().Be(1);
        (await RemarksAsync(subId)).Should().Equal("new0");
    }

    [Test]
    public async Task FailureCounter_NotifiesOnTheThirdAndResetsOnSuccess()
    {
        var (_, subId) = await SubscriptionWithAsync(1);

        var counts = new List<int>();
        for (var i = 0; i < 3; i++)
        {
            counts.Add((await SvoRaySubscriptionRefresh.MarkFailedAsync(subId))!.FailedRefreshCount);
        }

        counts.Should().Equal(1, 2, 3);
        counts.Select(SvoRaySubscriptionRefresh.ShouldNotify).Should().Equal(false, false, true);

        await SvoRaySubscriptionRefresh.MarkSucceededAsync(subId, 5000);
        (await AppManager.Instance.GetSubItem(subId))!.FailedRefreshCount.Should().Be(0);
        (await SvoRaySubscriptionRefresh.MarkFailedAsync(subId))!.FailedRefreshCount.Should().Be(1);
    }

    [Test]
    public async Task NotUpdatingMessage_NamesTheSubscription()
    {
        var sub = new SubItem { Remarks = "My sub", LastSuccessTime = 1_700_000_000 };

        SvoRaySubscriptionRefresh.NotUpdatingMessage(sub).Should().Contain("My sub");
        SvoRaySubscriptionRefresh.NotUpdatingMessage(new SubItem { Remarks = "My sub" }).Should().Contain("My sub");
        await Task.CompletedTask;
    }
}
