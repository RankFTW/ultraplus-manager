using System;
using System.Collections.Generic;

namespace UltraPlusModManager.Models
{
    /// <summary>
    /// Lightweight snapshot of detected games persisted after a full scan so subsequent app
    /// launches can populate the game list and start loading the selected game's configuration
    /// immediately while a fresh scan reconciles in the background.
    /// </summary>
    public sealed class DetectedGamesCache
    {
        public int SchemaVersion { get; set; } = 1;
        public DateTime UpdatedUtc { get; set; }
        public List<DetectedGameCacheEntry> Games { get; set; } = new();
    }

    public sealed class DetectedGameCacheEntry
    {
        public string Name { get; set; }
        public string DisplayName { get; set; }
        public string Path { get; set; }
        public string Platform { get; set; }
        public string SteamAppId { get; set; }
        public string EpicAppId { get; set; }
        public string CachedExecutablePath { get; set; }
        public string CachedUE4SSPath { get; set; }
        public string ThumbnailPath { get; set; }
        public bool HasUltraPlus { get; set; }
        public bool HasUltraPlusPak { get; set; }
        public bool HasUltraPlusUE4SS { get; set; }
    }
}
