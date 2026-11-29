using ServiceLib.Tests.CoreConfig;

namespace ServiceLib.Tests.Handler;

// Inside the namespace: this scope is searched first, so Should() binds to AwesomeAssertions, not to TUnit's global Should().
using AwesomeAssertions;

/// <summary>
/// The time of the last download that brought servers (<see cref="SubItem.LastSuccessTime"/>),
/// stamped by SubscriptionHandler.UpdateProcess through <see cref="SvoRaySubscriptionRefresh"/>
/// and shown on the Subscriptions page. It must survive the whole-row saves of the editor and of
/// the automatic update, which work on copies read before the stamp.
/// </summary>
[NotInParallel(nameof(SvoRaySubscriptionRefreshTests))]
public class SvoRaySubscriptionRefreshTests
{
    private static async Task<SubItem> CreateSubscriptionAsync()
    {
        SQLiteHelper.Instance.CreateTable<SubItem>();
        var sub = new SubItem
        {
            Id = $"sub-{Guid.NewGuid():N}",
            Remarks = "sub",
            Url = "https://example.com/sub",
            UpdateTime = 1000,
            UsageInfo = "upload=1; download=2; total=3; expire=0",
        };
        await SQLiteHelper.Instance.ReplaceAsync(sub);
        return sub;
    }

    [Test]
    public async Task MarkSucceeded_ShouldStampOnlyTheDisplayTime()
    {
        var sub = await CreateSubscriptionAsync();

        await SvoRaySubscriptionRefresh.MarkSucceededAsync(sub.Id, 5000);

        var stored = await AppManager.Instance.GetSubItem(sub.Id);
        stored!.LastSuccessTime.Should().Be(5000);
        stored.UpdateTime.Should().Be(1000, "the scheduler's time is left to the scheduler");
        stored.UsageInfo.Should().Be(sub.UsageInfo);
    }

    [Test]
    public async Task MarkSucceeded_ShouldIgnoreAMissingSubscription()
    {
        SQLiteHelper.Instance.CreateTable<SubItem>();

        await SvoRaySubscriptionRefresh.MarkSucceededAsync($"missing-{Guid.NewGuid():N}", 5000);
        await SvoRaySubscriptionRefresh.MarkSucceededAsync(null, 5000);
    }

    [Test]
    public async Task Stamp_ShouldSurviveASaveOfAnOlderCopy()
    {
        var sub = await CreateSubscriptionAsync();
        // Read before the download, as the editor and the automatic update hold theirs.
        var copy = JsonUtils.DeepCopy((await AppManager.Instance.GetSubItem(sub.Id))!);

        await SvoRaySubscriptionRefresh.MarkSucceededAsync(sub.Id, 5000);
        copy.Remarks = "renamed";
        copy.UpdateTime = 6000;
        await ConfigHandler.AddSubItem(CoreConfigTestFactory.CreateConfig(), copy);

        var stored = await AppManager.Instance.GetSubItem(sub.Id);
        stored!.Remarks.Should().Be("renamed");
        stored.UpdateTime.Should().Be(6000);
        stored.LastSuccessTime.Should().Be(5000);
    }
}
