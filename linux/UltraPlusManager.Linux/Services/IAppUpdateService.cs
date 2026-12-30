using System;
using System.Threading;
using System.Threading.Tasks;
using UltraPlusModManager.Models;
using UltraPlusModManager.Services;

namespace UltraPlusManager.Linux.Services;

public sealed record AppUpdateDownloadResult(
    bool Success,
    string? ArchivePath = null,
    string? StagingRootDirectory = null,
    bool CanSelfUpdate = false,
    string? ErrorMessage = null);

/// <summary>
/// Checks for new Linux releases, downloads and verifies release archives,
/// and applies in-place updates cleanly.
/// </summary>
public interface IAppUpdateService
{
    string StableDownloadUrl { get; }

    Task<VersionInfo?> CheckForAppUpdateAsync(CancellationToken cancellationToken = default);

    Task<AppUpdateDownloadResult> DownloadAndStageUpdateAsync(
        VersionInfo version,
        IProgress<ArchiveTransferProgress>? progress = null,
        CancellationToken cancellationToken = default);

    bool CanSelfUpdateInPlace(string? installDirectory = null);

    bool LaunchSelfUpdate(
        string stagingRootDirectory,
        string archivePath,
        string? installDirectory = null,
        int? currentPid = null);

    void CleanupUpdateArtifacts(string? archivePath, string? stagingRootDirectory);
}
