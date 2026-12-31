using UltraPlusModManager.Models;
using UltraPlusModManager.Services;
using Xunit;

namespace UltraPlusModManager.Tests.Services;

public class SecurityAndDurabilityRegressionTests : IDisposable
{
    private readonly string _tempDir;

    public SecurityAndDurabilityRegressionTests()
    {
        _tempDir = Path.Combine(Path.GetTempPath(), $"RegressionTests_{Guid.NewGuid():N}");
        Directory.CreateDirectory(_tempDir);
    }

    public void Dispose()
    {
        if (Directory.Exists(_tempDir))
        {
            foreach (var file in Directory.GetFiles(_tempDir, "*", SearchOption.AllDirectories))
            {
                AtomicFile.ClearReadOnly(file);
            }
            Directory.Delete(_tempDir, recursive: true);
        }
    }

    [Theory]
    [InlineData("../../Windows/System32/evil.dll")]
    [InlineData(@"C:\Windows\System32\evil.dll")]
    [InlineData("/etc/passwd")]
    public void ModArchivePathMapper_RejectsTraversalAndRootedEntries(string maliciousEntry)
    {
        var gameRoot = Path.Combine(_tempDir, "Game");
        Assert.Throws<InvalidDataException>(() =>
            ModArchivePathMapper.ResolveDestinationPath(
                maliciousEntry,
                installRootPath: gameRoot,
                unrealProjectPath: null,
                executablePath: null,
                installRootOnly: true));
    }

    [Theory]
    [InlineData("../escape.asi")]
    [InlineData("../escape.addon64")]
    [InlineData("sub/../../escape.pak")]
    [InlineData(@"C:\evil.asi")]
    [InlineData(@"C:\evil.addon64")]
    [InlineData("/evil.pak")]
    public void AddonFilePlacement_RejectsPathTraversalAndAbsolutePaths(string maliciousEntry)
    {
        var pakDir = Path.Combine(_tempDir, "Paks", "~mods");
        var exeDir = Path.Combine(_tempDir, "Binaries", "Win64");
        Assert.Throws<InvalidDataException>(() =>
            AddonFilePlacement.ResolveDestinationPath(maliciousEntry, pakDir, exeDir));
    }

    [Fact]
    public void ArchiveInstallTransaction_ReplacesReadOnlyFileAndCleansCreatedDirsOnRollback()
    {
        var existingFile = Path.Combine(_tempDir, "existing.ini");
        File.WriteAllText(existingFile, "original");
        File.SetAttributes(existingFile, File.GetAttributes(existingFile) | FileAttributes.ReadOnly);

        var newNestedDir = Path.Combine(_tempDir, "CreatedDir", "Sub");
        var newNestedFile = Path.Combine(newNestedDir, "new.dll");

        using (var tx = new ArchiveInstallTransaction())
        {
            using (var modStream = new MemoryStream(System.Text.Encoding.UTF8.GetBytes("modified")))
                tx.WriteFile(existingFile, modStream);

            using (var newStream = new MemoryStream(System.Text.Encoding.UTF8.GetBytes("payload")))
                tx.WriteFile(newNestedFile, newStream);

            // Roll back on dispose (no Commit)
        }

        Assert.Equal("original", File.ReadAllText(existingFile));
        Assert.False(File.Exists(newNestedFile));
        Assert.False(Directory.Exists(Path.Combine(_tempDir, "CreatedDir")));
    }

    [Fact]
    public void UE4SSSignatureCleanup_SkipsTransactionBackupsAndDeletesReadOnlySignatures()
    {
        var sigDir = Path.Combine(_tempDir, "UE4SS_Signatures");
        Directory.CreateDirectory(sigDir);

        var staleSig = Path.Combine(sigDir, "stale.lua");
        File.WriteAllText(staleSig, "old");
        File.SetAttributes(staleSig, File.GetAttributes(staleSig) | FileAttributes.ReadOnly);

        var backupFile = Path.Combine(sigDir, "kept.lua.umm-backup-12345");
        File.WriteAllText(backupFile, "backup");

        var keptSig = Path.Combine(sigDir, "kept.lua");
        File.WriteAllText(keptSig, "new");

        UE4SSSignatureCleanup.SynchronizeSignatureDirectories(new[] { keptSig }, new PathResolutionService());

        Assert.False(File.Exists(staleSig));
        Assert.True(File.Exists(keptSig));
        Assert.True(File.Exists(backupFile));
    }

