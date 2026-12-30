using System.Text.Json;
using UltraPlusModManager.Services;
using Xunit;

namespace UltraPlusModManager.Tests.Services;

public class NewSettingsTrackerTests
{
    [Fact]
    public void FirstLoadCreatesBaselineWithoutFlaggingExistingSettings()
    {
        var tracker = new NewSettingsTracker(new());
        Assert.True(tracker.Observe("Game", new[] { "Old" }));
        Assert.False(tracker.IsNew("Game", "Old"));
        Assert.False(tracker.Observe("Game", new[] { "OLD" }));
    }

    [Fact]
    public void UpdateAddsNewKeysAndRetainsThemAcrossRefreshes()
    {
        var tracker = new NewSettingsTracker(new());
        tracker.Observe("Game", new[] { "Old" });
        Assert.True(tracker.Observe("Game", new[] { "Old", "Added" }));
        Assert.True(tracker.IsNew("game", "ADDED"));
        Assert.False(tracker.IsNew("Game", "Old"));
        Assert.False(tracker.Observe("Game", new[] { "Old", "Added" }));
        Assert.True(tracker.IsNew("Game", "Added"));
        tracker.Observe("OtherGame", new[] { "Old", "Added" });
        Assert.False(tracker.IsNew("OtherGame", "Added"));
        tracker.Dismiss("Game");
        tracker.Observe("Game", new[] { "Old", "Added" });
        Assert.False(tracker.IsNew("Game", "Added"));
    }

    [Fact]
    public void PersistedBaselineDoesNotShowSameAdditionNextSession()
    {
        var tracker = new NewSettingsTracker(new());
        tracker.Observe("Game", new[] { "Old" });
        tracker.Observe("Game", new[] { "Old", "Added" });
        var saved = JsonSerializer.Deserialize<Dictionary<string, HashSet<string>>>(JsonSerializer.Serialize(tracker.KnownSettings))!;
        var nextSession = new NewSettingsTracker(saved);
        nextSession.Observe("Game", new[] { "Old", "Added", "NextUpdate" });
        Assert.False(nextSession.IsNew("Game", "Added"));
        Assert.True(nextSession.IsNew("Game", "NextUpdate"));
    }

    [Fact]
    public void EmptyLoadsDoNotEraseBaselineAndRemovedKeysLeaveGroup()
    {
        var tracker = new NewSettingsTracker(new());
        tracker.Observe("Game", new[] { "Old" });
        tracker.Observe("Game", new[] { "Old", "Added" });
        Assert.False(tracker.Observe("Game", Array.Empty<string>()));
        Assert.Equal(2, tracker.KnownSettings["Game"].Count);
        tracker.Observe("Game", new[] { "Old" });
        Assert.False(tracker.IsNew("Game", "Added"));
    }
}