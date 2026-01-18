using System.Collections.Generic;
using System.Threading.Tasks;
using UltraPlusManager.Linux.Models;

namespace UltraPlusManager.Linux.Services;

/// <summary>
/// Service for managing game configuration files.
/// </summary>
public interface IConfigService
{
    /// <summary>
    /// Loads configuration settings from an INI file.
    /// </summary>
    /// <param name="configPath">Path to the configuration file</param>
    /// <returns>List of configuration settings</returns>
    List<ConfigSetting> LoadConfig(string configPath);

    /// <summary>
    /// Saves configuration settings to an INI file.
    /// </summary>
    /// <param name="configPath">Path to the configuration file</param>
    /// <param name="settings">Settings to save</param>
    /// <returns>Task representing the async operation</returns>
    Task SaveConfigAsync(string configPath, List<ConfigSetting> settings);

    /// <summary>
    /// Updates a single setting value in memory.
    /// </summary>
    /// <param name="settings">List of settings to update</param>
    /// <param name="key">Setting key to update</param>
    /// <param name="value">New value</param>
    /// <returns>True if setting was found and updated</returns>
    bool UpdateSettingValue(List<ConfigSetting> settings, string key, string value);

    /// <summary>
    /// Gets the configuration file path for a game.
    /// </summary>
    /// <param name="game">Game to get config path for</param>
    /// <returns>Path to config file, or null if not found</returns>
    string? GetConfigPath(Game game);
}
