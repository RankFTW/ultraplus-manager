using System;

namespace UltraPlusModManager.Models
{
    public class ModVersion
    {
        public string GameKey { get; set; }
        public string Version { get; set; }
        public string FileName { get; set; }
        public string DownloadUrl { get; set; }
        public DateTime LastModified { get; set; }
        public long Size { get; set; }
        public string Sha256 { get; set; }
        public string Description { get; set; }
    }
}