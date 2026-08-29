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
}
