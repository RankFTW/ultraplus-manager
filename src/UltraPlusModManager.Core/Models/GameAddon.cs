using System;

namespace UltraPlusModManager.Models
{
    public class GameAddon
    {
        public string Name { get; set; }
        public string FileName { get; set; }
        public string Description { get; set; }
        public bool IsInstalled { get; set; }
        public bool IsStandalone { get; set; }
        public bool ShowUpdate => IsInstalled && !IsStandalone;
        public string InstalledVersion { get; set; }
        public string AvailableVersion { get; set; }
        public bool HasVersionMismatch => IsInstalled && !string.IsNullOrEmpty(AvailableVersion) && IsNewerVersion(AvailableVersion, InstalledVersion);
        
        private static bool IsNewerVersion(string available, string installed)
        {
            if (string.IsNullOrWhiteSpace(available) || string.IsNullOrWhiteSpace(installed))
                return false;
            if (installed.Equals("Manual", StringComparison.OrdinalIgnoreCase) ||
                installed.Equals("Unknown", StringComparison.OrdinalIgnoreCase))
                return false;

            var availableParts = available.TrimStart('v', 'V').Split('_', 2);
            var installedParts = installed.TrimStart('v', 'V').Split('_', 2);

            if (Version.TryParse(availableParts[0], out var availableVer) &&
                Version.TryParse(installedParts[0], out var installedVer))
            {
                var cmp = CompareNormalizedVersion(availableVer, installedVer);
                if (cmp != 0) return cmp > 0;
            }
            else if (!string.Equals(availableParts[0], installedParts[0], StringComparison.OrdinalIgnoreCase))
            {
                return true;
            }

            if (installedParts.Length == 1) return false;
            if (availableParts.Length == 1) return true;
            return string.Compare(availableParts[1], installedParts[1], StringComparison.OrdinalIgnoreCase) > 0;
        }

        private static int CompareNormalizedVersion(Version a, Version b)
        {
            var cmp = a.Major.CompareTo(b.Major);
            if (cmp != 0) return cmp;
            cmp = a.Minor.CompareTo(b.Minor);
            if (cmp != 0) return cmp;
            cmp = Math.Max(0, a.Build).CompareTo(Math.Max(0, b.Build));
            if (cmp != 0) return cmp;
            return Math.Max(0, a.Revision).CompareTo(Math.Max(0, b.Revision));
        }
    }
}