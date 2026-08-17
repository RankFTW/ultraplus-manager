using System.Collections.Generic;
using System.Threading.Tasks;
using UltraPlusManager.Linux.Models;

namespace UltraPlusManager.Linux.Services;

/// <summary>
/// Service for managing configuration presets.
/// </summary>
public interface IPresetService
{
    /// <summary>
    /// Gets available presets for a configuration directory.
    /// </summary>
    /// <param name="configDir">Directory containing preset files</param>
    /// <returns>List of preset names</returns>
    List<string> GetAvailablePresets(string configDir);

    /// <summary>
    /// Applies a preset to the current settings.
    /// </summary>
    /// <param name="configDir">Directory containing preset files</param>
    /// <param name="presetName">Name of preset to apply</param>
    /// <param name="currentSettings">Settings to update</param>
    /// <returns>True if preset was applied successfully</returns>
    bool ApplyPreset(string configDir, string presetName, List<ConfigSetting> currentSettings);

    /// <summary>
    /// Saves current settings as a new custom preset.
    /// </summary>
    /// <param name="configDir">Directory to save preset in</param>
    /// <param name="presetName">Name for the new preset</param>
    /// <param name="settings">Settings to save</param>
    /// <returns>True if preset was saved successfully</returns>
    Task<bool> SavePresetAsync(string configDir, string presetName, List<ConfigSetting> settings);

    /// <summary>
    /// Deletes a custom preset.
    /// </summary>
    /// <param name="configDir">Directory containing preset files</param>
    /// <param name="presetName">Name of preset to delete</param>
    /// <returns>True if preset was deleted (only custom presets can be deleted)</returns>
    bool DeletePreset(string configDir, string presetName);

    /// <summary>
    /// Checks if a preset is a custom (user-created) preset.
    /// </summary>
    /// <param name="configDir">Directory containing preset files</param>
    /// <param name="presetName">Name of preset to check</param>
    /// <returns>True if preset is custom</returns>
    bool IsCustomPreset(string configDir, string presetName);
}
