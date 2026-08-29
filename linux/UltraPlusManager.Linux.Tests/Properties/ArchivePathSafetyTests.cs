using System;
using System.IO;
using System.IO.Compression;
using System.Threading.Tasks;
using UltraPlusManager.Linux.Models;
using UltraPlusManager.Linux.Services;
using Xunit;

namespace UltraPlusManager.Linux.Tests.Properties;

/// <summary>
/// Covers zip-slip protection for mod/addon archive extraction (ArchivePathSafety,
/// and its use from ModService/AddonService). Before this, archive entries were
/// written to disk with a plain path combine and no containment check, so a
/// malicious or corrupted zip entry like "../../../../etc/whatever" could write
/// outside the game's install directory.
/// </summary>
public class ArchivePathSafetyTests : IDisposable
{
    private readonly string _testRoot;

    public ArchivePathSafetyTests()
    {
        _testRoot = Path.Combine(Path.GetTempPath(), $"uplus-archive-safety-{Guid.NewGuid():N}");
        Directory.CreateDirectory(_testRoot);
    }

    public void Dispose()
    {
        try { if (Directory.Exists(_testRoot)) Directory.Delete(_testRoot, recursive: true); } catch { }
    }

    [Theory]
    [InlineData("../evil.txt")]
    [InlineData("../../evil.txt")]
    [InlineData("Content/../../evil.txt")]
    [InlineData("..\\evil.txt")]
    public void ValidateEntryPath_TraversalSegments_Throws(string archivePath)
    {
        Assert.Throws<InvalidOperationException>(() => ArchivePathSafety.ValidateEntryPath(archivePath));
    }

    [Theory]
    [InlineData("/etc/passwd")]
    [InlineData("C:\\Windows\\System32\\evil.dll")]
    public void ValidateEntryPath_AbsolutePaths_Throws(string archivePath)
    {
        Assert.Throws<InvalidOperationException>(() => ArchivePathSafety.ValidateEntryPath(archivePath));
    }

    [Theory]
    [InlineData("Content/Paks/~mods/MyMod.pak", "Content/Paks/~mods/MyMod.pak")]
    [InlineData("Binaries\\Win64\\dwmapi.dll", "Binaries/Win64/dwmapi.dll")]
    [InlineData("./ue4ss/dwmapi.dll", "ue4ss/dwmapi.dll")]
    public void ValidateEntryPath_WellFormedPaths_NormalizesToForwardSlashes(string archivePath, string expected)
    {
        Assert.Equal(expected, ArchivePathSafety.ValidateEntryPath(archivePath));
    }

    [Fact]
    public void EnsureWithinRoot_DestinationOutsideRoot_Throws()
    {
        var root = Path.Combine(_testRoot, "install");
        var outsideTarget = Path.Combine(_testRoot, "escaped.txt");

        Assert.Throws<InvalidOperationException>(() => ArchivePathSafety.EnsureWithinRoot(root, outsideTarget));
    }

    [Fact]
    public void EnsureWithinRoot_DestinationInsideRoot_DoesNotThrow()
    {
        var root = Path.Combine(_testRoot, "install");
        var insideTarget = Path.Combine(root, "sub", "file.txt");

        ArchivePathSafety.EnsureWithinRoot(root, insideTarget);
    }

    [Fact]
    public async Task ModService_InstallFromFile_MaliciousArchive_DoesNotWriteOutsideGameDirectory()
    {
        var gamePath = Path.Combine(_testRoot, "SomeGame");
        Directory.CreateDirectory(gamePath);

        var canaryPath = Path.Combine(_testRoot, "evil.txt");
        var zipPath = Path.Combine(_testRoot, "TestGame Ultra v1.0.0.zip");
        CreateZipWithEntry(zipPath, "../evil.txt", "pwned");

        var pathService = new FakePathService(_testRoot);
        var modVersionService = new FakeModVersionService();
        var modService = new ModService(pathService, modVersionService);

        var game = new Game
        {
            Name = "TestGame",
            DisplayName = "Test Game",
            Path = gamePath,
            Platform = "Steam",
            Config = new GameConfig { ue_game_path = "TestGame" }
        };

        var result = await modService.InstallFromFileAsync(game, zipPath);

        Assert.False(result);
        Assert.False(File.Exists(canaryPath));
    }

    private static void CreateZipWithEntry(string zipPath, string entryName, string content)
    {
        using var stream = new FileStream(zipPath, FileMode.Create);
        using var archive = new ZipArchive(stream, ZipArchiveMode.Create);
        var entry = archive.CreateEntry(entryName);
        using var writer = new StreamWriter(entry.Open());
        writer.Write(content);
    }

    private class FakePathService : IPathService
    {
        private readonly string _dataPath;
        public FakePathService(string dataPath) => _dataPath = dataPath;
        public string GetDataPath() => _dataPath;
        public string GetGameDatabasePath() => CombinePath(_dataPath, "gamedata.json");
        public string CombinePath(params string[] paths) => System.IO.Path.Combine(paths);
        public bool DirectoryExists(string path) => Directory.Exists(path);
        public bool FileExists(string path) => File.Exists(path);
        public string ExpandPath(string path) => path;
    }

    private class FakeModVersionService : IModVersionService
    {
        public Task<System.Collections.Generic.List<ModVersion>> GetLast5VersionsAsync(string gameKey, string? platform = null, string? modFilenamePrefix = null)
            => Task.FromResult(new System.Collections.Generic.List<ModVersion>());
        public Task<ModManifest?> GetModManifestAsync() => Task.FromResult<ModManifest?>(null);
        public string ExtractVersionFromFileName(string fileName) => "Unknown";
    }
}
