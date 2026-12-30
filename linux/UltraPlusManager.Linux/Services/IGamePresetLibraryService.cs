using System.Collections.Generic;
using UltraPlusModManager.Models;

namespace UltraPlusManager.Linux.Services;

/// <summary>
/// Stores durable user presets in the manager's data directory so they survive game/mod
/// removal and mod source changes.
/// </summary>
public interface IGamePresetLibraryService
{
    IReadOnlyList<SavedGamePreset> GetPresets(string gameKey);
    IReadOnlyList<SavedGamePreset> GetAllPresets();
    SavedGamePreset? GetPreset(string gameKey, string presetName);
    IReadOnlyList<string> GetAvailablePresetNames(string gameKey, IEnumerable<string> installedPresetNames);
    SavedGamePreset SavePreset(
        string gameKey,
        string gameDisplayName,
        string presetName,
        string description,
        IReadOnlyDictionary<string, string> settings);
    bool DeletePreset(string gameKey, string presetName);
}
