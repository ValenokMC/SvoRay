namespace ServiceLib.Tests.Common;

// Inside the namespace: this scope is searched first, so Should() binds to AwesomeAssertions, not to TUnit's global Should().
using AwesomeAssertions;

public class SvoRayNoticeTests
{
    [Test]
    [Arguments("Kill Switch is on", false, ESvoRayNoticeKind.Success)]
    [Arguments("Removed.", false, ESvoRayNoticeKind.Success)]
    [Arguments("Applying routing…", false, ESvoRayNoticeKind.Info)]
    [Arguments("Downloading the rules... ", false, ESvoRayNoticeKind.Info)]
    [Arguments("Applying routing…", true, ESvoRayNoticeKind.Error)]
    [Arguments("Could not download the subscription", true, ESvoRayNoticeKind.Error)]
    [Arguments(null, false, ESvoRayNoticeKind.Success)]
    public void KindOf_ReadsTheErrorFlagAndTheEllipsis(string? message, bool isError, ESvoRayNoticeKind expected)
    {
        SvoRayNotice.KindOf(message, isError).Should().Be(expected);
    }

    [Test]
    public void KindOfV2rayN_KnownFailuresAreErrors()
    {
        SvoRayNotice.KindOfV2rayN(ResUI.OperationFailed).Should().Be(ESvoRayNoticeKind.Error);
        SvoRayNotice.KindOfV2rayN(ResUI.PleaseSelectServer).Should().Be(ESvoRayNoticeKind.Error);
    }

    [Test]
    public void KindOfV2rayN_KnownConfirmationsAreSuccesses()
    {
        SvoRayNotice.KindOfV2rayN(ResUI.OperationSuccess).Should().Be(ESvoRayNoticeKind.Success);
        SvoRayNotice.KindOfV2rayN(ResUI.BatchExportURLSuccessfully).Should().Be(ESvoRayNoticeKind.Success);
        SvoRayNotice.KindOfV2rayN(string.Format(ResUI.SuccessfullyImportedServerViaClipboard, 3)).Should().Be(ESvoRayNoticeKind.Success);
    }

    [Test]
    [Arguments("Invalid address: the port is out of range")]
    [Arguments("Generate failed: unsupported transport")]
    [Arguments("Ping 87 ms")]
    [Arguments("")]
    [Arguments(null)]
    public void KindOfV2rayN_AnythingElseIsNeutral(string? message)
    {
        // A validator's remark or a config generator's message must not get a check mark.
        SvoRayNotice.KindOfV2rayN(message).Should().Be(ESvoRayNoticeKind.Info);
    }

    [Test]
    public void KindOfV2rayN_FormatNeedsAValueInPlaceOfTheArgument()
    {
        var format = ResUI.SuccessfullyImportedServerViaClipboard;
        SvoRayNotice.KindOfV2rayN(format.Replace("{0}", string.Empty)).Should().Be(ESvoRayNoticeKind.Info);
    }

    [Test]
    public void DurationOf_KeepsProblemsLongerAndCapsLongMessages()
    {
        SvoRayNotice.DurationOf(ESvoRayNoticeKind.Success, "Saved").Should().Be(TimeSpan.FromSeconds(3));
        SvoRayNotice.DurationOf(ESvoRayNoticeKind.Error, "Failed").Should().Be(TimeSpan.FromSeconds(5));
        SvoRayNotice.DurationOf(ESvoRayNoticeKind.Warning, "Not saved").Should().Be(TimeSpan.FromSeconds(5));
        SvoRayNotice.DurationOf(ESvoRayNoticeKind.Success, new string('a', 120)).Should().Be(TimeSpan.FromSeconds(4));
        SvoRayNotice.DurationOf(ESvoRayNoticeKind.Error, new string('a', 1000)).Should().Be(TimeSpan.FromSeconds(8));
    }
}
