using UltraPlusModManager.Services;
using Xunit;

namespace UltraPlusModManager.Tests.Services;

public sealed class GamePresetLibraryServiceTests : IDisposable
{
    private readonly string _storageDirectory = Path.Combine(
        Path.GetTempPath(),
        $"GamePresetLibraryServiceTests_{Guid.NewGuid():N}");

    public GamePresetLibraryServiceTests()
    {
        Directory.CreateDirectory(_storageDirectory);
    }

    public void Dispose()
    {
        if (Directory.Exists(_storageDirectory))
            Directory.Delete(_storageDirectory, recursive: true);
    }

    [Fact]
    public void SavePreset_PersistsDescriptionAndSettingsAcrossInstances()
    {
        var service = new GamePresetLibraryService(_storageDirectory);
        service.SavePreset(
            "GameA",
            "Game A",
            "Quality OLED",
            "Balanced settings for the living-room display.",
            new Dictionary<string, string> { ["Denoiser"] = "high", ["Bloom"] = "0.2" });

        var reloadedService = new GamePresetLibraryService(_storageDirectory);
        var preset = Assert.Single(reloadedService.GetPresets("GameA"));

        Assert.Equal("Game A", preset.GameDisplayName);
        Assert.Equal("Quality OLED", preset.Name);
        Assert.Equal("Balanced settings for the living-room display.", preset.Description);
        Assert.Equal("high", preset.Settings["Denoiser"]);
        Assert.Equal("0.2", preset.Settings["Bloom"]);
        Assert.NotEqual(default, preset.CreatedAtUtc);
        Assert.NotEqual(default, preset.UpdatedAtUtc);
    }

    [Fact]
    public void GetPresets_ReturnsOnlyRequestedGame()
    {
        var service = new GamePresetLibraryService(_storageDirectory);
        service.SavePreset("GameA", "Game A", "Desktop", "", Settings("High"));
        service.SavePreset("GameB", "Game B", "Handheld", "", Settings("Low"));

        var gameAPreset = Assert.Single(service.GetPresets("gamea"));

        Assert.Equal("Desktop", gameAPreset.Name);
        Assert.Equal("High", gameAPreset.Settings["Quality"]);
    }

    [Fact]
    public void GetAllPresets_ReturnsPresetsForEveryGameAsDefensiveCopies()
    {
        var service = new GamePresetLibraryService(_storageDirectory);
        service.SavePreset("GameB", "Game B", "Handheld", "", Settings("Low"));
        service.SavePreset("GameA", "Game A", "Desktop", "", Settings("High"));

        var presets = service.GetAllPresets();

        Assert.Collection(
            presets,
            preset => Assert.Equal("GameA", preset.GameKey),
            preset => Assert.Equal("GameB", preset.GameKey));

        presets[0].Settings["Quality"] = "Changed";
        Assert.Equal("High", service.GetPreset("GameA", "Desktop")!.Settings["Quality"]);
    }

    [Fact]
    public void SavePreset_WithSameGameAndName_ReplacesValuesAndKeepsCreationTime()
    {
        var service = new GamePresetLibraryService(_storageDirectory);
        var original = service.SavePreset("GameA", "Game A", "Desktop", "Old", Settings("Medium"));

        var replaced = service.SavePreset("gamea", "Game A Renamed", "desktop", "New", Settings("Epic"));

        Assert.Single(service.GetPresets("GameA"));
        Assert.Equal(original.CreatedAtUtc, replaced.CreatedAtUtc);
        Assert.Equal("New", replaced.Description);
        Assert.Equal("Epic", replaced.Settings["Quality"]);
        Assert.Equal("Game A Renamed", replaced.GameDisplayName);
    }

    [Fact]
    public void DeletePreset_RemovesOnlyMatchingGameEntry()
    {
        var service = new GamePresetLibraryService(_storageDirectory);
        service.SavePreset("GameA", "Game A", "Shared Name", "", Settings("High"));
        service.SavePreset("GameB", "Game B", "Shared Name", "", Settings("Low"));

        Assert.True(service.DeletePreset("gamea", "shared name"));
        Assert.Empty(service.GetPresets("GameA"));
        Assert.Single(service.GetPresets("GameB"));
        Assert.False(service.DeletePreset("GameA", "Shared Name"));
    }

