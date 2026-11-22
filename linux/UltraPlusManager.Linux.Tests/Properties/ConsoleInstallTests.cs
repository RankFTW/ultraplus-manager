using System.IO.Compression;
using System.Net;
using UltraPlusManager.Linux.Models;
using UltraPlusManager.Linux.Services;
using UltraPlusModManager.Models;
using UltraPlusModManager.Services;
using ModService = UltraPlusManager.Linux.Services.ModService;

namespace UltraPlusManager.Linux.Tests.Properties;

public sealed class ConsoleInstallTests : IDisposable
{
    private const string Script = "local KeysToAdd = { UEHelpers.FindFName(\"Tilde\") }\nlocal ConsoleKeys = InputSettings.ConsoleKeys\n-- latest shipped logic\n";
    private const string Prefix = "Project/Binaries/Win64/ue4ss/";
    private readonly string _root = Path.Combine(Path.GetTempPath(), "upm-console-install-" + Guid.NewGuid().ToString("N"));
    private string DataPath => Path.Combine(_root, "data");
    private string GamePath => Path.Combine(_root, "game");
    private string UE4SSPath => Path.Combine(GamePath, "Project", "Binaries", "Win64", "ue4ss");
    private Game Game => new() { Name = "TestGame", Path = GamePath, Config = new GameConfig { ue_game_path = "Project" } };

    public ConsoleInstallTests() => Directory.CreateDirectory(GamePath);

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task LocalZipUpdate_ReappliesOnlyExplicitPreferences(bool managed)
    {
        using var installer = new ModService(new TestPaths(DataPath), new TestVersions());
        var zip = CreateZip(Script);
        Assert.True(await installer.InstallFromFileAsync(Game, zip));
        var console = new ConsoleConfigurationService(DataPath);
        Assert.Null(console.GetSaved(Game.Name));
        if (managed)
            console.SaveAndApply(Game.Name, UE4SSPath, new ConsolePreferences { Enabled = false, Keys = new[] { "F10", "Insert" } });

        Assert.True(await installer.InstallFromFileAsync(Game, zip));
        var installed = ConsoleConfigurationService.ReadInstalled(UE4SSPath);
        Assert.Equal(!managed, installed.Enabled);
        Assert.Equal(managed ? new[] { "F10", "Insert" } : new[] { "Tilde" }, installed.Keys);
        Assert.Null(installer.LastInstallWarning);
        Assert.Contains("latest shipped logic", File.ReadAllText(Path.Combine(UE4SSPath, "Mods", "ConsoleEnablerMod", "Scripts", "main.lua")));
        Assert.Contains("OtherMod : 1", File.ReadAllText(Path.Combine(UE4SSPath, "Mods", "mods.txt")));
    }

    [Fact]
    public async Task DownloadedUpdate_UsesTheSameConsolePersistencePath()
    {
        var zip = CreateZip(Script);
        using var client = new HttpClient(new ArchiveResponse(File.ReadAllBytes(zip)));
        using var installer = new ModService(new TestPaths(DataPath), new TestVersions(), client);
        Assert.True(await installer.InstallFromFileAsync(Game, zip));
        new ConsoleConfigurationService(DataPath).SaveAndApply(Game.Name, UE4SSPath,
            new ConsolePreferences { Enabled = true, Keys = new[] { "F12" } });
        Assert.True(await installer.InstallModVersionAsync(Game,
            new ModVersion { Version = "2.0", DownloadUrl = "https://example.invalid/test.zip" }));
        Assert.Equal(new[] { "F12" }, ConsoleConfigurationService.ReadInstalled(UE4SSPath).Keys);
        Assert.Null(installer.LastInstallWarning);
    }

    [Fact]
    public async Task UnsupportedUpdatedScript_RetainsInstalledFilesAndPreferencesAndReportsWarning()
    {
        using var installer = new ModService(new TestPaths(DataPath), new TestVersions());
        Assert.True(await installer.InstallFromFileAsync(Game, CreateZip(Script)));
        var console = new ConsoleConfigurationService(DataPath);
        console.SaveAndApply(Game.Name, UE4SSPath, new ConsolePreferences { Enabled = false, Keys = new[] { "F10" } });
        const string unknownScript = "-- future script format\nNewConsoleImplementation()";
        Assert.True(await installer.InstallFromFileAsync(Game, CreateZip(unknownScript)));
        Assert.Contains("could not be reapplied", installer.LastInstallWarning);
        Assert.Equal(unknownScript, File.ReadAllText(Path.Combine(UE4SSPath, "Mods", "ConsoleEnablerMod", "Scripts", "main.lua")));
        Assert.True(File.Exists(Path.Combine(UE4SSPath, "UE4SS.dll")));
        Assert.False(console.GetSaved(Game.Name)!.Enabled);
        Assert.Equal(new[] { "F10" }, console.GetSaved(Game.Name)!.Keys);
        Assert.True(installer.IsModInstalled(Game.Name));
    }

    private string CreateZip(string script)
    {
        var path = Path.Combine(_root, Guid.NewGuid().ToString("N") + " Ultra v2.0.zip");
        using var archive = ZipFile.Open(path, ZipArchiveMode.Create);
        Write("Mods/ConsoleEnablerMod/Scripts/main.lua", script);
        Write("Mods/mods.txt", "ConsoleEnablerMod : 1\nOtherMod : 1\n");
        Write("UE4SS.dll", "test artifact");
        return path;

        void Write(string relativePath, string text)
        {
            using var writer = new StreamWriter(archive.CreateEntry(Prefix + relativePath).Open());
            writer.Write(text);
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
        public string ExtractVersionFromFileName(string fileName) => "2.0";
    }

    private sealed class ArchiveResponse(byte[] bytes) : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken) =>
            Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK) { Content = new ByteArrayContent(bytes) });
    }

    public void Dispose() => Directory.Delete(_root, true);
}