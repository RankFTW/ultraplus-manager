using System.Collections.Generic;

namespace UltraPlusModManager.Models
{
    public class UserPreferences
    {
        public string Theme { get; set; } = "Default"; // Default, Light, Dark
        public string DefaultGameKey { get; set; } = ""; // Game key to select by default
        public bool CompactScreenshots { get; set; } = false; // Compact vs Standard screenshots
        public bool ShowCategorizedConfig { get; set; } = false; // Show categorized vs alphabetical config
        public bool ShowDefaults { get; set; } = false; // Show default values as subtext
        public bool ShowPerformanceCost { get; set; } = false; // Show performance cost as subtext
        public bool ShowAdvancedSeparately { get; set; } = false; // Show Advanced section separately
        public bool AddonsExpanded { get; set; } = true; // Expand add-ons section by default when add-ons are available
        public bool ShowCategories { get; set; } = true; // Show category headers
        public bool HideDescriptions { get; set; } = false; // Hide descriptions, show on mouseover
        public double FontSize { get; set; } = 14; // Base font size
        public bool OverlayHotkeyEnabled { get; set; } = true; // Enable overlay hotkey
        public uint OverlayHotkeyModifiers { get; set; } = 0x0006; // MOD_CONTROL | MOD_SHIFT
        public uint OverlayHotkeyKey { get; set; } = 0x7A; // VK_F11
        public List<string> CustomGamePassPaths { get; set; } = new();
        public FirstTimeGuidance Guidance { get; set; } = new();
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