    [Theory]
    [InlineData("Launch & calc.bat")]
    [InlineData("Launch%PATH%.bat")]
    [InlineData("Launch^test.cmd")]
    [InlineData("Launch;dir.bat")]
    [InlineData(" Launch.bat")]
    public void LaunchScriptService_RejectsCmdMetacharactersInFileName(string badScript)
    {
        Assert.Throws<InvalidDataException>(() => LaunchScriptService.ValidateFileName(badScript));
    }

    [Theory]
    [InlineData("-dx12 & calc")]
    [InlineData("-arg %COMSPEC%")]
    [InlineData("-arg | whoami")]
    public void LaunchScriptService_RejectsCmdMetacharactersInArguments(string badArgs)
    {
        Assert.Throws<InvalidDataException>(() => LaunchScriptService.ValidateArguments(badArgs));
    }

    [Fact]
    public void SteamLaunchService_UrlEncodesSpecialCharactersInArguments()
    {
        var startInfo = SteamLaunchService.CreateStartInfo(
            executablePath: Path.Combine(_tempDir, "Game.exe"),
            knownAppId: "990080",
            arguments: "-dx12 -user=\"A & B\"");

        Assert.Equal("steam://rungameid/990080//-dx12%20-user%3D%22A%20%26%20B%22", startInfo.FileName);
    }

    [Fact]
    public void GamePresetLibraryService_CorruptJsonThrowsOnWriteInsteadOfWipingPresets()
    {
        var filePath = Path.Combine(_tempDir, "saved_game_presets.json");
        const string corruptContent = "{ this is corrupt user json";
        File.WriteAllText(filePath, corruptContent);

        var service = new GamePresetLibraryService(_tempDir);

        Assert.Throws<System.Text.Json.JsonException>(() =>
            service.SavePreset("Hogwarts", "Hogwarts Legacy", "MyPreset", "desc", new Dictionary<string, string> { ["Quality"] = "High" }));

        Assert.Equal(corruptContent, File.ReadAllText(filePath));
    }

    [Fact]
    public void PathResolutionService_TrailingSlashNonExistentAndConcurrentCallsAreSafe()
    {
        var service = new PathResolutionService();
        var missingWithTrailingSlash = Path.Combine(_tempDir, "does_not_exist") + Path.DirectorySeparatorChar;

        var resolved = service.ResolvePath(missingWithTrailingSlash);
        Assert.NotNull(resolved);
        Assert.Equal(service.NormalizePath(missingWithTrailingSlash), resolved, StringComparer.OrdinalIgnoreCase);

        var existingFile = Path.Combine(_tempDir, "sample.ini");
        File.WriteAllText(existingFile, "ok");

        Parallel.For(0, 32, _ =>
        {
            var r1 = service.ResolvePath(existingFile);
            var r2 = service.ResolvePath(missingWithTrailingSlash);
            Assert.NotNull(r1);
            Assert.NotNull(r2);
        });
    }

