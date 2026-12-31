using System;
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
    public Dictionary<string, bool> SkipUE4SSByGame { get; set; } = new();

    public bool GetSkipUE4SS(string? gameKey)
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

    public void SetSkipUE4SS(string? gameKey, bool skipUE4SS)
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

/// <summary>
/// Per-game override to use UE4_Generic or UE5_Generic instead of a game-specific mod archive.
/// </summary>
public class GenericModOverride
{
    public int EngineVersion { get; set; }
    public string ExecutablePath { get; set; } = string.Empty;
}
