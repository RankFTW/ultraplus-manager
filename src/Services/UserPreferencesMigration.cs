using System;
using UltraPlusModManager.Models;

namespace UltraPlusModManager.Services
{
    public static class UserPreferencesMigration
    {
        private const int FullViewDefaultMigrationVersion = 1;

        public static bool Apply(UserPreferences preferences)
        {
            ArgumentNullException.ThrowIfNull(preferences);

            var changed = false;

            if (string.IsNullOrWhiteSpace(preferences.LastSelectedGameKey)
                && !string.IsNullOrWhiteSpace(preferences.DefaultGameKey))
            {
                preferences.LastSelectedGameKey = preferences.DefaultGameKey;
                preferences.DefaultGameKey = null;
                changed = true;
            }

            // Existing preference files do not contain this version marker. Force Full once,
            // persist the marker, and preserve all subsequent user-selected modes.
            if (preferences.ConfigViewModeMigrationVersion < FullViewDefaultMigrationVersion)
            {
                preferences.ConfigViewMode = "Full";
                preferences.ConfigViewModeMigrationVersion = FullViewDefaultMigrationVersion;
                changed = true;
            }

            return changed;
        }
    }
}