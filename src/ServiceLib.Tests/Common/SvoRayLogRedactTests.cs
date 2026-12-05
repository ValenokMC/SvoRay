using System.Net.Http;

namespace ServiceLib.Tests.Common;

// Inside the namespace: this scope is searched first, so Should() binds to AwesomeAssertions, not to TUnit's global Should().
using AwesomeAssertions;

/// <summary>The log keeps neither the account name in the user's folders nor the host of a failed subscription.</summary>
public class SvoRayLogRedactTests
{
    private const string LocalAppData = @"C:\Users\Someone\AppData\Local";
    private const string Profile = @"C:\Users\Someone";

    [Test]
    [Arguments(@"Could not find file 'C:\Users\Someone\AppData\Local\SvoRay\guiConfigs\x.json'.",
        @"Could not find file '%LOCALAPPDATA%\SvoRay\guiConfigs\x.json'.")]
    [Arguments(@"Saved to C:\Users\Someone\Downloads\backup.zip", @"Saved to %USERPROFILE%\Downloads\backup.zip")]
    [Arguments(@"at c:/users/SOMEONE/AppData/Local/SvoRay", @"at %LOCALAPPDATA%/SvoRay")]
    [Arguments(@"the profile C:\Users\Someone", @"the profile %USERPROFILE%")]
    public void Paths_ShouldReplaceTheUsersFolders(string text, string expected)
    {
        SvoRayLogRedact.Paths(text, LocalAppData, Profile).Should().Be(expected);
    }

    [Test]
    [Arguments(@"C:\Users\Someone2\file.txt")]
    [Arguments(@"C:\Users\SomeoneElse")]
    [Arguments(@"C:\Program Files\SvoRay\bin\xray\xray.exe")]
    public void Paths_ShouldLeaveOtherFoldersAlone(string text)
    {
        SvoRayLogRedact.Paths(text, LocalAppData, Profile).Should().Be(text);
    }

    [Test]
    public void Paths_WithoutUsableFolders_ShouldChangeNothing()
    {
        SvoRayLogRedact.Paths(@"C:\x\y", null, "").Should().Be(@"C:\x\y");
        SvoRayLogRedact.Paths(@"C:\x\y", @"C:\", "relative").Should().Be(@"C:\x\y", "a drive's root or a relative path is not the user's folder");
        SvoRayLogRedact.Paths(null, LocalAppData, Profile).Should().BeEmpty();
    }

    [Test]
    public void Paths_ShouldUseThisAccountsFolders()
    {
        var local = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
        Skip.Unless(!string.IsNullOrEmpty(local), "No local application data folder here.");

        SvoRayLogRedact.Paths(Path.Combine(local, "SvoRay", "guiLogs"))
            .Should().Be(Path.Combine(SvoRayLogRedact.LocalAppDataName, "SvoRay", "guiLogs"));
    }

    [Test]
    [Arguments("No such host is known. (sub.example.com:443)", "No such host is known. (<host>)")]
    [Arguments("Connection refused (203.0.113.7:8443)", "Connection refused (<address>)")]
    [Arguments("Connection refused ([2001:db8::7]:443)", "Connection refused (<address>)")]
    [Arguments("GET https://sub.example.com/api/v1/client/subscribe?token=abc failed", "GET <url> failed")]
    [Arguments("The SSL connection could not be established, see inner exception.", "The SSL connection could not be established, see inner exception.")]
    [Arguments("Response status code does not indicate success: 404 (Not Found).", "Response status code does not indicate success: 404 (Not Found).")]
    [Arguments("version 1.2.3 is too old", "version 1.2.3 is too old")]
    public void Message_ShouldTakeOutEveryAddress(string text, string expected)
    {
        SvoRayLogRedact.Message(text).Should().Be(expected);
    }

    [Test]
    public void Describe_ShouldKeepTheTypesAndDropTheHosts()
    {
        var ex = new HttpRequestException("No such host is known. (sub.example.com:443)",
            new System.Net.Sockets.SocketException(11001));

        var text = SvoRayLogRedact.Describe(ex);

        text.Should().StartWith("HttpRequestException: No such host is known. (<host>) -> SocketException");
        text.Should().NotContain("example.com");
        SvoRayLogRedact.Describe(ex, depth: 1).Should().Be("HttpRequestException: No such host is known. (<host>)");
        SvoRayLogRedact.Describe(null).Should().BeEmpty();
    }

    [Test]
    public void Describe_ShouldStopAfterAFewInnerExceptions()
    {
        Exception ex = new InvalidOperationException("last");
        for (var i = 0; i < 10; i++)
        {
            ex = new InvalidOperationException($"level {i}", ex);
        }

        SvoRayLogRedact.Describe(ex).Split(" -> ").Should().HaveCount(4);
    }
}
