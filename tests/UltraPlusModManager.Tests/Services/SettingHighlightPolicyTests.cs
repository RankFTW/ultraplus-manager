using System.Text.Json;
using UltraPlusModManager.Models;
using UltraPlusModManager.Services;
using Xunit;

namespace UltraPlusModManager.Tests.Services;

public class SettingHighlightPolicyTests
{
    [Theory]
    [InlineData("1", "1.000", false)]
    [InlineData("1e0", "1", false)]
    [InlineData(" ON ", "on", false)]
    [InlineData("0.5", "1", true)]
    [InlineData("off", "on", true)]
    [InlineData("game", "-1", true)]
    [InlineData("1", null, false)]
    [InlineData("1", "", false)]
    public void ComparesDefaultValues(string value, string? baseline, bool expected)
    {
        Assert.Equal(expected, SettingHighlightPolicy.DiffersFromDefault(value, baseline!));
    }

    [Theory]
    [InlineData(-1, -1)]
    [InlineData(5, 5)]
    [InlineData(10, 10)]
    [InlineData(30, 30)]
    [InlineData(60, 60)]
    [InlineData(120, 120)]
    [InlineData(0, 30)]
    [InlineData(-2, 30)]
    [InlineData(int.MaxValue, 30)]
    public void ValidatesDuration(int input, int expected)
    {
        Assert.Equal(expected, SettingHighlightPolicy.NormalizeDuration(input));
    }

    [Fact]
    public void PreferencesDefaultAndAlwaysRoundTrip()
    {
        Assert.Equal(30, JsonSerializer.Deserialize<UserPreferences>("{}")!.SettingHighlightDurationSeconds);
        var preferences = new UserPreferences { SettingHighlightDurationSeconds = -1 };
        Assert.Equal(-1, JsonSerializer.Deserialize<UserPreferences>(JsonSerializer.Serialize(preferences))!.SettingHighlightDurationSeconds);
    }
}