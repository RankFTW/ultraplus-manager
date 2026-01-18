using System.Collections.Generic;
using UltraPlusManager.Linux.Models;

namespace UltraPlusManager.Linux.Services;

/// <summary>
/// Service for detecting Steam games installed on Linux.
/// </summary>
public interface ISteamDetectionService
{
    /// <summary>
    /// Detects installed games that match the supported games database.
    /// </summary>
    /// <param name="gameData">The game database to match against.</param>
    /// <returns>List of detected games with IsInstalled = true.</returns>
    List<Game> DetectInstalledGames(GameData gameData);

    /// <summary>
    /// Gets all Steam library paths on the system.
    /// </summary>
    /// <returns>List of steamapps directory paths.</returns>
    List<string> GetSteamLibraryPaths();

    /// <summary>
    /// Checks if a specific game is installed.
    /// </summary>
    /// <param name="installFolder">The game's install folder name.</param>
    /// <param name="libraryPaths">Steam library paths to search.</param>
    /// <returns>The full path if found, null otherwise.</returns>
    string? FindGamePath(string installFolder, List<string> libraryPaths);
}
