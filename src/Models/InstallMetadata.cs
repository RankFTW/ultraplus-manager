using System;
using System.Collections.Generic;

namespace UltraPlusModManager.Models
{
    public class InstallMetadata
    {
        public string GameKey { get; set; }
        public DateTime InstallDate { get; set; }
        public List<string> InstalledFiles { get; set; } = new();
        public string Version { get; set; }
    }
    
    public class InstallRegistry
    {
        public Dictionary<string, InstallMetadata> Installations { get; set; } = new();
    }
}