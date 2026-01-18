using System.Threading.Tasks;
using UltraPlusManager.Linux.Models;

namespace UltraPlusManager.Linux.Services;

/// <summary>
/// Service for managing the game database (gamedata.json).
/// </summary>
public interface IGameDatabaseService
{
    /// <summary>
    /// Downloads the latest gamedata.json from the cloud.
    /// </summary>
    /// <returns>True if sync succeeded, false otherwise.</returns>
    Task<bool> SyncFromCloudAsync();

    /// <summary>
    /// Loads the game database from local storage.
    /// </summary>
    /// <returns>The loaded GameData, or null if not found.</returns>
    GameData? LoadLocalDatabase();

    /// <summary>
    /// Saves the game database to local storage.
    /// </summary>
    void SaveLocalDatabase(GameData data);

    /// <summary>
    /// Gets the path to the local database file.
    /// </summary>
    string GetDatabasePath();
}
