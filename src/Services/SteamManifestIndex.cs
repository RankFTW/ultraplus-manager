using System;
using System.Collections.Generic;
using System.IO;
using System.Text.RegularExpressions;

namespace UltraPlusModManager.Services
{
    /// <summary>
    /// Builds a single lookup of Steam install directories to app IDs so detection does not
    /// reread every ACF manifest for each supported game found in a library.
    /// </summary>
    public static class SteamManifestIndex
    {
        private static readonly Regex InstallDirectoryPattern = new(
            @"""installdir""\s+""([^""]+)""",
            RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

        public static IReadOnlyDictionary<string, string> LoadAppIdsByInstallDirectory(
            string steamAppsDirectory)
        {
            var appIdsByInstallDirectory = new Dictionary<string, string>(
                StringComparer.OrdinalIgnoreCase);

            if (string.IsNullOrWhiteSpace(steamAppsDirectory) ||
                !Directory.Exists(steamAppsDirectory))
            {
                return appIdsByInstallDirectory;
            }

            string[] manifestPaths;
            try
            {
                manifestPaths = Directory.GetFiles(
                    steamAppsDirectory,
                    "appmanifest_*.acf",
                    SearchOption.TopDirectoryOnly);
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                return appIdsByInstallDirectory;
            }

            foreach (var manifestPath in manifestPaths)
            {
                try
                {
                    var manifest = File.ReadAllText(manifestPath);
                    var installDirectoryMatch = InstallDirectoryPattern.Match(manifest);
                    if (!installDirectoryMatch.Success) continue;

                    var installDirectory = installDirectoryMatch.Groups[1].Value.Trim();
                    var fileName = Path.GetFileNameWithoutExtension(manifestPath);
                    const string manifestPrefix = "appmanifest_";
                    if (string.IsNullOrEmpty(installDirectory) ||
                        !fileName.StartsWith(manifestPrefix, StringComparison.OrdinalIgnoreCase))
                    {
                        continue;
                    }

                    var appId = fileName.Substring(manifestPrefix.Length);
                    if (appId.Length > 0)
                        appIdsByInstallDirectory[installDirectory] = appId;
                }
                catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
                {
                    // A damaged or locked manifest must not prevent other libraries from loading.
                }
            }

            return appIdsByInstallDirectory;
        }
    }
}