    [Fact]
    public void GetPreset_ReturnsDefensiveCopy()
    {
        var service = new GamePresetLibraryService(_storageDirectory);
        service.SavePreset("GameA", "Game A", "Desktop", "", Settings("High"));

        var firstRead = service.GetPreset("GameA", "Desktop")!;
        firstRead.Settings["Quality"] = "Low";

        Assert.Equal("High", service.GetPreset("GameA", "Desktop")!.Settings["Quality"]);
    }

    [Fact]
    public void RemovingGameDirectory_DoesNotRemoveSavedPresets()
    {
        var gameDirectory = Path.Combine(Path.GetTempPath(), $"PresetGame_{Guid.NewGuid():N}");
        Directory.CreateDirectory(gameDirectory);
        File.WriteAllText(Path.Combine(gameDirectory, "UltraPlusConfig.ini"), "Quality=High");

        var service = new GamePresetLibraryService(_storageDirectory);
        service.SavePreset("GameA", "Game A", "Desktop", "Survives uninstall", Settings("High"));

        Directory.Delete(gameDirectory, recursive: true);

        var preset = Assert.Single(new GamePresetLibraryService(_storageDirectory).GetPresets("GameA"));
        Assert.Equal("Survives uninstall", preset.Description);
        Assert.Equal("High", preset.Settings["Quality"]);
    }

    [Theory]
    [InlineData("")]
    [InlineData("   ")]
    [InlineData("uplus_defaults")]
    [InlineData("uplus_recommended")]
    [InlineData("two\nlines")]
    [InlineData("💾 Save Preset...")]
    public void ValidatePresetName_RejectsInvalidOrReservedNames(string name)
    {
        Assert.NotNull(GamePresetLibraryService.ValidatePresetName(name));
    }

    [Theory]
    [InlineData("Living Room / OLED")]
    [InlineData("CON")]
    [InlineData("Quality: High")]
    public void ValidatePresetName_AllowsNamesThatDoNotNeedToBeFileSafe(string name)
    {
        Assert.Null(GamePresetLibraryService.ValidatePresetName(name));
    }

    [Fact]
    public void ImportPresetIfMissing_DoesNotOverwriteExistingPreset()
    {
        var service = new GamePresetLibraryService(_storageDirectory);
        service.SavePreset("GameA", "Game A", "Desktop", "User description", Settings("Epic"));

        var imported = service.ImportPresetIfMissing(
            "GameA", "Game A", "desktop", "Legacy description", Settings("Low"));

        var preset = Assert.Single(service.GetPresets("GameA"));
        Assert.False(imported);
        Assert.Equal("User description", preset.Description);
        Assert.Equal("Epic", preset.Settings["Quality"]);
    }

    [Fact]
    public void GetAvailablePresetNames_PreservesInstalledOrderAndAppendsOnlyCurrentGamePresets()
    {
        var service = new GamePresetLibraryService(_storageDirectory);
        service.SavePreset("GameA", "Game A", "OLED", "", Settings("High"));
        service.SavePreset("GameA", "Game A", "Desktop", "", Settings("Medium"));
        service.SavePreset("GameB", "Game B", "Handheld", "", Settings("Low"));

        var names = service.GetAvailablePresetNames("gamea", new[] { "uplus_recommended", "low", "epic" });

        Assert.Equal(new[] { "uplus_recommended", "low", "epic", "Desktop", "OLED" }, names);
    }

    [Fact]
    public void GetAvailablePresetNames_DeduplicatesNamesIgnoringCaseAndKeepsSavedValuesAccessible()
    {
        var service = new GamePresetLibraryService(_storageDirectory);
        service.SavePreset("GameA", "Game A", "Desktop", "", Settings("Epic"));

        var name = Assert.Single(service.GetAvailablePresetNames("GameA", new[] { "desktop", "DESKTOP" }));

        Assert.Equal("Epic", service.GetPreset("GameA", name)!.Settings["Quality"]);
    }

