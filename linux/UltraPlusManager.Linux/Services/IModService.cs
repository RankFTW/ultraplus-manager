using System;
using System.Threading.Tasks;
using System.Threading;
using UltraPlusManager.Linux.Models;
using UltraPlusModManager.Services;

namespace UltraPlusManager.Linux.Services;

/// <summary>
/// Service interface for downloading, installing, and uninstalling mods.
/// </summary>
public interface IModService
{
    /// <summary>Non-fatal post-install warning, cleared at the start of each install.</summary>
    string? LastInstallWarning => null;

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
    /// <param name="progress">Receives download, then extraction, progress.</param>
    /// <param name="cancellationToken">Cancels the download or extraction; the install is rolled back.</param>
    /// <returns>True if installation succeeded, false otherwise (including when cancelled).</returns>
    Task<bool> InstallFromS3Async(Game game, IProgress<ArchiveTransferProgress>? progress = null, CancellationToken cancellationToken = default);

    /// <summary>
    /// Installs a specific mod version for the specified game.
    /// </summary>
    /// <param name="game">The game to install the mod for.</param>
    /// <param name="modVersion">The specific mod version to install.</param>
    /// <param name="progress">Receives download, then extraction, progress.</param>
    /// <param name="cancellationToken">Cancels the download or extraction; the install is rolled back.</param>
    /// <returns>True if installation succeeded, false otherwise (including when cancelled).</returns>
    Task<bool> InstallModVersionAsync(Game game, ModVersion modVersion, IProgress<ArchiveTransferProgress>? progress = null, CancellationToken cancellationToken = default);

    /// <summary>
    /// Installs a mod from a local ZIP or 7z file.
    /// </summary>
    /// <param name="game">The game to install the mod for.</param>
    /// <param name="archiveFilePath">Path to the local ZIP or 7z file.</param>
    /// <param name="progress">Receives extraction progress.</param>
    /// <param name="cancellationToken">Cancels the extraction; the install is rolled back.</param>
    /// <returns>True if installation succeeded, false otherwise (including when cancelled).</returns>
    Task<bool> InstallFromFileAsync(Game game, string archiveFilePath, IProgress<ArchiveTransferProgress>? progress = null, CancellationToken cancellationToken = default);

    /// <summary>
    /// Uninstalls a mod by removing tracked files from the install registry.
    /// </summary>
    /// <param name="game">The game to uninstall the mod from.</param>
    /// <returns>True if uninstallation succeeded, false otherwise.</returns>
    Task<bool> UninstallModAsync(Game game);

    /// <summary>
    /// Downloads a mod archive (ZIP or 7z) from CloudFront.
    /// </summary>
    /// <param name="modVersion">The mod version to download.</param>
    /// <param name="progress">Receives download progress.</param>
    /// <param name="cancellationToken">Cancels the download.</param>
    /// <returns>The downloaded archive as a byte array.</returns>
    Task<byte[]> DownloadModAsync(ModVersion modVersion, IProgress<ArchiveTransferProgress>? progress = null, CancellationToken cancellationToken = default);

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
