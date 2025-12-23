using System;

namespace UltraPlusModManager.Models
{
    public class GameAddon
    {
        public string Name { get; set; }
        public string FileName { get; set; }
        public string Description { get; set; }
        public bool IsInstalled { get; set; }
        public string InstalledVersion { get; set; }
        public string AvailableVersion { get; set; }
        public bool HasVersionMismatch => IsInstalled && !string.IsNullOrEmpty(AvailableVersion) && IsNewerVersion(AvailableVersion, InstalledVersion);
        
        private static bool IsNewerVersion(string available, string installed)
        {
            var availableParts = available.TrimStart('v').Split('_');
            var installedParts = installed.TrimStart('v').Split('_');
            
            if (availableParts[0] != installedParts[0]) return true;
            
            if (installedParts.Length == 1) return false;
            if (availableParts.Length == 1) return true;
            return string.Compare(availableParts[1], installedParts[1], StringComparison.OrdinalIgnoreCase) > 0;
        }
    }
}