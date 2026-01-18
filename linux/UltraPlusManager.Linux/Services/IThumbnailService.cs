using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using UltraPlusManager.Linux.Models;

namespace UltraPlusManager.Linux.Services;

/// <summary>
/// Interface for thumbnail management service.
/// </summary>
public interface IThumbnailService
{
    /// <summary>
    /// Gets the path to a game's thumbnail image.
    /// Returns the local cached version if available, otherwise the packaged version.
    /// </summary>
    string? GetThumbnailPath(string gameName);
    
    /// <summary>
    /// Synchronizes missing thumbnails from CloudFront.
    /// </summary>
    Task<bool> SyncMissingThumbnailsAsync(IEnumerable<Game> games, CancellationToken cancellationToken = default);
    
    /// <summary>
    /// Event raised when thumbnails have been updated.
    /// </summary>
    event System.Action? ThumbnailsUpdated;
}
