using System;

namespace UltraPlusModManager.Models
{
    public class VersionInfo
    {
        public string Version { get; set; }
        public DateTime ReleaseDate { get; set; }
        public string InstallerUrl { get; set; }
        public long InstallerSize { get; set; }
        public string Sha256 { get; set; }
        public string Changelog { get; set; }
    }
}
