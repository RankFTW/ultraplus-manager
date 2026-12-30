#nullable enable
using System;

namespace UltraPlusModManager.Services
{
    public static class ModDownloadPlatformPolicy
    {
        public static bool Matches(string fileName, string? platform, string? modFilenamePrefix)
        {
            // The generic archive is shared across stores; deployment follows the real executable.
            var requiresGamePassArchive = platform == "GamePass" &&
                !string.Equals(modFilenamePrefix, UnsupportedGameLayout.ModPrefix, StringComparison.OrdinalIgnoreCase) &&
                !string.Equals(modFilenamePrefix, UnsupportedGameLayout.UE4ModPrefix, StringComparison.OrdinalIgnoreCase);
            return fileName.Contains("gamepass", StringComparison.OrdinalIgnoreCase) == requiresGamePassArchive;
        }
    }
}