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
        [System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)]
        public string Ue4ssAddonName { get; set; }
    }
    
    public class InstallRegistry
    {
        public Dictionary<string, InstallMetadata> Installations { get; set; } = new();
    }
}