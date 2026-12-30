using System;

namespace UltraPlusModManager.Services
{
    public static class PresetNameAlias
    {
        public const string DefaultsStorageName = "uplus_defaults";
        public const string RecommendedDisplayName = "uplus_recommended";

        public static string ToDisplayName(string presetName)
        {
            return string.Equals(presetName, DefaultsStorageName, StringComparison.OrdinalIgnoreCase)
                ? RecommendedDisplayName
                : presetName;
        }

        public static string ToStorageName(string presetName)
        {
            return string.Equals(presetName, RecommendedDisplayName, StringComparison.OrdinalIgnoreCase)
                ? DefaultsStorageName
                : presetName;
        }

        public static bool IsReservedBuiltInName(string presetName)
        {
            return string.Equals(presetName, DefaultsStorageName, StringComparison.OrdinalIgnoreCase) ||
                   string.Equals(presetName, RecommendedDisplayName, StringComparison.OrdinalIgnoreCase);
        }
    }
}