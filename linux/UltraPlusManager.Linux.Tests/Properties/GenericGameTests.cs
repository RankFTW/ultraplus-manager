using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Threading.Tasks;
using UltraPlusManager.Linux.Models;
using UltraPlusManager.Linux.Services;
using Xunit;

namespace UltraPlusManager.Linux.Tests.Properties;

public sealed class GenericGameTests : IDisposable
{
    private readonly string _root = Path.Combine(Path.GetTempPath(), "GenericGameTests", Guid.NewGuid().ToString("N"));

    private string CreateInstallation(string name, string platform)
    {
        var root = Path.Combine(_root, "steamapps", "common", name);
        var binaries = Path.Combine(root, "InternalProject", "Binaries", platform);
        Directory.CreateDirectory(binaries);
        Directory.CreateDirectory(Path.Combine(root, "InternalProject", "Content", "Paks"));
        File.WriteAllText(Path.Combine(binaries, "Game-Win64-Shipping.exe"), "fixture");
        File.WriteAllText(Path.Combine(root, "Launcher.exe"), "fixture");
        return root;
    }

    [Theory]
    [InlineData(4, "Win64")]
    [InlineData(5, "WinGDK")]
    [InlineData(5, "WinGRTS")]
    public void Registry_RestoresEngineLayoutAndIndependentGames(int engine, string platform)
    {
        var root = CreateInstallation("Public Title", platform);
        var layout = GenericGameService.Detect(Path.Combine(root, "Launcher.exe"));
        Assert.Equal("Public Title", layout.DisplayName);
        Assert.Equal(layout.ExecutablePath, GenericGameService.Detect(root).ExecutablePath);
        var game = GenericGameService.Create(layout, engine);
        var service = new GenericGameService(new TestPaths(_root));
        service.Save(game, layout, engine);
        var otherLayout = GenericGameService.Detect(CreateInstallation("Another Title", "Win64"));
        var other = GenericGameService.Create(otherLayout, 5);
        Assert.NotEqual(game.Name, other.Name);
        service.Save(other, otherLayout, 5);
        var restored = service.LoadGames();
        Assert.Equal(2, restored.Count);
        Assert.Equal($"UE{engine}_Generic", restored.Single(item => item.Name == game.Name).Config!.mod_filename_prefixes![0]);
        service.Remove(game.Name);
        Assert.Equal(other.Name, Assert.Single(service.LoadGames()).Name);
    }

    [Theory]
    [InlineData("Win64")]
    [InlineData("WinGDK")]
    public async Task Install_MapsGenericArchiveToDetectedProject(string platform)
    {
        var layout = GenericGameService.Detect(CreateInstallation("Install Target", platform));
        var game = GenericGameService.Create(layout, 4);
        var zip = Path.Combine(_root, "UE4_Generic v1.0.0.zip");
        using (var archive = ZipFile.Open(zip, ZipArchiveMode.Create))
        {
            foreach (var name in new[] { "Wrapper/Binaries/Win64/dwmapi.dll", "Wrapper/Content/Paks/~mods/UltraPlus.pak" })
            {
                using var writer = new StreamWriter(archive.CreateEntry(name).Open());
                writer.Write("fixture");
            }
        }
        var service = new ModService(new TestPaths(_root), new TestVersions());
        Assert.True(await service.InstallFromFileAsync(game, zip));
        Assert.True(File.Exists(Path.Combine(Path.GetDirectoryName(layout.ExecutablePath)!, "dwmapi.dll")));
        Assert.True(File.Exists(Path.Combine(layout.ProjectPath, "Content", "Paks", "~mods", "UltraPlus.pak")));
        Assert.False(Directory.Exists(Path.Combine(layout.ProjectPath, "Wrapper")));
        var wrongZip = Path.Combine(_root, "UE5_Generic v1.0.0.zip");
        File.Copy(zip, wrongZip);
        Assert.False(await service.InstallFromFileAsync(game, wrongZip));
    }

    [Fact]
    public void InvalidEngineAndMissingGameAreRejected()
    {
        var layout = GenericGameService.Detect(CreateInstallation("Invalid Engine", "Win64"));
        Assert.Throws<ArgumentException>(() => GenericGameService.Create(layout, 3));
        Assert.Throws<InvalidOperationException>(() => GenericGameService.Detect(Path.Combine(_root, "missing.exe")));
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

    private sealed class TestVersions : IModVersionService
    {
        public Task<List<ModVersion>> GetLast5VersionsAsync(string gameKey, string? platform = null, string? modFilenamePrefix = null) => Task.FromResult(new List<ModVersion>());
        public Task<ModManifest?> GetModManifestAsync() => Task.FromResult<ModManifest?>(null);
        public string ExtractVersionFromFileName(string fileName) => "1.0.0";
    }

    public void Dispose() { if (Directory.Exists(_root)) Directory.Delete(_root, true); }
}