    [Fact]
    public void DataPersistenceService_ClearCachePreservesDurableUserData()
    {
        var service = new DataPersistenceService(_tempDir);

        var durableFiles = new[]
        {
            "saved_game_presets.json",
            "preferences.json",
            "install_registry.json",
            "addon_registry.json",
            "console_preferences.json",
            "manual_games.json"
        };
        foreach (var file in durableFiles)
            File.WriteAllText(Path.Combine(_tempDir, file), "{\"keep\":true}");

        var cacheFile = Path.Combine(_tempDir, "gamedata.json");
        File.WriteAllText(cacheFile, "{}");
        var detectedCacheFile = Path.Combine(_tempDir, "detected_games_cache.json");
        File.WriteAllText(detectedCacheFile, "{}");
        var thumbDir = Path.Combine(_tempDir, "Thumbnails");
        Directory.CreateDirectory(thumbDir);
        File.WriteAllText(Path.Combine(thumbDir, "game.jpg"), "img");

        service.ClearCache();

        foreach (var file in durableFiles)
            Assert.True(File.Exists(Path.Combine(_tempDir, file)), $"Durable file '{file}' should survive ClearCache()");
        Assert.False(File.Exists(cacheFile));
        Assert.False(File.Exists(detectedCacheFile));
        Assert.False(Directory.Exists(thumbDir));
    }

    [Fact]
    public void GamePlatformDetection_DetectsGamePassFromExecutableAndForwardSlashes()
    {
        var gameRoot = Path.Combine(_tempDir, "XboxGame", "Content");
        var exeDir = Path.Combine(gameRoot, "Game", "Binaries", "WinGDK");
        Directory.CreateDirectory(exeDir);
        File.WriteAllText(Path.Combine(gameRoot, "MicrosoftGame.config"), "<Game/>");
        var exePath = Path.Combine(exeDir, "Game-WinGDK-Shipping.exe");
        File.WriteAllText(exePath, "");

        Assert.Equal("GamePass", GamePlatformDetection.Detect(exePath, "Manual"));
        Assert.Equal("Steam", GamePlatformDetection.Detect("C:/SteamLibrary/steamapps/common/Game/Game.exe", "Manual"));
        Assert.Equal("GOG", GamePlatformDetection.Detect(@"D:\GOG Games\Cyberpunk 2077\bin\x64\Cyberpunk2077.exe", "Manual"));
    }

    [Fact]
    public void ConfigSetting_NormalizeNumericString_HandlesZeroAndNegativeStepsSafely()
    {
        Assert.Equal("1.5", ConfigSetting.NormalizeNumericString("1.50000", 0));
        Assert.Equal("1.5", ConfigSetting.NormalizeNumericString("1.50000", -0.1));
        Assert.Equal("0.25", ConfigSetting.NormalizeNumericString("0.2500001", 0.05));
    }

    [Fact]
    public void ConfigSetting_DisplayOptions_CachesEnumAndDeduplicatesNumericRange()
    {
        var enumSetting = new ConfigSetting
        {
            Type = "enum",
            Options = new[] { "off", "low", "high" }
        };
        Assert.Same(enumSetting.Options, enumSetting.DisplayOptions);

        var numericSetting = new ConfigSetting
        {
            Type = "numeric",
            ValueType = "float",
            Min = -1,
            Max = 1,
            Step = 0.5,
            DefaultValue = "-1",
            Description = "Use -1 for automatic"
        };
        var first = numericSetting.DisplayOptions;
        var second = numericSetting.DisplayOptions;
        Assert.Same(first, second);
        Assert.Equal(new[] { "-1", "-0.5", "0", "0.5", "1" }, first);

        var badStep = new ConfigSetting
        {
            Type = "numeric",
            Min = 0,
            Max = 10,
            Step = 0
        };
        Assert.Empty(badStep.DisplayOptions);
    }

    [Theory]
    [InlineData("2.0.8.0", "2.0.8.0", false)]
    [InlineData("2.0.8", "2.0.8.0", false)]
    [InlineData("2.0.8.0", "2.0.8", false)]
    [InlineData("2.0.9.0", "2.0.8.0", true)]
    [InlineData("2.0.9", "2.0.8.0", true)]
    [InlineData("2.0.7.9", "2.0.8.0", false)]
    [InlineData("v2.1.0-beta", "2.0.8.0", true)]
    public void UpdateService_IsNewerAppVersion_NormalizesThreeAndFourPartVersions(string remote, string current, bool expected)
    {
        Assert.Equal(expected, UpdateService.IsNewerAppVersion(remote, Version.Parse(current)));
    }
}
