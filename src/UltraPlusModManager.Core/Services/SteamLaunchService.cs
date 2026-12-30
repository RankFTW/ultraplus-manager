using System;
using System.Diagnostics;
using System.IO;

namespace UltraPlusModManager.Services
{
    public static class SteamLaunchService
    {
        public static ProcessStartInfo CreateStartInfo(string executablePath, string knownAppId, string arguments)
        {
            var appId = SteamManifestIndex.IsValidAppId(knownAppId)
                ? knownAppId
                : SteamManifestIndex.FindAppIdForPath(executablePath);

            if (SteamManifestIndex.IsValidAppId(appId))
            {
                var safeArgs = string.IsNullOrEmpty(arguments)
                    ? string.Empty
                    : Uri.EscapeDataString(arguments);
                return new ProcessStartInfo
                {
                    FileName = string.IsNullOrEmpty(safeArgs)
                        ? $"steam://rungameid/{appId}"
                        : $"steam://rungameid/{appId}//{safeArgs}",
                    UseShellExecute = true
                };
            }

            if (string.IsNullOrWhiteSpace(executablePath) || !File.Exists(executablePath))
                throw new InvalidOperationException("No Steam App ID or existing game executable could be found. Select the game executable again using the game path override.");

            return new ProcessStartInfo
            {
                FileName = executablePath,
                WorkingDirectory = Path.GetDirectoryName(executablePath),
                Arguments = arguments ?? string.Empty,
                UseShellExecute = true
            };
        }
    }
}