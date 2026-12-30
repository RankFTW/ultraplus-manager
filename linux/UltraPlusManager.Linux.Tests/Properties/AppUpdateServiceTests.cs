using System;
using System.Formats.Tar;
using System.IO;
using System.IO.Compression;
using System.Net;
using System.Net.Http;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using UltraPlusManager.Linux.Services;
using UltraPlusModManager.Models;
using Xunit;

namespace UltraPlusManager.Linux.Tests.Properties;

public sealed class AppUpdateServiceTests : IDisposable
{
    private readonly string _root = Path.Combine(Path.GetTempPath(), "LinuxAppUpdateTests", Guid.NewGuid().ToString("N"));

    [Theory]
    [InlineData("2.1.0", "2.0.8.0", true)]
    [InlineData("2.1.0.0", "2.1.0.0", false)]
    [InlineData("2.0.9", "2.1.0.0", false)]
    [InlineData("v2.2.0-beta", "2.1.0.0", true)]
    [InlineData("invalid", "2.1.0.0", false)]
    public void IsNewerAppVersion_ComparesNormalizedVersions(string remote, string current, bool expected)
    {
        Assert.Equal(expected, AppUpdateService.IsNewerAppVersion(remote, Version.Parse(current)));
    }

    [Fact]
    public async Task CheckForAppUpdateAsync_ReturnsVersionInfoOnlyWhenRemoteIsNewer()
    {
        var payload = JsonSerializer.Serialize(new VersionInfo
        {
            Version = "2.2.0.0",
            InstallerUrl = "https://d25cpafae92g0h.cloudfront.net/installers/UltraPlusManager-Linux-v2.2.0.tar.gz",
            InstallerSize = 1024,
            Sha256 = "abcd",
            Changelog = "## Version 2.2.0\n- Linux parity"
        });

        using var http = new HttpClient(new StubHandler(_ => new HttpResponseMessage(HttpStatusCode.OK)
        {
            Content = new StringContent(payload, Encoding.UTF8, "application/json")
        }));

        var newerService = new AppUpdateService(new TestPaths(_root), http, currentVersionOverride: new Version(2, 1, 0, 0));
        var update = await newerService.CheckForAppUpdateAsync();
        Assert.NotNull(update);
        Assert.Equal("2.2.0.0", update!.Version);
        Assert.Contains("Linux parity", update.Changelog);

        var sameService = new AppUpdateService(new TestPaths(_root), http, currentVersionOverride: new Version(2, 2, 0, 0));
        Assert.Null(await sameService.CheckForAppUpdateAsync());
    }

    [Fact]
    public async Task DownloadAndStageUpdateAsync_RejectsUntrustedUrlAndHashMismatch()
    {
        Directory.CreateDirectory(_root);
        var tarGzBytes = CreateTarGzBytes("UltraPlusManager-Linux-v2.2.0/UltraPlusManager.Linux", "binary");
        var validSha = Convert.ToHexString(SHA256.HashData(tarGzBytes)).ToLowerInvariant();

        using var http = new HttpClient(new StubHandler(_ => new HttpResponseMessage(HttpStatusCode.OK)
        {
            Content = new ByteArrayContent(tarGzBytes)
        }));
        var service = new AppUpdateService(new TestPaths(_root), http);

        // Untrusted host must be refused
        var untrusted = await service.DownloadAndStageUpdateAsync(new VersionInfo
        {
            Version = "2.2.0.0",
            InstallerUrl = "https://evil.example.com/UltraPlusManager-Linux-v2.2.0.tar.gz",
            InstallerSize = tarGzBytes.Length,
            Sha256 = validSha
        });
        Assert.False(untrusted.Success);
        Assert.Contains("untrusted", untrusted.ErrorMessage, StringComparison.OrdinalIgnoreCase);

        // Hash mismatch must be refused
        var badHash = await service.DownloadAndStageUpdateAsync(new VersionInfo
        {
            Version = "2.2.0.0",
            InstallerUrl = "https://d25cpafae92g0h.cloudfront.net/installers/UltraPlusManager-Linux-v2.2.0.tar.gz",
            InstallerSize = tarGzBytes.Length,
            Sha256 = new string('0', 64)
        });
        Assert.False(badHash.Success);
        Assert.Contains("SHA-256", badHash.ErrorMessage, StringComparison.OrdinalIgnoreCase);

        // Valid archive passes verification
        var ok = await service.DownloadAndStageUpdateAsync(new VersionInfo
        {
            Version = "2.2.0.0",
            InstallerUrl = "https://d25cpafae92g0h.cloudfront.net/installers/UltraPlusManager-Linux-v2.2.0.tar.gz",
            InstallerSize = tarGzBytes.Length,
            Sha256 = validSha
        });
        Assert.True(ok.Success);
        Assert.NotNull(ok.ArchivePath);
        Assert.True(File.Exists(ok.ArchivePath));
    }

