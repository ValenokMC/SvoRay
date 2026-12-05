namespace ServiceLib.Tests.Common;

// Inside the namespace: this scope is searched first, so Should() binds to AwesomeAssertions, not to TUnit's global Should().
using AwesomeAssertions;

public class SvoRayUrlOpenerTests
{
    private const string DocsUrl = "https://github.com/2dust/v2rayN/wiki/Description-of-some-ui#%E5%AE%8C%E6%95%B4%E9%85%8D%E7%BD%AE%E6%A8%A1%E6%9D%BF%E8%AE%BE%E7%BD%AE";

    [Test]
    [Arguments("https://github.com/ValenokMC/SvoRay/issues", "https://github.com/ValenokMC/SvoRay/issues")]
    [Arguments("http://localhost:8765/", "http://localhost:8765/")]
    [Arguments("https://xtls.github.io/config/dns.html#dnsobject", "https://xtls.github.io/config/dns.html#dnsobject")]
    [Arguments(DocsUrl, DocsUrl)]
    [Arguments("  https://example.com/page  ", "https://example.com/page")]
    [Arguments("https://example.com/a b", "https://example.com/a%20b")]
    [Arguments("https://example.com/a\"b", "https://example.com/a%22b")]
    [Arguments("https://example.com/a,b?x=1,2", "https://example.com/a%2Cb?x=1%2C2")]
    public void Normalize_AcceptsHttpAndHttps(string url, string expected)
    {
        SvoRayUrlOpener.Normalize(url).Should().Be(expected);
    }

    [Test]
    [Arguments(null)]
    [Arguments("")]
    [Arguments("   ")]
    [Arguments("github.com/ValenokMC/SvoRay")]
    [Arguments("/relative/path")]
    [Arguments("ftp://example.com/file")]
    [Arguments("file:///C:/Windows/System32/cmd.exe")]
    [Arguments(@"C:\Windows\System32\cmd.exe")]
    [Arguments(@"\\server\share\tool.exe")]
    [Arguments("javascript:alert(1)")]
    [Arguments("mailto:someone@example.com")]
    [Arguments("ms-settings:network")]
    [Arguments("tg://resolve?domain=example")]
    [Arguments("https://")]
    public void Normalize_RefusesEverythingElse(string? url)
    {
        SvoRayUrlOpener.Normalize(url).Should().BeNull();
        SvoRayUrlOpener.BuildStartInfo(url).Should().BeNull();
    }

    [Test]
    public void Normalize_RefusesAnOverlongAddress()
    {
        SvoRayUrlOpener.Normalize("https://example.com/" + new string('a', SvoRayUrlOpener.MaxLength)).Should().BeNull();
    }

    [Test]
    public void Normalize_AllowsTelegramOnlyWhenAskedFor()
    {
        SvoRayUrlOpener.Normalize("tg://resolve?domain=example", allowTelegram: true).Should().Be("tg://resolve?domain=example");
        SvoRayUrlOpener.Normalize("tg://resolve?domain=a\"b", allowTelegram: true).Should().BeNull();
        SvoRayUrlOpener.Normalize("tg://resolve?domain=a,b", allowTelegram: true).Should().BeNull();
        SvoRayUrlOpener.Normalize("javascript:alert(1)", allowTelegram: true).Should().BeNull();
    }

    [Test]
    public void BuildStartInfo_StartsExplorerWithoutTheShell()
    {
        var info = SvoRayUrlOpener.BuildStartInfo("https://github.com/ValenokMC/SvoRay");

        info.Should().NotBeNull();
        info!.UseShellExecute.Should().BeFalse();
        if (OperatingSystem.IsWindows())
        {
            Path.IsPathRooted(info.FileName).Should().BeTrue();
        }
        Path.GetFileName(info.FileName).Should().Be("explorer.exe");
        info.FileName.Should().Be(SvoRayUrlOpener.ExplorerPath);
        info.ArgumentList.Should().Equal("https://github.com/ValenokMC/SvoRay");
        info.Arguments.Should().BeEmpty();
        info.Verb.Should().BeEmpty();
        info.Environment.Keys.Should().NotContain(name => SvoRayProcessEnvironment.IsUnsafe(name));
    }

    [Test]
    public void ExplorerPath_IsAFullLocalPath()
    {
        SvoRayPaths.IsLocalPath(SvoRayUrlOpener.ExplorerPath).Should().BeTrue();
        Path.GetFileName(SvoRayUrlOpener.ExplorerPath).Should().Be("explorer.exe");
    }

