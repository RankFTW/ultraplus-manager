using UltraPlusModManager.Models;
using UltraPlusModManager.Services;
using Xunit;

namespace UltraPlusModManager.Tests.Services
{
    public class UserPreferencesMigrationTests
    {
        [Fact]
        public void Apply_PreexistingCompactPreference_ForcesFullViewOnce()
        {
            var preferences = new UserPreferences
            {
                ConfigViewMode = "Compact",
                ConfigViewModeMigrationVersion = 0
            };

            var changed = UserPreferencesMigration.Apply(preferences);

            Assert.True(changed);
            Assert.Equal("Full", preferences.ConfigViewMode);
            Assert.Equal(1, preferences.ConfigViewModeMigrationVersion);
        }

        [Fact]
        public void Apply_CompletedMigration_PreservesSubsequentCompactChoice()
        {
            var preferences = new UserPreferences
            {
                ConfigViewMode = "Compact",
                ConfigViewModeMigrationVersion = 1
            };

            var changed = UserPreferencesMigration.Apply(preferences);

            Assert.False(changed);
            Assert.Equal("Compact", preferences.ConfigViewMode);
        }

        [Fact]
        public void Apply_LegacyDefaultGame_MigratesAlongsideViewMode()
        {
            var preferences = new UserPreferences
            {
                DefaultGameKey = "ExampleGame"
            };

            var changed = UserPreferencesMigration.Apply(preferences);

            Assert.True(changed);
            Assert.Equal("ExampleGame", preferences.LastSelectedGameKey);
            Assert.Null(preferences.DefaultGameKey);
            Assert.Equal("Full", preferences.ConfigViewMode);
        }
    }
}