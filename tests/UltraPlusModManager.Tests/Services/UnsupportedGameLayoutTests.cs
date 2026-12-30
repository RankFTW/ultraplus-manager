using System.IO.Compression;
using UltraPlusModManager.Services;
using Xunit;

namespace UltraPlusModManager.Tests.Services;

public sealed class UnsupportedGameLayoutTests : IDisposable
{
    private readonly string _root = Path.Combine(Path.GetTempPath(), "UnsupportedGameTests", Guid.NewGuid().ToString("N"));

    [Theory]
    [InlineData("Win64")]
    [InlineData("WinGDK")]
    [InlineData("WinGRTS")]
    public void Detect_UsesActualProjectAndExecutable(string platformFolder)
    {
        var executable = CreateGame("ActualProject", platformFolder);
        var layout = UnsupportedGameLayout.Detect(executable);

        Assert.Equal(executable, layout.ExecutablePath);
        Assert.Equal(Path.Combine(_root, "ActualProject"), layout.ProjectPath);
        Assert.Equal("ActualProject", layout.DisplayName);
        Assert.True(UnsupportedGameLayout.IsUnsupportedGameKey(layout.Key));
        Assert.Equal(layout.Key, UnsupportedGameLayout.Detect(executable).Key);
    }

    [Fact]
    public void Detect_FindsRealExecutableFromRootLauncher()
    {
        var executable = CreateGame("ActualProject", "Win64");
        var launcher = Path.Combine(_root, "Launcher.exe");
        File.WriteAllText(launcher, "launcher");

        Assert.Equal(executable, UnsupportedGameLayout.Detect(launcher).ExecutablePath);
    }

