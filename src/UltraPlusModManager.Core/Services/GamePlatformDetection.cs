using System;
using System.IO;

namespace UltraPlusModManager.Services
{
    public static class GamePlatformDetection
    {
        public static string Detect(string path, string fallbackPlatform)
        {
            if (string.IsNullOrWhiteSpace(path)) return fallbackPlatform;

            // When given an executable path (e.g. ...\Content\Game\Binaries\WinGDK\Game.exe),
            // walk up within the game directory to check for installation-level GamePass markers.
            var checkDir = File.Exists(path) ? Path.GetDirectoryName(path) : path;
            if (!string.IsNullOrEmpty(checkDir))
            {
                if (HasGamePassMarker(checkDir))
                    return "GamePass";

                if (File.Exists(path))
                {
                    var current = Path.GetDirectoryName(checkDir);
                    for (var depth = 0; depth < 4 && !string.IsNullOrEmpty(current); depth++)
                    {
                        if (File.Exists(Path.Combine(current, "MicrosoftGame.config")) ||
                            File.Exists(Path.Combine(current, "GameLaunchHelper.exe")))
                        {
                            return "GamePass";
                        }
                        current = Path.GetDirectoryName(current);
                    }
                }
            }

            var normalized = path.Replace('/', '\\');
            if (normalized.Contains(@"steamapps\common", StringComparison.OrdinalIgnoreCase)) return "Steam";
            if (normalized.Contains("Epic Games", StringComparison.OrdinalIgnoreCase)) return "Epic";
            if (normalized.Contains("GOG Galaxy", StringComparison.OrdinalIgnoreCase) ||
                normalized.Contains("GOG Games", StringComparison.OrdinalIgnoreCase)) return "GOG";
            if (normalized.Contains("EA Games", StringComparison.OrdinalIgnoreCase)) return "EA";
            if (normalized.Contains("Ubisoft", StringComparison.OrdinalIgnoreCase)) return "Ubisoft";
            return fallbackPlatform;
        }

        private static bool HasGamePassMarker(string directory) =>
            File.Exists(Path.Combine(directory, "MicrosoftGame.config")) ||
            File.Exists(Path.Combine(directory, "Content", "MicrosoftGame.config")) ||
            File.Exists(Path.Combine(directory, "Content", "GameLaunchHelper.exe"));
    }
}