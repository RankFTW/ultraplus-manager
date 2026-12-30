using System.Collections.Generic;

namespace UltraPlusManager.Linux.Models;

/// <summary>
/// App-level (not per-game) preferences, persisted to preferences.json in the Data folder.
/// Ported from the Windows app's SettingsPage-backed preferences.
/// </summary>
public class UserPreferences
{
    public bool HideDescriptions { get; set; }
    public double FontSize { get; set; } = 13;
    public bool OverlayHotkeyEnabled { get; set; }
    public int SettingHighlightDurationSeconds { get; set; } = 30;
    public bool UseFriendlySettingNames { get; set; } = true;
    public bool ShowDefaults { get; set; }
    public bool ShowCategories { get; set; } = true;
    public string LastSelectedGameKey { get; set; } = string.Empty;
    public Dictionary<string, GenericModOverride> GenericModOverrides { get; set; } = new();
}

/// <summary>
/// Per-game override to use UE4_Generic or UE5_Generic instead of a game-specific mod archive.
/// </summary>
public class GenericModOverride
{
    public int EngineVersion { get; set; }
    public string ExecutablePath { get; set; } = string.Empty;
}