    [Fact]
    public void GetAvailablePresetNames_ReflectsSavesAndDeletesWithoutInstalledFiles()
    {
        var service = new GamePresetLibraryService(_storageDirectory);
        Assert.Empty(service.GetAvailablePresetNames("GameA", Array.Empty<string>()));

        service.SavePreset("GameA", "Game A", "Living Room / OLED", "", Settings("High"));
        Assert.Equal("Living Room / OLED", Assert.Single(service.GetAvailablePresetNames("GameA", Array.Empty<string>())));

        Assert.True(service.DeletePreset("GameA", "Living Room / OLED"));
        Assert.Empty(service.GetAvailablePresetNames("GameA", Array.Empty<string>()));
    }

    [Fact]
    public void Hotkey_PersistsThroughReloadReplacementAndClear()
    {
        var service = new GamePresetLibraryService(_storageDirectory);
        service.SavePreset("GameA", "Game A", "Desktop", "", Settings("High"));
        service.SetHotkey("gamea", "desktop", 6, 0x70);
        service.SavePreset("GameA", "Game A", "Desktop", "Updated", Settings("Low"));

        var reloaded = new GamePresetLibraryService(_storageDirectory);
        var preset = Assert.Single(reloaded.GetAllPresets());
        Assert.Equal(6u, preset.HotkeyModifiers);
        Assert.Equal(0x70u, preset.HotkeyKey);
        Assert.Equal(0x70u, preset.Clone().HotkeyKey);

        reloaded.SetHotkey("GameA", "Desktop", 6, 0);
        Assert.Equal(0u, service.GetPreset("GameA", "Desktop")!.HotkeyModifiers);
        Assert.Equal(0u, service.GetPreset("GameA", "Desktop")!.HotkeyKey);
    }

    [Fact]
    public void Hotkey_AllowsSharedBindingAcrossGamesButRejectsDuplicatesWithinGame()
    {
        var service = new GamePresetLibraryService(_storageDirectory);
        service.SavePreset("GameA", "Game A", "Desktop", "", Settings("High"));
        service.SavePreset("GameB", "Game B", "Desktop", "", Settings("Low"));
        service.SetHotkey("GameA", "Desktop", 2, 0x70);
        service.SetHotkey("GameB", "Desktop", 2, 0x70);
        Assert.Equal(0x70u, service.GetPreset("GameB", "Desktop")!.HotkeyKey);
        service.SavePreset("gamea", "Game A", "OLED", "", Settings("High"));
        Assert.Throws<ArgumentException>(() => service.SetHotkey("GAMEA", "OLED", 2, 0x70));
        Assert.Equal(0u, service.GetPreset("GameA", "OLED")!.HotkeyKey);
        service.SetHotkey("GameA", "Desktop", 2, 0x70);
        service.SetHotkey("GameA", "Desktop", 0, 0);
        Assert.Equal(0x70u, service.GetPreset("GameB", "Desktop")!.HotkeyKey);
    }

    [Theory]
    [InlineData(0u, 0x41u)]
    [InlineData(4u, 0x41u)]
    [InlineData(2u, 0x11u)]
    [InlineData(2u, 0x7Bu)]
    [InlineData(10u, 0x41u)]
    public void Hotkey_RejectsUnsafeOrUnsupportedKeys(uint modifiers, uint key)
    {
        var service = new GamePresetLibraryService(_storageDirectory);
        service.SavePreset("GameA", "Game A", "Desktop", "", Settings("High"));
        Assert.Throws<ArgumentException>(() => service.SetHotkey("GameA", "Desktop", modifiers, key));
        Assert.Equal(0u, service.GetPreset("GameA", "Desktop")!.HotkeyKey);
    }

    [Fact]
    public void Hotkey_AllowsAllNumpadDigitsAndOperators()
    {
        var service = new GamePresetLibraryService(_storageDirectory);
        service.SavePreset("GameA", "Game A", "Desktop", "", Settings("High"));

        for (uint key = 0x60; key <= 0x6F; key++)
        {
            service.SetHotkey("GameA", "Desktop", 2, key);
            Assert.Equal(key, service.GetPreset("GameA", "Desktop")!.HotkeyKey);
            Assert.True(GamePresetLibraryService.IsSupportedHotkey(1, key));
            Assert.False(GamePresetLibraryService.IsSupportedHotkey(0, key));
        }
    }

    private static Dictionary<string, string> Settings(string quality) =>
        new(StringComparer.OrdinalIgnoreCase) { ["Quality"] = quality };
}