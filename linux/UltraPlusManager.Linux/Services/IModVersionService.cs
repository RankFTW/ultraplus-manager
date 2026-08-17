using System.Collections.Generic;
using System.Threading.Tasks;
using UltraPlusManager.Linux.Models;

namespace UltraPlusManager.Linux.Services;

/// <summary>
/// Service interface for checking available mod versions from the cloud manifest.
/// </summary>
public interface IModVersionService
{
    /// <summary>
    /// Gets the last 5 versions of a mod for a specific game.
    /// </summary>
    /// <param name="gameKey">The game key to filter by (e.g., "GameName").</param>
    /// <param name="platform">Optional platform filter (e.g., "GamePass" for GamePass-specific mods).</param>
    /// <param name="modFilenamePrefix">Optional custom filename prefix to search for instead of default "GameKey Ultra" pattern.</param>
    /// <returns>List of up to 5 ModVersion objects sorted by date descending, or empty list on failure.</returns>
    Task<List<ModVersion>> GetLast5VersionsAsync(string gameKey, string? platform = null, string? modFilenamePrefix = null);

    /// <summary>
    /// Downloads and returns the mod manifest from CloudFront.
    /// Uses cached manifest if available locally.
    /// </summary>
    /// <returns>The ModManifest object, or null if download fails and no cache exists.</returns>
    Task<ModManifest?> GetModManifestAsync();

    /// <summary>
    /// Extracts the version string from a mod filename.
    /// </summary>
    /// <param name="fileName">The filename to parse (e.g., "GameName Ultra v1.2.3.zip").</param>
    /// <returns>The extracted version string (e.g., "1.2.3"), or "Unknown" if not found.</returns>
    string ExtractVersionFromFileName(string fileName);
}
