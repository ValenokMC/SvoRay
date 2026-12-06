using ServiceLib.Common;

namespace ServiceLib.Tests.Common;

// Inside the namespace: this scope is searched first, so Should() binds to AwesomeAssertions, not to TUnit's global Should().
using AwesomeAssertions;

public class SvoRayTextTrimTests
{
    /// <summary>Every character one unit wide.</summary>
    private static double Length(string text) => text.Length;

    [Test]
    public void Middle_ShouldLeaveTextThatFits()
    {
        SvoRayTextTrim.Middle(@"D:\Games\Some Game", 100, Length).Should().Be(@"D:\Games\Some Game");
        SvoRayTextTrim.Middle("", 0, Length).Should().BeEmpty();
        SvoRayTextTrim.Middle(null, 0, Length).Should().BeEmpty();
    }

    [Test]
    public void Middle_ShouldKeepTheStartAndTheLongerEnd()
    {
        const string path = @"D:\SteamLibrary\steamapps\common\Some Game";

        var shown = SvoRayTextTrim.Middle(path, 22, Length);

        shown.Length.Should().Be(22);
        shown.Should().Be(@"D:\Stea…mmon\Some Game");
        shown.Should().StartWith(@"D:\");
        shown.Should().EndWith("Some Game");
    }

    [Test]
    public void Middle_ShouldGiveTheEllipsisAloneWhenNothingElseFits()
    {
        SvoRayTextTrim.Middle(@"D:\Games", 1, Length).Should().Be(SvoRayTextTrim.Ellipsis);
        SvoRayTextTrim.Middle(@"D:\Games", 0, Length).Should().Be(SvoRayTextTrim.Ellipsis);
    }

    [Test]
    public void Middle_ShouldNotSplitACharacterOutsideTheBasicPlane()
    {
        var text = @"D:\Games\" + string.Concat(Enumerable.Repeat("🎮", 10));

        // 13 characters kept would cut the end inside a pair: one fewer is kept instead.
        var shown = SvoRayTextTrim.Middle(text, 14, Length);

        shown.Length.Should().BeLessThanOrEqualTo(14);
        shown.Any(char.IsSurrogate).Should().BeTrue();
        for (var i = 0; i < shown.Length; i++)
        {
            if (char.IsHighSurrogate(shown[i]))
            {
                char.IsLowSurrogate(shown[i + 1]).Should().BeTrue();
            }
            else if (char.IsLowSurrogate(shown[i]))
            {
                char.IsHighSurrogate(shown[i - 1]).Should().BeTrue();
            }
        }
    }
}
