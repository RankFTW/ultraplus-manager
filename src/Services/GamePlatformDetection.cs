using System;
using System.IO;

namespace UltraPlusModManager.Services
{
    public static class GamePlatformDetection
    {
        public static string Detect(string path, string fallbackPlatform)
        {
            if (string.IsNullOrWhiteSpace(path)) return fallbackPlatform;

            // A library's location/name is not evidence that an individual game is Xbox.
            if (File.Exists(Path.Combine(path, "MicrosoftGame.config")) ||
                File.Exists(Path.Combine(path, "Content", "MicrosoftGame.config")) ||
                File.Exists(Path.Combine(path, "Content", "GameLaunchHelper.exe")))
            {
                return "GamePass";
            }

            if (path.Contains(@"steamapps\common", StringComparison.OrdinalIgnoreCase)) return "Steam";
            if (path.Contains("Epic Games", StringComparison.OrdinalIgnoreCase)) return "Epic";
            if (path.Contains("GOG Galaxy", StringComparison.OrdinalIgnoreCase)) return "GOG";
            if (path.Contains("EA Games", StringComparison.OrdinalIgnoreCase)) return "EA";
            if (path.Contains("Ubisoft", StringComparison.OrdinalIgnoreCase)) return "Ubisoft";
            return fallbackPlatform;
        }
    }
}