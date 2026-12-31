using System;
using System.Collections.Generic;
using System.Text.Json.Serialization;

namespace UltraPlusModManager.Models
{
    public class UserPreferences
    {
        public string Theme { get; set; } = "Default"; // Default, Light, Dark
        public string LastSelectedGameKey { get; set; } = "";
        public Dictionary<string, GenericModOverride> GenericModOverrides { get; set; } = new();
        public Dictionary<string, bool> SkipUE4SSByGame { get; set; } = new();
        [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
        public string DefaultGameKey { get; set; } // Legacy migration only
        public bool ShowCategorizedConfig { get; set; } = false; // Show categorized vs alphabetical config
        public bool ShowDefaults { get; set; } = false; // Show default values as subtext
        public bool ShowPerformanceCost { get; set; } = false; // Show performance cost as subtext
        public bool AddonsExpanded { get; set; } = true; // Expand add-ons section by default when add-ons are available
        public bool ShowCategories { get; set; } = true; // Show category headers
        public bool HideDescriptions { get; set; } = false; // Hide descriptions, show on mouseover
        public bool UseFriendlySettingNames { get; set; } = true;
        public string ConfigViewMode { get; set; } = "Full"; // Auto, Full, Compact
        public int ConfigViewModeMigrationVersion { get; set; }
        public bool StickyConfigHeaderEnabled { get; set; } = true;
        public bool GameSidebarVisible { get; set; } = true;
        public double FontSize { get; set; } = 14; // Base font size
        public int SettingHighlightDurationSeconds { get; set; } = 30; // -1: always highlight non-default values
        public bool OverlayHotkeyEnabled { get; set; } = true; // Enable overlay hotkey
        public uint OverlayHotkeyModifiers { get; set; } = 0x0006; // MOD_CONTROL | MOD_SHIFT
        public uint OverlayHotkeyKey { get; set; } = 0x7A; // VK_F11
        public List<string> CustomGamePassPaths { get; set; } = new();
        public FirstTimeGuidance Guidance { get; set; } = new();

        public bool GetSkipUE4SS(string gameKey)
        {
            if (SkipUE4SSByGame == null || string.IsNullOrWhiteSpace(gameKey))
                return false;

            if (SkipUE4SSByGame.TryGetValue(gameKey, out var exact))
                return exact;

            foreach (var pair in SkipUE4SSByGame)
            {
                if (string.Equals(pair.Key, gameKey, StringComparison.OrdinalIgnoreCase))
                    return pair.Value;
            }

            return false;
        }

        public void SetSkipUE4SS(string gameKey, bool skipUE4SS)
        {
            if (string.IsNullOrWhiteSpace(gameKey))
                return;

            SkipUE4SSByGame ??= new Dictionary<string, bool>();

            var targetKey = gameKey;
            if (!SkipUE4SSByGame.ContainsKey(gameKey))
            {
                foreach (var key in SkipUE4SSByGame.Keys)
                {
                    if (string.Equals(key, gameKey, StringComparison.OrdinalIgnoreCase))
                    {
                        targetKey = key;
                        break;
                    }
                }
            }

            SkipUE4SSByGame[targetKey] = skipUE4SS;
        }
    }

    public class GenericModOverride
    {
        public int EngineVersion { get; set; }
        public string ExecutablePath { get; set; } = "";
    }

    public class FirstTimeGuidance
    {
        public bool HasSeenInstallModGuidance { get; set; } = false;
        public bool HasSeenManualGameGuidance { get; set; } = false;
        public bool HasSeenConfigChangeGuidance { get; set; } = false;
        public bool HasSeenAddonInstallGuidance { get; set; } = false;
        public bool HasSeenLaunchGameGuidance { get; set; } = false;
        public bool HasSeenSavePresetGuidance { get; set; } = false;
    }
}