    [Theory]
    [InlineData("steamapps/common/Sunken Realms/SunkenRealms55", "Sunken Realms")]
    [InlineData("SteamApps/Common/Sunken Realms/Content/SunkenRealms55", "Sunken Realms")]
    [InlineData("steamapps/common/Sunken Realms", "Sunken Realms")]
    [InlineData("Other/common/Sunken Realms/SunkenRealms55", "SunkenRealms55")]
    public void Detect_UsesSteamInstallFolderForDisplayOnly(string relativeProject, string expectedName)
    {
        var executable = CreateGame(relativeProject.Replace('/', Path.DirectorySeparatorChar), "Win64");
        var layout = UnsupportedGameLayout.Detect(executable);
        var expectedProject = Path.GetFullPath(Path.Combine(_root, relativeProject));

        Assert.Equal(expectedName, layout.DisplayName);
        Assert.Equal(expectedProject, layout.ProjectPath);
        Assert.Equal(executable, layout.ExecutablePath);
        var originalIdentity = System.Text.Encoding.UTF8.GetBytes(expectedProject.ToUpperInvariant());
        Assert.Equal("Manual_UE5_" + Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(originalIdentity)), layout.Key);
        Assert.Equal(expectedName, UnsupportedGameLayout.Detect(executable).DisplayName);
        Assert.Equal(Path.Combine(expectedProject, "Content", "Paks", "~mods", "UltraPlus.pak"),
            ModArchivePathMapper.ResolveDestinationPath("Content/Paks/~mods/UltraPlus.pak",
                layout.ProjectPath, layout.ProjectPath, layout.ExecutablePath, false));
    }

    [Fact]
    public void Detect_KeepsMultipleGamesSeparate()
    {
        var first = UnsupportedGameLayout.Detect(CreateGame("First", "Win64"));
        var second = UnsupportedGameLayout.Detect(CreateGame("Second", "Win64"));
        Assert.NotEqual(first.Key, second.Key);
    }

    [Theory]
    [InlineData("XboxGames/Sunken Realms/Content/SunkenRealms55", "WinGDK")]
    [InlineData("Xbox Games/Sunken Realms/Content/SunkenRealms55", "WinGRTS")]
    [InlineData("XboxGames/Sunken Realms/Content", "WinGDK")]
    [InlineData("Epic Games/Sunken Realms/SunkenRealms55", "Win64")]
    [InlineData("GOG Games/Sunken Realms/SunkenRealms55", "Win64")]
    [InlineData("EA Games/Sunken Realms/SunkenRealms55", "Win64")]
    [InlineData("Ubisoft Game Launcher/games/Sunken Realms/SunkenRealms55", "Win64")]
    public void Detect_UsesPublicInstallNameAcrossStores(string relativeProject, string platformFolder)
    {
        var executable = CreateGame(relativeProject.Replace('/', Path.DirectorySeparatorChar), platformFolder);
        var layout = UnsupportedGameLayout.Detect(executable);

        Assert.Equal("Sunken Realms", layout.DisplayName);
        Assert.Equal(Path.GetFullPath(Path.Combine(_root, relativeProject)), layout.ProjectPath);
        Assert.Equal(executable, layout.ExecutablePath);
    }

    [Theory]
    [InlineData("SunkenRealms55", "")]
    [InlineData("Content/SunkenRealms55", "Content")]
    [InlineData("Content", "Content")]
    [InlineData("", "")]
    public void Detect_UsesUnrealInstallRootInCustomLibraries(string projectSuffix, string engineParent)
    {
        var installRoot = Path.Combine("CustomLibrary", "Sunken Realms");
        var executable = CreateGame(Path.Combine(installRoot, projectSuffix.Replace('/', Path.DirectorySeparatorChar)), "Win64");
        Directory.CreateDirectory(Path.Combine(_root, installRoot, engineParent, "Engine"));

        var layout = UnsupportedGameLayout.Detect(executable);

        Assert.Equal("Sunken Realms", layout.DisplayName);
        Assert.Equal(Path.GetFullPath(Path.Combine(_root, installRoot, projectSuffix)), layout.ProjectPath);
        Assert.Equal(executable, layout.ExecutablePath);
    }

    [Theory]
    [InlineData("Win32", "Game.exe", true)]
    [InlineData("Win64", "CrashReportClient.exe", true)]
    [InlineData("Win64", "Game.exe", false)]
    public void Detect_RejectsInvalidLayouts(string platformFolder, string fileName, bool hasPaks)
    {
        var executable = CreateGame("InvalidProject", platformFolder, fileName);
        if (!hasPaks) Directory.Delete(Path.Combine(_root, "InvalidProject", "Content", "Paks"));
        Assert.Throws<InvalidOperationException>(() => UnsupportedGameLayout.Detect(executable));
    }

    [Fact]
    public void Detect_RejectsEngineTools()
    {
        var executable = CreateGame("Engine", "Win64");
        Assert.Throws<InvalidOperationException>(() => UnsupportedGameLayout.Detect(executable));
    }

    [Fact]
    public void Detect_RejectsMissingExecutable()
    {
        Assert.Throws<InvalidOperationException>(() => UnsupportedGameLayout.Detect(Path.Combine(_root, "Missing.exe")));
    }

    [Theory]
    [InlineData("Win64", "")]
    [InlineData("WinGDK", "")]
    [InlineData("WinGRTS", "UE5_Generic Ultra Plus v1.0.0/")]
    public void GenericZip_DeploysEveryEntryToActualLayout(string platformFolder, string wrapper)
    {
        var executable = CreateGame("ActualProject", platformFolder);
        var layout = UnsupportedGameLayout.Detect(executable);
        var payloads = new Dictionary<string, string>
        {
            ["Binaries/Win64/dwmapi.dll"] = "proxy",
            ["Binaries/Win64/ue4ss/UE4SS.dll"] = "ue4ss",
            ["Binaries/Win64/ue4ss/Mods/UltraPlusExtensions/scripts/config/UltraPlusConfig.ini"] = "config",
            ["Content/Paks/~mods/UltraPlus.pak"] = "pak",
            ["Content/Paks/~mods/UltraPlus.utoc"] = "utoc",
            ["Content/Paks/~mods/UltraPlus.ucas"] = "ucas"
        };
        using var stream = new MemoryStream();
        using (var zip = new ZipArchive(stream, ZipArchiveMode.Create, leaveOpen: true))
        {
            foreach (var payload in payloads)
            {
                using var writer = new StreamWriter(zip.CreateEntry(wrapper + payload.Key).Open());
                writer.Write(payload.Value);
            }
        }
        stream.Position = 0;
        using var archive = new ZipArchive(stream, ZipArchiveMode.Read);
        Assert.Equal(payloads.Count, archive.Entries.Count);
        foreach (var entry in archive.Entries)
        {
            var destination = ModArchivePathMapper.ResolveDestinationPath(
                entry.FullName, layout.ProjectPath, layout.ProjectPath, layout.ExecutablePath, false);
            Directory.CreateDirectory(Path.GetDirectoryName(destination)!);
            entry.ExtractToFile(destination);
        }
        foreach (var payload in payloads)
        {
            var relativePath = payload.Key.Replace("Binaries/Win64/", $"Binaries/{platformFolder}/");
            Assert.Equal(payload.Value, File.ReadAllText(Path.Combine(layout.ProjectPath, relativePath)));
        }
        if (platformFolder != "Win64")
            Assert.False(Directory.Exists(Path.Combine(layout.ProjectPath, "Binaries", "Win64")));
    }

    [Theory]
    [InlineData(4, "UE4_Generic")]
    [InlineData(5, "UE5_Generic")]
    [InlineData(0, "UE5_Generic")]
    [InlineData(99, "UE5_Generic")]
    public void GetModPrefix_UsesSelectedEngineWithLegacyDefault(int engineVersion, string expected)
    {
        Assert.Equal(expected, UnsupportedGameLayout.GetModPrefix(engineVersion));
    }

    [Fact]
    public void SavedEngineChoices_KeepGamesSeparateAndDefaultLegacyEntriesToUE5()
    {
        var first = UnsupportedGameLayout.Detect(CreateGame("First", "Win64"));
        var second = UnsupportedGameLayout.Detect(CreateGame("Second", "WinGDK"));
        var json = System.Text.Json.JsonSerializer.Serialize(new Dictionary<string, int>
        {
            [first.Key] = 4,
            [second.Key] = 5
        });
        var restored = System.Text.Json.JsonSerializer.Deserialize<Dictionary<string, int>>(json)!;

        Assert.Equal("UE4_Generic", UnsupportedGameLayout.GetModPrefix(restored[first.Key]));
        Assert.Equal("UE5_Generic", UnsupportedGameLayout.GetModPrefix(restored[second.Key]));
        restored.TryGetValue("LegacyGame", out var legacyEngine);
        Assert.Equal("UE5_Generic", UnsupportedGameLayout.GetModPrefix(legacyEngine));
    }

    [Theory]
    [InlineData("UE4_Generic Ultra Plus v1.0.0.zip", "GamePass", "UE4_Generic", true)]
    [InlineData("UE4_Generic Ultra Plus v1.0.0.zip", "Manual", "UE4_Generic", true)]
    [InlineData("UE4_Generic Ultra Plus v1.0.0.zip", "Steam", "UE4_Generic", true)]
    [InlineData("UE4_Generic Ultra Plus v1.0.0-gamepass.zip", "GamePass", "UE4_Generic", false)]
    [InlineData("UE5_Generic Ultra Plus v1.0.0.zip", "GamePass", "UE5_Generic", true)]
    [InlineData("UE5_Generic Ultra Plus v1.0.0.zip", "Manual", "UE5_Generic", true)]
    [InlineData("UE5_Generic Ultra Plus v1.0.0.zip", "Steam", "UE5_Generic", true)]
    [InlineData("Game Ultra Plus v1.0.0.zip", "GamePass", null, false)]
    [InlineData("Game Ultra Plus v1.0.0-gamepass.zip", "GamePass", null, true)]
    [InlineData("Game Ultra Plus v1.0.0-gamepass.zip", "Steam", null, false)]
    public void DownloadPolicy_UsesGenericArchiveAcrossStoresWithoutChangingSupportedGames(
        string fileName, string platform, string? prefix, bool expected)
    {
        Assert.Equal(expected, ModDownloadPlatformPolicy.Matches(fileName, platform, prefix));
    }

    private string CreateGame(string project, string platformFolder, string executableName = "Game-Shipping.exe")
    {
        var projectPath = Path.Combine(_root, project);
        var executableDirectory = Path.Combine(projectPath, "Binaries", platformFolder);
        Directory.CreateDirectory(executableDirectory);
        Directory.CreateDirectory(Path.Combine(projectPath, "Content", "Paks"));
        var executable = Path.Combine(executableDirectory, executableName);
        File.WriteAllText(executable, "test executable");
        return executable;
    }

    public void Dispose()
    {
        if (Directory.Exists(_root)) Directory.Delete(_root, recursive: true);
    }
}