    [Fact]
    public void ExtractTarGzSafely_ExtractsWrappedReleaseAndBlocksTraversal()
    {
        Directory.CreateDirectory(_root);
        var goodPath = Path.Combine(_root, "good.tar.gz");
        File.WriteAllBytes(goodPath, CreateTarGzBytes("UltraPlusManager-Linux-v2.2.0/UltraPlusManager.Linux", "elf-binary"));

        var staging = Path.Combine(_root, "staging");
        var appRoot = AppUpdateService.ExtractTarGzSafely(goodPath, staging);
        Assert.True(File.Exists(Path.Combine(appRoot, AppUpdateService.LinuxExecutableName)));

        // Path traversal must throw
        var badPath = Path.Combine(_root, "bad.tar.gz");
        File.WriteAllBytes(badPath, CreateTarGzBytes("../escaped.txt", "pwned"));
        Assert.Throws<InvalidOperationException>(() =>
            AppUpdateService.ExtractTarGzSafely(badPath, Path.Combine(_root, "staging-bad")));
    }

    [Fact]
    public void BuildUpdaterScript_SafelyQuotesPathsAndRelaunches()
    {
        var script = AppUpdateService.BuildUpdaterScript(
            "/tmp/staging-1/UltraPlusManager-Linux-v2.2.0",
            "/home/user/My Apps/O'Reilly/UltraPlus",
            "/tmp/archive.tar.gz",
            "/tmp/apply.sh",
            4242);

        Assert.Contains("PID=4242", script);
        Assert.Contains("'\\''", script);
        Assert.Contains("chmod +x", script);
        Assert.Contains("UltraPlusManager.Linux", script);
        Assert.Contains("nohup", script);
    }

    private static byte[] CreateTarGzBytes(string entryName, string content)
    {
        using var ms = new MemoryStream();
        using (var gzip = new GZipStream(ms, CompressionLevel.Fastest, leaveOpen: true))
        using (var tar = new TarWriter(gzip, TarEntryFormat.Pax, leaveOpen: true))
        {
            var data = Encoding.UTF8.GetBytes(content);
            var entry = new PaxTarEntry(TarEntryType.RegularFile, entryName)
            {
                DataStream = new MemoryStream(data)
            };
            tar.WriteEntry(entry);
        }
        return ms.ToArray();
    }

    private sealed class StubHandler(Func<HttpRequestMessage, HttpResponseMessage> responder) : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken) =>
            Task.FromResult(responder(request));
    }

    private sealed class TestPaths(string root) : IPathService
    {
        public string GetDataPath() => root;
        public string GetGameDatabasePath() => Path.Combine(root, "gamedata.json");
        public string CombinePath(params string[] paths) => Path.Combine(paths);
        public bool DirectoryExists(string path) => Directory.Exists(path);
        public bool FileExists(string path) => File.Exists(path);
        public string ExpandPath(string path) => path;
    }

    public void Dispose()
    {
        if (Directory.Exists(_root))
            Directory.Delete(_root, recursive: true);
    }
}
