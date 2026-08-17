using System.Threading.Tasks;
using UltraPlusManager.Linux.Models;

namespace UltraPlusManager.Linux.Services;

/// <summary>
/// Service interface for downloading, installing, and uninstalling mods.
/// </summary>
public interface IModService
{
    /// <summary>
    /// Installs a mod for the specified game.
    /// Shows version selection dialog and downloads from S3.
    /// </summary>
    /// <param name="game">The game to install the mod for.</param>
    /// <returns>True if installation succeeded, false otherwise.</returns>
    Task<bool> InstallModAsync(Game game);

    /// <summary>
    /// Downloads and installs a mod from S3/CloudFront.
    /// </summary>
    /// <param name="game">The game to install the mod for.</param>
    /// <returns>True if installation succeeded, false otherwise.</returns>
    Task<bool> InstallFromS3Async(Game game);

    /// <summary>
    /// Installs a specific mod version for the specified game.
    /// </summary>
    /// <param name="game">The game to install the mod for.</param>
    /// <param name="modVersion">The specific mod version to install.</param>
    /// <returns>True if installation succeeded, false otherwise.</returns>
    Task<bool> InstallModVersionAsync(Game game, ModVersion modVersion);

    /// <summary>
    /// Installs a mod from a local ZIP file.
    /// </summary>
    /// <param name="game">The game to install the mod for.</param>
    /// <param name="zipFilePath">Path to the local ZIP file.</param>
    /// <returns>True if installation succeeded, false otherwise.</returns>
    Task<bool> InstallFromFileAsync(Game game, string zipFilePath);

    /// <summary>
    /// Uninstalls a mod by removing tracked files from the install registry.
    /// </summary>
    /// <param name="game">The game to uninstall the mod from.</param>
    /// <returns>True if uninstallation succeeded, false otherwise.</returns>
    Task<bool> UninstallModAsync(Game game);

    /// <summary>
    /// Downloads a mod ZIP file from CloudFront.
    /// </summary>
    /// <param name="modVersion">The mod version to download.</param>
    /// <returns>The downloaded ZIP file as a byte array.</returns>
    Task<byte[]> DownloadModAsync(ModVersion modVersion);

    /// <summary>
    /// Checks if a mod is installed for the specified game.
    /// </summary>
    /// <param name="gameName">The game name to check.</param>
    /// <returns>True if a mod is installed, false otherwise.</returns>
    bool IsModInstalled(string gameName);

    /// <summary>
    /// Gets the installed mod version for a game.
    /// Reads from UltraPlus_version.txt first, falls back to install registry.
    /// </summary>
    /// <param name="game">The game to check.</param>
    /// <returns>The installed version string, or null if not installed.</returns>
    string? GetInstalledVersion(Game game);
}
