using System;
using System.Threading;
using System.Threading.Tasks;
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

    /// <summary>Last user-facing install error, cleared at the start of each install.</summary>
    string? LastInstallError => null;

    /// <summary>
    /// Installs a mod for the specified game.
    /// Downloads latest from S3.
    /// </summary>
    Task<bool> InstallModAsync(Game game);

    /// <summary>
    /// Downloads and installs a mod from S3/CloudFront.
    /// </summary>
    Task<bool> InstallFromS3Async(
        Game game,
        IProgress<ArchiveTransferProgress>? progress = null,
        CancellationToken cancellationToken = default,
        bool skipUE4SS = false);

    /// <summary>
    /// Installs a specific mod version for the specified game.
    /// </summary>
    Task<bool> InstallModVersionAsync(
        Game game,
        ModVersion modVersion,
        IProgress<ArchiveTransferProgress>? progress = null,
        CancellationToken cancellationToken = default,
        bool skipUE4SS = false);

    /// <summary>
    /// Installs a mod from a local ZIP or 7z file.
    /// </summary>
    Task<bool> InstallFromFileAsync(
        Game game,
        string archiveFilePath,
        IProgress<ArchiveTransferProgress>? progress = null,
        CancellationToken cancellationToken = default,
        bool skipUE4SS = false);

    /// <summary>
    /// Uninstalls a mod by removing tracked files from the install registry.
    /// When <paramref name="deleteUE4SS"/> is false, removes only UltraPlusExtensions,
    /// tracked PAKs, and any configured launch script while keeping UE4SS intact.
    /// </summary>
    Task<bool> UninstallModAsync(Game game, bool deleteUE4SS = true);

    /// <summary>
    /// Downloads a mod archive (ZIP or 7z) from CloudFront.
    /// </summary>
    Task<byte[]> DownloadModAsync(
        ModVersion modVersion,
        IProgress<ArchiveTransferProgress>? progress = null,
        CancellationToken cancellationToken = default);

    /// <summary>
    /// Checks if a mod is installed for the specified game.
    /// </summary>
    bool IsModInstalled(string gameName);

    /// <summary>
    /// Gets the installed mod version for a game.
    /// Reads from UltraPlus_version.txt first, falls back to install registry.
    /// </summary>
    string? GetInstalledVersion(Game game);
}
