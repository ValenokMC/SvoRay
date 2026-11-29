namespace ServiceLib.Tests.Common;

// Inside the namespace: this scope is searched first, so Should() binds to AwesomeAssertions, not to TUnit's global Should().
using AwesomeAssertions;

public class SvoRayWindowLayoutTests
{
    // A 1920x1080 screen with the taskbar at the bottom.
    private const double WorkLeft = 0, WorkTop = 0, WorkWidth = 1920, WorkHeight = 1032;

    [Test]
    public void For_ShouldCentreTheDefaultShape()
    {
        var bounds = SvoRayWindowLayout.For(null, null, WorkLeft, WorkTop, WorkWidth, WorkHeight);

        bounds.Should().Be(new SvoRayWindowBounds(680, 126, 560, 780, 460, 600));
    }

    [Test]
    public void For_ShouldTakeTheGivenDefaultForTheClassicSection()
    {
        var bounds = SvoRayWindowLayout.For(null, null, WorkLeft, WorkTop, WorkWidth, WorkHeight,
            SvoRayWindowLayout.ClassicDefaultWidth, SvoRayWindowLayout.ClassicDefaultHeight);

        bounds.Width.Should().Be(1100);
        bounds.Height.Should().Be(720);
    }

    [Test]
    public void KeepOnScreen_ShouldKeepTheCornerWhenTheWindowFits()
    {
        SvoRayWindowLayout.KeepOnScreen(100, 50, 1100, 720, WorkLeft, WorkTop, WorkWidth, WorkHeight)
            .Should().Be((100d, 50d));
    }

    [Test]
    public void KeepOnScreen_ShouldMoveBackInJustEnough()
    {
        SvoRayWindowLayout.KeepOnScreen(1500, 600, 1100, 720, WorkLeft, WorkTop, WorkWidth, WorkHeight)
            .Should().Be((820d, 312d));
    }

    [Test]
    public void SizeKeys_ShouldNotBeTheOldSharedKey()
    {
        SvoRayWindowLayout.SizeKey.Should().NotBe("MainWindow");
        SvoRayWindowLayout.ClassicSizeKey.Should().NotBe(SvoRayWindowLayout.SizeKey);
    }

    [Test]
    public void For_ShouldKeepTheSizeTheUserLeftTheWindowAt()
    {
        var bounds = SvoRayWindowLayout.For(1000, 900, WorkLeft, WorkTop, WorkWidth, WorkHeight);

        bounds.Width.Should().Be(1000);
        bounds.Height.Should().Be(900);
        bounds.Left.Should().Be(460);
        bounds.Top.Should().Be(66);
    }

    [Test]
    public void For_ShouldFitASizeTallerOrWiderThanTheWorkArea()
    {
        var bounds = SvoRayWindowLayout.For(2500, 2000, WorkLeft, WorkTop, WorkWidth, WorkHeight);

        bounds.Width.Should().Be(WorkWidth);
        bounds.Height.Should().Be(WorkHeight);
        bounds.Left.Should().Be(0);
        bounds.Top.Should().Be(0);
    }

    [Test]
    [Arguments(158d, 26d)]
    [Arguments(420d, 780d)]
    [Arguments(560d, 560d)]
    [Arguments(double.NaN, 780d)]
    [Arguments(560d, double.PositiveInfinity)]
    public void For_ShouldTakeTheDefaultForASizeBelowTheMinimum(double width, double height)
    {
        // 158x26 is what a minimised window measures; it was saved on exit and came back as a
        // cramped window that scrolls. 420 wide is the old phone-shaped screen: no longer a size
        // the user chose for this window, so it gives way to the default too.
        var bounds = SvoRayWindowLayout.For(width, height, WorkLeft, WorkTop, WorkWidth, WorkHeight);

        var expected = SvoRayWindowLayout.For(null, null, WorkLeft, WorkTop, WorkWidth, WorkHeight);
        bounds.Should().Be(expected);
    }

