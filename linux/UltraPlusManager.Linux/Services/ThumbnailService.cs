using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Net.Http;
using System.Security.Cryptography;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using UltraPlusManager.Linux.Models;

namespace UltraPlusManager.Linux.Services;

/// <summary>
/// Service for managing game thumbnails.
/// Handles loading from packaged assets and syncing from CloudFront.
/// </summary>
public class ThumbnailService : IThumbnailService, IDisposable
{
    private readonly IPathService _pathService;
    private readonly HttpClient _httpClient;
    private readonly UltraPlusModManager.Services.SteamArtworkService _steamArtwork;
    private readonly string _cloudFrontBaseUrl = "https://d25cpafae92g0h.cloudfront.net/thumbnails/";
    private readonly string _localThumbnailsPath;
    private readonly string _packagedThumbnailsPath;
    private readonly TimeSpan _requestTimeout = TimeSpan.FromSeconds(10);
    
    public event Action? ThumbnailsUpdated;

    public ThumbnailService(IPathService pathService)
    {
        _pathService = pathService;
        _httpClient = new HttpClient { Timeout = TimeSpan.FromSeconds(30) };
        _httpClient.DefaultRequestHeaders.Add("User-Agent", "UltraPlusManager.Linux/1.0");
        _steamArtwork = new UltraPlusModManager.Services.SteamArtworkService(_httpClient);
        
        // Local cache in Data folder
        _localThumbnailsPath = _pathService.CombinePath(_pathService.GetDataPath(), "Thumbnails");
        
        // Packaged thumbnails next to executable
        _packagedThumbnailsPath = _pathService.CombinePath(AppContext.BaseDirectory, "Assets", "Thumbnails");
        
        // Ensure local cache directory exists
        if (!Directory.Exists(_localThumbnailsPath))
        {
            Directory.CreateDirectory(_localThumbnailsPath);
        }
    }

    /// <inheritdoc/>
    public string? GetThumbnailPath(string gameName)
    {
        if (string.IsNullOrEmpty(gameName))
            return null;
            
        var filename = $"{gameName}.jpg";
        
        // Check local cache first (synced from CloudFront)
        var localPath = _pathService.CombinePath(_localThumbnailsPath, filename);
        if (File.Exists(localPath))
            return localPath;

        // Fall back to packaged thumbnails
        var packagedPath = _pathService.CombinePath(_packagedThumbnailsPath, filename);
        if (File.Exists(packagedPath))
            return packagedPath;
            
        return null;
    }

    /// <inheritdoc/>
    public async Task<bool> SyncMissingThumbnailsAsync(IEnumerable<Game> games, CancellationToken cancellationToken = default)
    {
        try
        {
            cancellationToken.ThrowIfCancellationRequested();
            
            var snapshot = games?.ToList() ?? new List<Game>();
            var syncedCount = 0;
            foreach (var game in snapshot.Where(GenericGameService.IsGeneric))
            {
                if (await _steamArtwork.DownloadMissingAsync(game.SteamAppId ?? "",
                    Path.Combine(_localThumbnailsPath, $"{game.Name}.jpg"), cancellationToken))
                {
                    syncedCount++;
                    ThumbnailsUpdated?.Invoke();
                }
            }
            var supported = snapshot.Where(game => !GenericGameService.IsGeneric(game)).ToList();
            if (supported.Count == 0) return syncedCount > 0;
            Console.WriteLine($"Starting thumbnail sync for {supported.Count} supported games");
            var manifest = await GetThumbnailManifestAsync(cancellationToken);
            if (manifest == null)
            {
                Console.WriteLine("Failed to get thumbnail manifest");
                return syncedCount > 0;
            }

            Console.WriteLine($"Got manifest with {manifest.Thumbnails?.Count ?? 0} thumbnails");
            
            foreach (var game in supported)
            {
                cancellationToken.ThrowIfCancellationRequested();
                
                if (await SyncGameThumbnailAsync(game.Name, manifest, cancellationToken))
                    syncedCount++;
            }

            Console.WriteLine($"Synced {syncedCount} thumbnails");
            if (syncedCount > 0)
                ThumbnailsUpdated?.Invoke();
                
            return syncedCount > 0;
        }
        catch (OperationCanceledException)
        {
            Console.WriteLine("Thumbnail sync was cancelled");
            throw;
        }
        catch (Exception ex)
        {
            Console.WriteLine($"Thumbnail sync failed: {ex.Message}");
            return false;
        }
    }

