using System.Net;
using UltraPlusManager.Linux.Models;
using UltraPlusManager.Linux.Services;
using UltraPlusModManager.Services;

namespace UltraPlusManager.Linux.Tests.Properties;

/// <summary>
/// Mods packaged as 7z install the same way as ZIPs, whether picked locally or downloaded.
/// </summary>
public sealed class SevenZipInstallTests : IDisposable
{
    // Solid LZMA2 7z made by 7-Zip, with directory entries for every folder:
    //   TestGame/Binaries/Win64/dwmapi.dll          = "dll-data"
    //   TestGame/Content/Paks/~mods/UltraPlus.pak   = "pak-data"
    private const string SolidSevenZipBase64 =
        "N3q8ryccAASsy4JJvAAAAAAAAAAiAAAAAAAAAJDKHX0BAA9kbGwtZGF0YXBhay1kYXRhAAAAgTMHrg/PObAMB8hDf0Gx+v3i+3npbTzby8BY611RrTa3ij4IKsy7f2g8RNl3ZZRHKSscDc2yjRTbqYtoI4/VcnYY+z2iADw9kgTZZPzi6md68JTpQsaE3ppdM7ysfep8EzWCDvmiOeeu/wLmIGpSymzlv1C4yTNyHMkxDNbg/lDr+gmEowcazYCed/vUKX1KSwjGIsCURvTEsSdRr2eATE9vKBEiNBcGFAEJgKgABwsBAAEjAwEBBV0AEAAADIHeCgFfgvHrAAA=";

    private readonly string _root = Path.Combine(Path.GetTempPath(), "upm-7z-install-" + Guid.NewGuid().ToString("N"));
    private string DataPath => Path.Combine(_root, "data");
    private string GamePath => Path.Combine(_root, "game");
    private Game Game => new() { Name = "TestGame", Path = GamePath, Config = new GameConfig { ue_game_path = "TestGame" } };

    public SevenZipInstallTests()
    {
        Directory.CreateDirectory(DataPath);
        Directory.CreateDirectory(GamePath);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task SevenZipMod_InstallsEveryFileWithItsContentAndReportsProgress(bool downloaded)
    {
        var archive = Convert.FromBase64String(SolidSevenZipBase64);
        using var client = new HttpClient(new ArchiveResponse(archive));
        using var installer = new ModService(new TestPaths(DataPath), new TestVersions(), client);
        var progress = new RecordingProgress();

        bool installed;
        if (downloaded)
        {
            installed = await installer.InstallModVersionAsync(Game, new ModVersion
            {
                FileName = "TestGame Ultra v1.0.7z",
                DownloadUrl = "https://example.invalid/TestGame%20Ultra%20v1.0.7z",
                Version = "1.0"
            }, progress);
        }
        else
        {
            var path = Path.Combine(_root, "TestGame Ultra v1.0.7z");
            File.WriteAllBytes(path, archive);
            installed = await installer.InstallFromFileAsync(Game, path, progress);
        }

        Assert.True(installed);
        Assert.Equal("pak-data", File.ReadAllText(Path.Combine(GamePath, "TestGame", "Content", "Paks", "~mods", "UltraPlus.pak")));
        Assert.Equal("dll-data", File.ReadAllText(Path.Combine(GamePath, "TestGame", "Binaries", "Win64", "dwmapi.dll")));

        // Downloads finish before extraction starts, and each stage ends at its full size.
        var stages = progress.Reports.Select(report => report.Stage).ToList();
        var expectedStages = downloaded
            ? new[] { ArchiveTransferStage.Downloading, ArchiveTransferStage.Extracting }
            : new[] { ArchiveTransferStage.Extracting };
        Assert.Equal(expectedStages, stages.Distinct());
        Assert.Equal(stages.OrderBy(stage => stage), stages);
        if (downloaded)
        {
            Assert.Equal(new ArchiveTransferProgress(ArchiveTransferStage.Downloading, archive.Length, archive.Length),
                progress.Reports.Last(report => report.Stage == ArchiveTransferStage.Downloading));
        }

        Assert.Equal(new ArchiveTransferProgress(ArchiveTransferStage.Extracting, 16, 16), progress.Reports.Last());
    }

    [Fact]
    public async Task CancelledInstall_LeavesThePreviousInstallUntouched()
    {
        var previousPak = Path.Combine(GamePath, "TestGame", "Content", "Paks", "~mods", "UltraPlus.pak");
        Directory.CreateDirectory(Path.GetDirectoryName(previousPak)!);
        File.WriteAllText(previousPak, "previous-pak");

        var path = Path.Combine(_root, "TestGame Ultra v1.0.7z");
        File.WriteAllBytes(path, Convert.FromBase64String(SolidSevenZipBase64));
        using var installer = new ModService(new TestPaths(DataPath), new TestVersions());
        using var cancellation = new CancellationTokenSource();

        // Cancel once extraction finishes, so the request lands while files are being written.
        var installed = await installer.InstallFromFileAsync(Game, path,
            new CancelWhenExtracted(cancellation), cancellation.Token);

        Assert.False(installed);
        Assert.Equal("previous-pak", File.ReadAllText(previousPak));
        Assert.Equal(new[] { previousPak }, Directory.GetFiles(GamePath, "*", SearchOption.AllDirectories));
    }

    private sealed class CancelWhenExtracted(CancellationTokenSource cancellation) : IProgress<ArchiveTransferProgress>
    {
        public void Report(ArchiveTransferProgress value)
        {
            if (value.Stage == ArchiveTransferStage.Extracting && value.CompletedBytes == value.TotalBytes)
                cancellation.Cancel();
        }
    }

    /// <summary>Records synchronously; Progress&lt;T&gt; would post reports to the thread pool.</summary>
    private sealed class RecordingProgress : IProgress<ArchiveTransferProgress>
    {
        private readonly List<ArchiveTransferProgress> _reports = new();

        public IReadOnlyList<ArchiveTransferProgress> Reports
        {
            get { lock (_reports) return _reports.ToList(); }
        }

        public void Report(ArchiveTransferProgress value)
        {
            lock (_reports) _reports.Add(value);
        }
    }

    private sealed class TestPaths(string dataPath) : IPathService
    {
        public string GetDataPath() => dataPath;
        public string GetGameDatabasePath() => Path.Combine(dataPath, "gamedata.json");
        public string CombinePath(params string[] paths) => Path.Combine(paths);
        public bool DirectoryExists(string path) => Directory.Exists(path);
        public bool FileExists(string path) => File.Exists(path);
        public string ExpandPath(string path) => path;
    }

    private sealed class TestVersions : IModVersionService
    {
        public Task<List<ModVersion>> GetLast5VersionsAsync(string gameKey, string? platform = null, string? modFilenamePrefix = null) =>
            Task.FromResult(new List<ModVersion>());
        public Task<ModManifest?> GetModManifestAsync() => Task.FromResult<ModManifest?>(null);
        public string ExtractVersionFromFileName(string fileName) => "1.0";
    }

    private sealed class ArchiveResponse(byte[] bytes) : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken) =>
            Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK) { Content = new ByteArrayContent(bytes) });
    }

    public void Dispose() => Directory.Delete(_root, true);
}
