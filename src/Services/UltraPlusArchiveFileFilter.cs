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
        private static readonly string[] UserManagedModEntries =
        {
            "ConsoleEnablerMod",
            "BPModLoaderMod",
            "BPML_GenericFunctions",
            "shared",
            "mods.txt"
        };

        public static bool ShouldInstallWithUserManagedUE4SS(string archivePath, string? launchScript = null)
        {
            if (string.IsNullOrWhiteSpace(archivePath)) return false;

            var normalizedPath = archivePath.Replace('\\', '/');
            if (!string.IsNullOrWhiteSpace(launchScript))
                LaunchScriptService.ValidateFileName(launchScript);

            var segments = normalizedPath.Split('/', StringSplitOptions.RemoveEmptyEntries);
            var modsIndex = Array.FindIndex(segments, segment =>
                segment.Equals("Mods", StringComparison.OrdinalIgnoreCase));
            if (modsIndex >= 0 && modsIndex + 1 < segments.Length)
            {
                var modEntry = segments[modsIndex + 1];
                return !Array.Exists(UserManagedModEntries, excluded =>
                    excluded.Equals(modEntry, StringComparison.OrdinalIgnoreCase));
            }

            if (!string.IsNullOrWhiteSpace(launchScript))
            {
                var fileName = normalizedPath.Substring(normalizedPath.LastIndexOf('/') + 1);
                if (fileName.Equals(launchScript, StringComparison.OrdinalIgnoreCase)) return true;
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