    [Test]
    public void IsUsableSavedSize_ShouldAcceptTheMinimumAndNoSize()
    {
        SvoRayWindowLayout.IsUsableSavedSize(null, null).Should().BeTrue();
        SvoRayWindowLayout.IsUsableSavedSize(SvoRayWindowLayout.MinWidth, SvoRayWindowLayout.MinHeight).Should().BeTrue();
        SvoRayWindowLayout.IsUsableSavedSize(560, null).Should().BeFalse();
        SvoRayWindowLayout.IsUsableSavedSize(SvoRayWindowLayout.MinWidth - 1, SvoRayWindowLayout.MinHeight).Should().BeFalse();
    }

    [Test]
    public void For_ShouldFitTheDefaultShapeOnALaptopAt150Percent()
    {
        // 2560x1440 at 150 %: a 1707x912 work area.
        var bounds = SvoRayWindowLayout.For(null, null, 0, 0, 1707, 912);

        bounds.Width.Should().Be(SvoRayWindowLayout.DefaultWidth);
        bounds.Height.Should().Be(SvoRayWindowLayout.DefaultHeight);
    }

    [Test]
    public void For_ShouldClampTheHeightToASmallScreenAndKeepItsOffset()
    {
        // A 1366x728 work area on a second monitor to the right of the first.
        var bounds = SvoRayWindowLayout.For(null, null, 1920, 0, 1366, 728);

        bounds.Width.Should().Be(560);
        bounds.Height.Should().Be(728);
        bounds.Left.Should().Be(1920 + 403);
        bounds.Top.Should().Be(0);
    }

    [Test]
    public void For_ShouldShrinkTheMinimumOnAWorkAreaSmallerThanIt()
    {
        // 1280x720 at 175 %: about 731x384, lower than the minimum height.
        var bounds = SvoRayWindowLayout.For(null, null, 0, 0, 731, 384);

        bounds.Height.Should().Be(384);
        bounds.MinHeight.Should().Be(384);
        bounds.Width.Should().Be(560);
        bounds.MinWidth.Should().Be(SvoRayWindowLayout.MinWidth);
    }

    [Test]
    public void For_ShouldKeepASavedSizeOnAWorkAreaLowerThanTheMinimum()
    {
        // 1366x768 at 125 %: about 1093x576. The window can be at most 576 high, so the size the
        // user left it at is that high, and it has to come back instead of the default.
        var bounds = SvoRayWindowLayout.For(700, 576, 0, 0, 1093, 576);

        bounds.Width.Should().Be(700);
        bounds.Height.Should().Be(576);
        bounds.MinHeight.Should().Be(576);
        bounds.Left.Should().Be(196.5);
    }

    [Test]
    public void For_ShouldStillDropAMinimisedSizeOnALowWorkArea()
    {
        var bounds = SvoRayWindowLayout.For(158, 26, 0, 0, 1093, 576);

        bounds.Width.Should().Be(SvoRayWindowLayout.DefaultWidth);
        bounds.Height.Should().Be(576);
    }

    [Test]
    [Arguments(true, 820d, true)]
    [Arguments(true, 1200d, true)]
    [Arguments(true, 819d, false)]
    [Arguments(true, 560d, false)]
    [Arguments(false, 1200d, false)]
    [Arguments(true, double.NaN, false)]
    public void IsNavigationDocked_ShouldNeedThePinAndAWideWindow(bool pinned, double width, bool expected)
    {
        SvoRayWindowLayout.IsNavigationDocked(pinned, width).Should().Be(expected);
    }

    [Test]
    public void DefaultWidth_ShouldBeTooNarrowToDock()
    {
        // The default window shows the icon rail; docking is something a widened window offers.
        SvoRayWindowLayout.CanDockNavigation(SvoRayWindowLayout.DefaultWidth).Should().BeFalse();
    }
}
