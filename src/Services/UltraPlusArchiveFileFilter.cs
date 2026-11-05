#nullable enable

using System;

namespace UltraPlusModManager.Services
{
    /// <summary>
    /// Identifies Ultra+-owned archive files that must still be installed when the
    /// user supplies and manages the UE4SS runtime themselves.
    /// </summary>
    public static class UltraPlusArchiveFileFilter
    {
        private static readonly string[] UltraPlusModDirectories =
        {
            "UltraPlusExtensions",
            "UObjectCacheMod"
        };

        public static bool ShouldInstallWithUserManagedUE4SS(string archivePath, string? launchScript = null)
        {
            if (string.IsNullOrWhiteSpace(archivePath)) return false;

            var normalizedPath = archivePath.Replace('\\', '/');

            if (!string.IsNullOrWhiteSpace(launchScript))
            {
                LaunchScriptService.ValidateFileName(launchScript);
                var fileName = normalizedPath.Substring(normalizedPath.LastIndexOf('/') + 1);
                if (fileName.Equals(launchScript, StringComparison.OrdinalIgnoreCase)) return true;
            }

            foreach (var modDirectory in UltraPlusModDirectories)
            {
                if (normalizedPath.Contains(
                        $"/Mods/{modDirectory}/",
                        StringComparison.OrdinalIgnoreCase) ||
                    normalizedPath.EndsWith(
                        $"/Mods/{modDirectory}",
                        StringComparison.OrdinalIgnoreCase) ||
                    normalizedPath.StartsWith(
                        $"Mods/{modDirectory}/",
                        StringComparison.OrdinalIgnoreCase))
                {
                    return true;
                }
            }

            var isPackageFile =
                normalizedPath.EndsWith(".pak", StringComparison.OrdinalIgnoreCase) ||
                normalizedPath.EndsWith(".ucas", StringComparison.OrdinalIgnoreCase) ||
                normalizedPath.EndsWith(".utoc", StringComparison.OrdinalIgnoreCase);

            var isContentFile =
                normalizedPath.StartsWith("Content/", StringComparison.OrdinalIgnoreCase) ||
                normalizedPath.Contains("/Content/", StringComparison.OrdinalIgnoreCase);

            return isPackageFile && isContentFile;
        }
    }
}