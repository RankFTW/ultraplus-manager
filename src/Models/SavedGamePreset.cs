using System;
using System.Collections.Generic;

namespace UltraPlusModManager.Models
{
    /// <summary>
    /// A user-owned configuration snapshot stored outside the game installation so it survives
    /// game and mod removal.
    /// </summary>
    public class SavedGamePreset
    {
        public string GameKey { get; set; } = string.Empty;
        public string GameDisplayName { get; set; } = string.Empty;
        public string Name { get; set; } = string.Empty;
        public string Description { get; set; } = string.Empty;
        public uint HotkeyModifiers { get; set; }
        public uint HotkeyKey { get; set; }
        public DateTimeOffset CreatedAtUtc { get; set; }
        public DateTimeOffset UpdatedAtUtc { get; set; }
        public Dictionary<string, string> Settings { get; set; } = new(StringComparer.OrdinalIgnoreCase);

        public string UpdatedDisplay => $"Updated {UpdatedAtUtc.ToLocalTime():g}";
        public string SettingCountDisplay => $"{Settings?.Count ?? 0} settings";
        public string DescriptionDisplay => string.IsNullOrWhiteSpace(Description)
            ? "No description"
            : Description;

        public SavedGamePreset Clone()
        {
            return new SavedGamePreset
            {
                GameKey = GameKey,
                GameDisplayName = GameDisplayName,
                Name = Name,
                Description = Description,
                HotkeyModifiers = HotkeyModifiers,
                HotkeyKey = HotkeyKey,
                CreatedAtUtc = CreatedAtUtc,
                UpdatedAtUtc = UpdatedAtUtc,
                Settings = new Dictionary<string, string>(
                    Settings ?? new Dictionary<string, string>(),
                    StringComparer.OrdinalIgnoreCase)
            };
        }
    }

    public class SavedGamePresetLibrary
    {
        public int SchemaVersion { get; set; } = 1;
        public List<SavedGamePreset> Presets { get; set; } = new();
    }
}