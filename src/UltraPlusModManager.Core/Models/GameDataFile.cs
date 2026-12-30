using System.Collections.Generic;

namespace UltraPlusModManager.Models
{
    public class GameDataFile
    {
        public string Version { get; set; } = "1.0.0";
        public Dictionary<string, GameConfig> SupportedGames { get; set; } = new();
        public Dictionary<string, string[]> GameSearchTerms { get; set; } = new();
    }
}