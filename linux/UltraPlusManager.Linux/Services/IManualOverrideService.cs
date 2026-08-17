using System.Collections.Generic;

namespace UltraPlusManager.Linux.Services;

/// <summary>
/// Service for managing manual game path overrides.
/// Allows users to specify install paths for games not automatically detected.
/// </summary>
public interface IManualOverrideService
{
    /// <summary>
    /// Loads all manual overrides from the persistent storage.
    /// </summary>
    /// <returns>Dictionary mapping game names to their override paths.</returns>
    Dictionary<string, string> LoadOverrides();
    
    /// <summary>
    /// Saves or updates a manual path override for a game.
    /// </summary>
    /// <param name="gameName">The internal game name (key in SupportedGames).</param>
    /// <param name="path">The manually specified install path.</param>
    void SaveOverride(string gameName, string path);
    
    /// <summary>
    /// Removes a manual path override for a game.
    /// </summary>
    /// <param name="gameName">The internal game name to remove override for.</param>
    void RemoveOverride(string gameName);
    
    /// <summary>
    /// Gets the manual override path for a specific game, if one exists.
    /// </summary>
    /// <param name="gameName">The internal game name.</param>
    /// <returns>The override path, or null if no override exists.</returns>
    string? GetOverride(string gameName);
    
    /// <summary>
    /// Checks if a game has a manual override.
    /// </summary>
    /// <param name="gameName">The internal game name.</param>
    /// <returns>True if an override exists, false otherwise.</returns>
    bool HasOverride(string gameName);
}