    [Test]
    [Arguments(@"D:\Windows", @"D:\Windows\explorer.exe")]
    [Arguments(@"d:\windows\", @"D:\Windows\explorer.exe")]
    [Arguments(@"C:\Windows", @"C:\Windows\explorer.exe")]
    public void ResolveExplorerPath_UsesTheWindowsFolderOnADriveWhenExplorerIsThere(string reported, string expected)
    {
        SvoRayUrlOpener.ResolveExplorerPath(reported, _ => true).Should().Be(expected);
    }

    [Test]
    [Arguments(@"D:\Windows")]
    [Arguments(null)]
    [Arguments("")]
    [Arguments(@"D:\Other")]
    [Arguments(@"D:\Windows\..\Temp")]
    [Arguments(@"D:\Windows\System32")]
    [Arguments(@"\\server\share\Windows")]
    [Arguments(@"Windows")]
    public void ResolveExplorerPath_FallsBackWhenExplorerIsMissing(string? reported)
    {
        SvoRayUrlOpener.ResolveExplorerPath(reported, _ => false).Should().Be(SvoRayUrlOpener.FallbackExplorerPath);
    }

    [Test]
    [Arguments(null)]
    [Arguments("")]
    [Arguments(@"D:\Other")]
    [Arguments(@"D:\Windows\..\Temp")]
    [Arguments(@"D:\Windows\System32")]
    [Arguments(@"\\server\share\Windows")]
    [Arguments(@"Windows")]
    public void ResolveExplorerPath_NeverReturnsAnythingButAWindowsFolder(string? reported)
    {
        SvoRayUrlOpener.ResolveExplorerPath(reported, _ => true).Should().Be(SvoRayUrlOpener.FallbackExplorerPath);
    }

    [Test]
    public void SupportLink_FallsBackToSvoRaysOwnPage()
    {
        var info = SvoRayUrlOpener.BuildStartInfo(SvoRaySupportUrl.Resolve("javascript:alert(1)"), allowTelegram: true);

        info!.ArgumentList.Should().Equal(SvoRaySupportUrl.FallbackUrl);
    }

    // ---- every web link of the app goes through SvoRayUrlOpener

    [Test]
    public void TheWindowsAppOpensNoLinkThroughTheShell()
    {
        var offenders = SourceFiles("src", "v2rayN")
            .Where(file => File.ReadAllText(file).Contains("ProcUtils.ProcessStart(", StringComparison.Ordinal))
            .Select(RepoRelative)
            .ToList();

        offenders.Should().BeEmpty("links open through SvoRayUrlOpener, which starts Explorer without the shell");
    }

    [Test]
    public void NoWebAddressIsStartedDirectly()
    {
        var direct = new Regex(@"(ProcessStart|Process\.Start|new\s+ProcessStartInfo)\(\s*\$?@?""(https?|tg):", RegexOptions.IgnoreCase);
        var offenders = SourceFiles("src", "v2rayN")
            .Concat(SourceFiles("src", "ServiceLib"))
            .Where(file => direct.IsMatch(File.ReadAllText(file)))
            .Select(RepoRelative)
            .ToList();

        offenders.Should().BeEmpty();
    }

    [Test]
    public void OnlyProcUtilsUsesTheShell()
    {
        var shell = new Regex(@"UseShellExecute\s*=\s*true");
        var users = SourceFiles("src", "v2rayN")
            .Concat(SourceFiles("src", "ServiceLib"))
            .Where(file => shell.IsMatch(File.ReadAllText(file)))
            .Select(file => Path.GetFileName(file))
            .ToList();

        // ProcUtils opens folders and starts SvoRay's own programs; never a web address.
        users.Should().Equal("ProcUtils.cs");
    }

    private static string RepoRoot()
    {
        for (var dir = new DirectoryInfo(AppContext.BaseDirectory); dir is not null; dir = dir.Parent)
        {
            if (File.Exists(Path.Combine(dir.FullName, "src", "v2rayN", "v2rayN.csproj")))
            {
                return dir.FullName;
            }
        }
        throw new DirectoryNotFoundException($"the repository was not found above {AppContext.BaseDirectory}");
    }

    private static IEnumerable<string> SourceFiles(params string[] parts)
    {
        var folder = Path.Combine([RepoRoot(), .. parts]);
        return Directory.EnumerateFiles(folder, "*.cs", SearchOption.AllDirectories)
            .Where(file => !file.Contains($"{Path.DirectorySeparatorChar}obj{Path.DirectorySeparatorChar}", StringComparison.Ordinal)
                && !file.Contains($"{Path.DirectorySeparatorChar}bin{Path.DirectorySeparatorChar}", StringComparison.Ordinal));
    }

    private static string RepoRelative(string file) => Path.GetRelativePath(RepoRoot(), file);
}
