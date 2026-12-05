using System.Collections;
using System.Globalization;
using System.Xml.Linq;

namespace ServiceLib.Tests.Resx;

// Inside the namespace: this scope is searched first, so Should() binds to AwesomeAssertions, not to TUnit's global Should().
using AwesomeAssertions;

/// <summary>
/// The paired resource files and the changelog stay whole when several pull requests touch them
/// at once: git merges such files line by line and can keep a key twice, drop one side's entry,
/// or put an old section back in place of <c>## Unreleased</c>.
/// </summary>
public class SvoRayResourceFilesTests
{
    /// <summary>The repository root, found from the test assembly's folder; it holds src\ServiceLib.</summary>
    private static DirectoryInfo RepositoryRoot()
    {
        for (var folder = new DirectoryInfo(AppContext.BaseDirectory); folder is not null; folder = folder.Parent)
        {
            if (File.Exists(Path.Combine(folder.FullName, "src", "ServiceLib", "Resx", "ResUI.resx"))
                && File.Exists(Path.Combine(folder.FullName, "CHANGELOG.md")))
            {
                return folder;
            }
        }
        throw new DirectoryNotFoundException("The repository root was not found above the test assembly.");
    }

    private static List<string> Keys(string fileName)
    {
        var path = Path.Combine(RepositoryRoot().FullName, "src", "ServiceLib", "Resx", fileName);
        return XDocument.Load(path).Root!.Elements("data")
            .Select(data => (string?)data.Attribute("name"))
            .OfType<string>()
            .ToList();
    }

    [Test]
    [Arguments("ResUI.resx")]
    [Arguments("ResUI.ru.resx")]
    public void ResourceFile_ShouldNameEveryKeyOnce(string fileName)
    {
        var keys = Keys(fileName);

        keys.Should().NotBeEmpty();
        keys.GroupBy(key => key).Where(g => g.Count() > 1).Select(g => g.Key).Should().BeEmpty();
    }

    [Test]
    public void EnglishAndRussian_ShouldHaveTheSameSvoRayKeys()
    {
        var english = Keys("ResUI.resx").Where(key => key.StartsWith("SvoRay", StringComparison.Ordinal)).ToHashSet();
        var russian = Keys("ResUI.ru.resx").Where(key => key.StartsWith("SvoRay", StringComparison.Ordinal)).ToHashSet();

        russian.Except(english).Should().BeEmpty("a Russian text without its English one is lost on an English system");
        english.Except(russian).Should().BeEmpty("an English text without its Russian one shows English to Russian users");
    }

    [Test]
    public void EveryDesignerProperty_ShouldHaveItsText()
    {
        var neutral = ResUI.ResourceManager.GetResourceSet(CultureInfo.InvariantCulture, true, false)!
            .Cast<DictionaryEntry>()
            .Select(entry => entry.Key.ToString()!)
            .ToHashSet();
        var properties = typeof(ResUI).GetProperties(BindingFlags.Public | BindingFlags.Static)
            .Where(p => p.PropertyType == typeof(string))
            .Select(p => p.Name)
            .ToList();

        properties.Should().NotBeEmpty();
        properties.Where(name => !neutral.Contains(name)).Should().BeEmpty("a property without its key reads as null");
    }

    /// <summary>
    /// main has one <c>## Unreleased</c> above the versions; the release branch has none once a
    /// release renamed it (the bots run these tests there too). Either way every version once.
    /// </summary>
    [Test]
    public void Changelog_ShouldHaveAtMostOneUnreleasedSectionFirstAndEveryVersionOnce()
    {
        var lines = File.ReadAllLines(Path.Combine(RepositoryRoot().FullName, "CHANGELOG.md"));
        var sections = lines.Where(line => line.StartsWith("## ", StringComparison.Ordinal)).ToList();

        sections.Should().NotBeEmpty();
        sections.Count(s => s.TrimEnd() == "## Unreleased").Should().BeLessThanOrEqualTo(1);
        sections.Skip(1).Should().NotContain(s => s.TrimEnd() == "## Unreleased", "Unreleased comes before every version");
        sections.GroupBy(s => s.TrimEnd()).Where(g => g.Count() > 1).Select(g => g.Key).Should().BeEmpty();
    }

    [Test]
    public void Changelog_UnreleasedEntries_ShouldBeThereOnceAndNotRepeatAShippedOne()
    {
        var lines = File.ReadAllLines(Path.Combine(RepositoryRoot().FullName, "CHANGELOG.md"));
        var start = Array.FindIndex(lines, line => line.TrimEnd() == "## Unreleased");
        if (start < 0)
        {
            // The release branch after a release: nothing is unreleased.
            return;
        }
        var end = Array.FindIndex(lines, start + 1, line => line.StartsWith("## ", StringComparison.Ordinal));
        end = end < 0 ? lines.Length : end;

        static string? Title(string line)
        {
            var match = Regex.Match(line, @"^- \*\*(.+?)\*\*");
            return match.Success ? match.Groups[1].Value : null;
        }

        var unreleased = lines[(start + 1)..end].Select(Title).OfType<string>().ToList();
        var shipped = lines[end..].Select(Title).OfType<string>().ToHashSet();

        unreleased.GroupBy(t => t).Where(g => g.Count() > 1).Select(g => g.Key).Should().BeEmpty();
        unreleased.Where(shipped.Contains).Should().BeEmpty("an entry that shipped is not unreleased again");
    }
}
