using System.Text.Json;
using UltraPlusModManager.Models;
using Xunit;

namespace UltraPlusModManager.Tests.Services;

public class GenericModOverrideTests
{
    [Fact]
    public void ExistingPreferencesDefaultToAutomatic()
    {
        Assert.Empty(JsonSerializer.Deserialize<UserPreferences>("{}")!.GenericModOverrides);
    }

    [Theory]
    [InlineData(4)]
    [InlineData(5)]
    public void OverrideRoundTripsByOriginalGameIdentity(int engine)
    {
        var preferences = new UserPreferences();
        preferences.GenericModOverrides["OriginalGame"] = new GenericModOverride
        {
            EngineVersion = engine,
            ExecutablePath = @"C:\Games\Project\Binaries\Win64\Game.exe"
        };
        var reloaded = JsonSerializer.Deserialize<UserPreferences>(JsonSerializer.Serialize(preferences))!;
        var entry = Assert.Single(reloaded.GenericModOverrides);
        Assert.Equal("OriginalGame", entry.Key);
        Assert.Equal(engine, entry.Value.EngineVersion);
        Assert.Equal(preferences.GenericModOverrides["OriginalGame"].ExecutablePath, entry.Value.ExecutablePath);
        reloaded.GenericModOverrides.Remove("OriginalGame");
        Assert.Empty(JsonSerializer.Deserialize<UserPreferences>(JsonSerializer.Serialize(reloaded))!.GenericModOverrides);
    }
}