using System.Net;
using System.Security.Cryptography;
using System.Text;
using ServiceLib.Common;
using ServiceLib.Services;

namespace ServiceLib.Tests.Common;

// Inside the namespace: this scope is searched first, so Should() binds to AwesomeAssertions, not to TUnit's global Should().
using AwesomeAssertions;

/// <summary>
/// The data folder and the temp folder of many users have Cyrillic names (a profile named after a
/// person, "Документы"): what SvoRay writes and reads there has to work, and the app's manifest
/// has to declare the Windows versions it supports.
/// </summary>
public class SvoRayNonAsciiPathTests
{
    private const string CyrillicFolder = "Профиль пользователя Иван";

    private static string NewCyrillicFolder()
    {
        var path = Path.Combine(AppContext.BaseDirectory, $"{CyrillicFolder} {Guid.NewGuid():N}");
        Directory.CreateDirectory(path);
        return path;
    }

    [Test]
    public void ConfigFile_ShouldBeWrittenAndReadBackFromACyrillicFolder()
    {
        var folder = NewCyrillicFolder();
        try
        {
            var path = Path.Combine(folder, "guiNConfig.json");
            var config = new Config { IndexId = "узел-1" };

            SvoRayConfigFile.WriteAtomic(path, JsonUtils.Serialize(config));
            SvoRayConfigFile.WriteAtomic(path, JsonUtils.Serialize(config));
            var (read, state, restored) = SvoRayConfigFile.Read(path);

            state.Should().Be(SvoRayConfigFile.EReadState.Ok);
            restored.Should().BeFalse();
            read!.IndexId.Should().Be("узел-1");
            File.Exists(path + SvoRayConfigFile.BackupSuffix).Should().BeTrue();
        }
        finally
        {
            Directory.Delete(folder, true);
        }
    }

    [Test]
    public async Task UpdateDownload_ShouldLandInACyrillicFolderAndBeVerified()
    {
        var folder = NewCyrillicFolder();
        try
        {
            var installer = Encoding.UTF8.GetBytes("installer body");
            var sums = $"{Convert.ToHexStringLower(SHA256.HashData(installer))}  SvoRay-0.6.0-setup.exe\n";
            var service = new SvoRayUpdateService(
                () => Task.FromResult<IReadOnlyList<IWebProxy?>>([null]),
                _ => new Handler(request => request.RequestUri!.AbsoluteUri.EndsWith("SHA256SUMS.txt", StringComparison.Ordinal)
                    ? new StringContent(sums)
                    : new ByteArrayContent(installer)),
                folder);
            var release = SvoRayAppUpdate.EvaluateLatestPage(
                new Uri("https://github.com/ValenokMC/SvoRay/releases/tag/v0.6.0"), new Version(0, 5, 0)).Release!;

            using var verified = await service.DownloadAsync(release, null);

            Path.GetDirectoryName(verified.Path).Should().Be(folder);
            File.ReadAllBytes(verified.Path).Should().Equal(installer);
        }
        finally
        {
            Directory.Delete(folder, true);
        }
    }

    [Test]
    public void InstallerCleanup_ShouldWorkInACyrillicFolder()
    {
        var folder = NewCyrillicFolder();
        try
        {
            File.WriteAllText(Path.Combine(folder, "SvoRay-0.5.0-setup.exe"), "old");
            File.WriteAllText(Path.Combine(folder, "SvoRay-0.6.0-setup.exe"), "new");

            SvoRayInstallerCleanup.Clean(folder, "SvoRay-0.6.0-setup.exe");

            Directory.GetFiles(folder).Select(Path.GetFileName).Should().Equal("SvoRay-0.6.0-setup.exe");
        }
        finally
        {
            Directory.Delete(folder, true);
        }
    }

    [Test]
    public void Manifest_ShouldDeclareWindows10And11()
    {
        var manifest = Path.Combine(RepositoryRoot(), "src", "v2rayN", "app.manifest");

        var text = File.ReadAllText(manifest);

        // The id Windows 10 and 11 share, and the older ones for Windows 7 to 8.1.
        text.Should().Contain("{8e0f7a12-bfb3-4fe8-b9a5-48fd50a15a9a}");
        text.Should().Contain("{4a2f28e3-53b9-4441-ba9c-d69d4a4a6e38}");
        text.Should().Contain("urn:schemas-microsoft-com:compatibility.v1");
    }

    private static string RepositoryRoot()
    {
        for (var folder = new DirectoryInfo(AppContext.BaseDirectory); folder is not null; folder = folder.Parent)
        {
            if (File.Exists(Path.Combine(folder.FullName, "src", "v2rayN", "app.manifest")))
            {
                return folder.FullName;
            }
        }
        throw new DirectoryNotFoundException("The repository root was not found above the test assembly.");
    }

    private sealed class Handler(Func<HttpRequestMessage, HttpContent> content) : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            return Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK) { Content = content(request) });
        }
    }
}
