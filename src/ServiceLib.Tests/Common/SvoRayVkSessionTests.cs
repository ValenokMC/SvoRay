namespace ServiceLib.Tests.Common;

// Inside the namespace: this scope is searched first, so Should() binds to AwesomeAssertions, not to TUnit's global Should().
using AwesomeAssertions;

/// <summary>
/// The VK web session FreeTurn joins calls with: kept in the client's own file format, written so a
/// link in the data folder is never followed, dropped only when nobody signed in again. Every test
/// has a folder of its own next to the test assembly; the values are placeholders.
/// </summary>
public class SvoRayVkSessionTests
{
    private static readonly KeyValuePair<string, string>[] SignedIn =
    [
        KeyValuePair.Create("remixsid", "placeholder-session"),
        KeyValuePair.Create("remixlang", "0"),
        KeyValuePair.Create("p", "placeholder-p"),
    ];

    private static string NewFolder()
    {
        var folder = Path.Combine(AppContext.BaseDirectory, "svoray-vksession-tests", Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(folder);
        return folder;
    }

    private static void Remove(string folder)
    {
        try
        {
            Directory.Delete(folder, true);
        }
        catch (IOException)
        {
        }
    }

    [Test]
    public void Save_ShouldWriteTheClientsOwnFormatWithoutABom()
    {
        var folder = NewFolder();
        try
        {
            var session = new SvoRayVkSession(Path.Combine(folder, SvoRayVkSession.FolderName));
            var changed = 0;
            session.Changed += () => changed++;

            session.Save(SignedIn, "Mozilla/5.0 Placeholder").Should().BeTrue();

            session.Exists().Should().BeTrue();
            session.Generation.Should().Be(1);
            changed.Should().Be(1);
            var bytes = File.ReadAllBytes(session.FilePath);
            bytes.Take(3).Should().NotEqual(new byte[] { 0xEF, 0xBB, 0xBF }, "the client would read a BOM as part of the cookies");
            var json = JsonNode.Parse(Encoding.UTF8.GetString(bytes))!.AsObject();
            json["cookies"]!.GetValue<string>().Should().Be("remixsid=placeholder-session; remixlang=0; p=placeholder-p");
            json["ua"]!.GetValue<string>().Should().Be("Mozilla/5.0 Placeholder");
            Directory.GetFiles(session.Folder).Should().ContainSingle("the temp file is moved into place");
        }
        finally
        {
            Remove(folder);
        }
    }

    [Test]
    public void Save_NothingUsable_ShouldWriteNothing()
    {
        var folder = NewFolder();
        try
        {
            var session = new SvoRayVkSession(folder);

            session.Save([KeyValuePair.Create("bad name", "x"), KeyValuePair.Create("a", "b;c")], null).Should().BeFalse();

            session.Exists().Should().BeFalse();
            File.Exists(session.FilePath).Should().BeFalse();
            session.Generation.Should().Be(0);
        }
        finally
        {
            Remove(folder);
        }
    }

    [Test]
    public void BuildCookieHeader_ShouldKeepOnlyPairsThatCannotBreakTheHeader()
    {
        var header = SvoRayVkSession.BuildCookieHeader(
        [
            KeyValuePair.Create("remixsid", " placeholder "),
            KeyValuePair.Create("remixsid", "second"),
            KeyValuePair.Create("bad name", "x"),
            KeyValuePair.Create("semi", "a;b"),
            KeyValuePair.Create("newline", "a\nCookie: injected=1"),
            KeyValuePair.Create("", "x"),
            KeyValuePair.Create("empty", ""),
            KeyValuePair.Create("long", new string('x', 5000)),
        ]);

        header.Should().Be("remixsid=placeholder; empty=");
        SvoRayVkSession.BuildCookieHeader([]).Should().BeNull();
        SvoRayVkSession.BuildCookieHeader(null).Should().BeNull();
    }

    [Test]
    public void Serialize_ShouldLeaveOutAUserAgentThatCouldBreakAHeader()
    {
        SvoRayVkSession.Serialize("a=b", "Agent\r\nX-Injected: 1").Should().Be("{\"cookies\":\"a=b\"}");
        SvoRayVkSession.Serialize("a=b", null).Should().Be("{\"cookies\":\"a=b\"}");
        SvoRayVkSession.ReadCookies(SvoRayVkSession.Serialize("a=b; c=d", "UA")).Should().Be("a=b; c=d");
    }

    [Test]
    [Arguments("")]
    [Arguments("remixsid=placeholder")]
    [Arguments("{\"ua\":\"only an agent\"}")]
    [Arguments("{\"cookies\":\"\"}")]
    [Arguments("{\"cookies\":42}")]
    [Arguments("{not json")]
    public void Exists_ShouldNotCountAFileWithoutCookies(string content)
    {
        var folder = NewFolder();
        try
        {
            var session = new SvoRayVkSession(folder);
            File.WriteAllText(session.FilePath, content);

            session.Exists().Should().BeFalse();
        }
        finally
        {
            Remove(folder);
        }
    }

    [Test]
    public void Exists_ShouldNotCountAnOversizedFile()
    {
        var folder = NewFolder();
        try
        {
            var session = new SvoRayVkSession(folder);
            File.WriteAllText(session.FilePath, SvoRayVkSession.Serialize("a=" + new string('x', 4000), null)
                                                + new string(' ', SvoRayVkSession.MaxFileBytes));

            session.Exists().Should().BeFalse();
        }
        finally
        {
            Remove(folder);
        }
    }

    [Test]
    public void Exists_ShouldReadTheCookiesTheClientRotatedIntoTheFile()
    {
        var folder = NewFolder();
        try
        {
            var session = new SvoRayVkSession(folder);
            // What the client itself writes back after VK rotated a cookie (vkauth.SaveSession).
            File.WriteAllText(session.FilePath, "{\"cookies\":\"remixsid=rotated-placeholder\",\"ua\":\"Placeholder\"}");

            session.Exists().Should().BeTrue();
        }
        finally
        {
            Remove(folder);
        }
    }

    [Test]
    public void Forget_ShouldNotDropASessionSavedSinceTheClientStarted()
    {
        var folder = NewFolder();
        try
        {
            var session = new SvoRayVkSession(folder);
            session.Save(SignedIn, null);
            var seenByAClient = session.Generation;
            session.Save(SignedIn, null); // the user signed in again meanwhile

            session.Forget(seenByAClient).Should().BeFalse();
            session.Exists().Should().BeTrue("the fresh sign-in stays");

            session.Forget(session.Generation).Should().BeTrue();
            session.Exists().Should().BeFalse();
            File.Exists(session.FilePath).Should().BeFalse();

            session.Save(SignedIn, null);
            session.Forget().Should().BeTrue("signing out drops whatever is there");
        }
        finally
        {
            Remove(folder);
        }
    }

    [Test]
    public async Task WaitForChangeAsync_ShouldEndOnASignInOrAfterTheTimeout()
    {
        var folder = NewFolder();
        try
        {
            var session = new SvoRayVkSession(folder);
            var timer = Stopwatch.StartNew();
            await session.WaitForChangeAsync(TimeSpan.FromMilliseconds(50), CancellationToken.None);
            timer.Elapsed.Should().BeLessThan(TimeSpan.FromSeconds(10));

            var waiting = session.WaitForChangeAsync(TimeSpan.FromMinutes(5), CancellationToken.None);
            session.Save(SignedIn, null);
            var finished = await Task.WhenAny(waiting, Task.Delay(TimeSpan.FromSeconds(10)));
            finished.Should().BeSameAs(waiting, "a saved sign-in wakes the waiting client at once");

            using var cancel = new CancellationTokenSource();
            var cancelled = session.WaitForChangeAsync(TimeSpan.FromMinutes(5), cancel.Token);
            await cancel.CancelAsync();
            await FluentActions.Awaiting(() => cancelled).Should().ThrowAsync<OperationCanceledException>();
        }
        finally
        {
            Remove(folder);
        }
    }

    [Test]
    public void Save_ShouldNotWriteThroughAJunction()
    {
        if (!OperatingSystem.IsWindows())
        {
            return;
        }
        var folder = NewFolder();
        var outside = NewFolder();
        var link = Path.Combine(folder, SvoRayVkSession.FolderName);
        try
        {
            if (!MakeJunction(link, outside))
            {
                return; // cannot create one here; nothing to check
            }
            var session = new SvoRayVkSession(link);

            session.Save(SignedIn, null).Should().BeFalse();

            Directory.GetFiles(outside).Should().BeEmpty("the folder behind a junction is not SvoRay's");
        }
        finally
        {
            if (Directory.Exists(link))
            {
                Directory.Delete(link); // the junction only
            }
            Remove(folder);
            Remove(outside);
        }
    }

    [Test]
    [Arguments(@"\\placeholder-host\share\freeturn")]
    [Arguments(@"\\?\C:\placeholder\freeturn")]
    [Arguments(@"relative\freeturn")]
    public void SaveAndForget_OutsideALocalDrive_ShouldTouchNothing(string folder)
    {
        var session = new SvoRayVkSession(folder);

        session.Save(SignedIn, null).Should().BeFalse();
        session.Forget().Should().BeFalse();
        session.Exists().Should().BeFalse();
        session.Generation.Should().Be(0);
    }

    [Test]
    [Arguments("placeholder", true)]
    [Arguments("DELETED", false)]
    [Arguments("", false)]
    public void LooksSignedIn_ShouldNeedALiveSessionCookie(string value, bool expected)
    {
        SvoRayVkSession.LooksSignedIn([KeyValuePair.Create("remixlang", "0"), KeyValuePair.Create(SvoRayVkSession.SignedInCookie, value)])
            .Should().Be(expected);
        SvoRayVkSession.LooksSignedIn([KeyValuePair.Create("remixlang", "0")]).Should().BeFalse();
    }

    private static bool MakeJunction(string link, string target)
    {
        var info = new ProcessStartInfo("cmd.exe")
        {
            CreateNoWindow = true,
            UseShellExecute = false,
        };
        info.ArgumentList.Add("/c");
        info.ArgumentList.Add("mklink");
        info.ArgumentList.Add("/J");
        info.ArgumentList.Add(link);
        info.ArgumentList.Add(target);
        using var process = Process.Start(info)!;
        process.WaitForExit();
        return process.ExitCode == 0 && Directory.Exists(link);
    }
}