    private async Task<ThumbnailManifest?> GetThumbnailManifestAsync(CancellationToken cancellationToken = default)
    {
        try
        {
            using var timeoutCts = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
            timeoutCts.CancelAfter(_requestTimeout);
            
            var response = await _httpClient.GetStringAsync($"{_cloudFrontBaseUrl}manifest.json", timeoutCts.Token);
            return JsonSerializer.Deserialize<ThumbnailManifest>(response);
        }
        catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested)
        {
            Console.WriteLine("Manifest request timed out");
            return null;
        }
        catch (OperationCanceledException)
        {
            throw;
        }
        catch (Exception ex)
        {
            Console.WriteLine($"Failed to get manifest: {ex.Message}");
            return null;
        }
    }

    private async Task<bool> SyncGameThumbnailAsync(string gameName, ThumbnailManifest manifest, CancellationToken cancellationToken = default)
    {
        var localPath = _pathService.CombinePath(_localThumbnailsPath, $"{gameName}.jpg");
        
        var thumbnailEntry = manifest.Thumbnails?.Find(t => t.Filename == $"{gameName}.jpg");
        if (thumbnailEntry == null)
            return false;
        
        // Check if local cached version is up to date
        if (File.Exists(localPath) && !string.IsNullOrEmpty(thumbnailEntry.Sha256))
        {
            var localHash = SHA256.HashData(File.ReadAllBytes(localPath));
            var localHashString = Convert.ToHexString(localHash).ToLowerInvariant();
            if (localHashString == thumbnailEntry.Sha256.ToLowerInvariant())
                return false; // Already up to date
        }
        
        // Check if packaged version is up to date
        var packagedPath = _pathService.CombinePath(_packagedThumbnailsPath, $"{gameName}.jpg");
        if (File.Exists(packagedPath) && !string.IsNullOrEmpty(thumbnailEntry.Sha256))
        {
            var packagedHash = SHA256.HashData(File.ReadAllBytes(packagedPath));
            var packagedHashString = Convert.ToHexString(packagedHash).ToLowerInvariant();
            if (packagedHashString == thumbnailEntry.Sha256.ToLowerInvariant())
                return false; // Packaged version is current
        }

        try
        {
            cancellationToken.ThrowIfCancellationRequested();
            
            Console.WriteLine($"Downloading thumbnail for {gameName}");
            
            using var timeoutCts = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
            timeoutCts.CancelAfter(_requestTimeout);
            
            var imageData = await _httpClient.GetByteArrayAsync(thumbnailEntry.Url, timeoutCts.Token);
            await File.WriteAllBytesAsync(localPath, imageData, cancellationToken);
            
            Console.WriteLine($"Downloaded thumbnail for {gameName}");
            return true;
        }
        catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested)
        {
            Console.WriteLine($"Thumbnail download for {gameName} timed out");
            return false;
        }
        catch (OperationCanceledException)
        {
            throw;
        }
        catch (Exception ex)
        {
            Console.WriteLine($"Failed to download thumbnail for {gameName}: {ex.Message}");
            return false;
        }
    }

    public void Dispose()
    {
        _httpClient?.Dispose();
    }
}

/// <summary>
/// Thumbnail manifest from CloudFront.
/// </summary>
public class ThumbnailManifest
{
    public List<ThumbnailEntry> Thumbnails { get; set; } = new();
}

/// <summary>
/// Individual thumbnail entry in the manifest.
/// </summary>
public class ThumbnailEntry
{
    public string Filename { get; set; } = string.Empty;
    public string Url { get; set; } = string.Empty;
    public long Size { get; set; }
    public string Sha256 { get; set; } = string.Empty;
    public string Updated { get; set; } = string.Empty;
}
