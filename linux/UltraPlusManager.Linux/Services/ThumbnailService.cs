using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Net.Http;
using System.Security.Cryptography;
using System.Text.Json;
using System.Text.Json.Serialization;
using System.Threading;
using System.Threading.Tasks;
using UltraPlusManager.Linux.Models;
using UltraPlusModManager.Services;

namespace UltraPlusManager.Linux.Services;

/// <summary>
/// Service for managing game thumbnails.
/// Handles loading from packaged assets, syncing from CloudFront/S3, and Steam artwork fallback.
/// </summary>
public class ThumbnailService : IThumbnailService, IDisposable
{
    private const int MaxConcurrentDownloads = 4;

    private static readonly JsonSerializerOptions ManifestJsonOptions = new()
    {
        PropertyNameCaseInsensitive = true
    };

    private readonly IPathService _pathService;
    private readonly HttpClient _httpClient;
    private readonly bool _ownsHttpClient;
    private readonly SteamArtworkService _steamArtwork;
    private readonly string _cloudFrontBaseUrl;
    private readonly string _localThumbnailsPath;
    private readonly string _packagedThumbnailsPath;
    private readonly TimeSpan _requestTimeout = TimeSpan.FromSeconds(10);
    private readonly SemaphoreSlim _syncGate = new(1, 1);

    public event Action? ThumbnailsUpdated;

    public ThumbnailService(IPathService pathService)
        : this(pathService, httpClient: null, packagedThumbnailsPath: null, cloudFrontBaseUrl: null)
    {
    }

    public ThumbnailService(
        IPathService pathService,
        HttpClient? httpClient,
        string? packagedThumbnailsPath = null,
        string? cloudFrontBaseUrl = null)
    {
        _pathService = pathService ?? throw new ArgumentNullException(nameof(pathService));
        if (httpClient != null)
        {
            _httpClient = httpClient;
            _ownsHttpClient = false;
        }
        else
        {
            _httpClient = new HttpClient { Timeout = TimeSpan.FromSeconds(30) };
            _httpClient.DefaultRequestHeaders.Add("User-Agent", "UltraPlusManager.Linux/1.0");
            _ownsHttpClient = true;
        }

        _steamArtwork = new SteamArtworkService(_httpClient);
        _cloudFrontBaseUrl = string.IsNullOrWhiteSpace(cloudFrontBaseUrl)
            ? "https://d25cpafae92g0h.cloudfront.net/thumbnails/"
            : cloudFrontBaseUrl.TrimEnd('/') + "/";

        _localThumbnailsPath = _pathService.CombinePath(_pathService.GetDataPath(), "Thumbnails");
        _packagedThumbnailsPath = string.IsNullOrWhiteSpace(packagedThumbnailsPath)
            ? _pathService.CombinePath(AppContext.BaseDirectory, "Assets", "Thumbnails")
            : packagedThumbnailsPath;

        if (!Directory.Exists(_localThumbnailsPath))
        {
            Directory.CreateDirectory(_localThumbnailsPath);
        }
    }

    /// <inheritdoc/>
    public string? GetThumbnailPath(string gameName)
    {
        if (string.IsNullOrWhiteSpace(gameName))
            return null;

        var filename = $"{gameName}.jpg";

        // Check local cache first (synced from CloudFront or Steam artwork)
        var localPath = FindFileCaseInsensitive(_localThumbnailsPath, filename);
        if (localPath != null)
            return localPath;

        // Fall back to packaged thumbnails
        var packagedPath = FindFileCaseInsensitive(_packagedThumbnailsPath, filename);
        if (packagedPath != null)
            return packagedPath;

        return null;
    }

    private string? FindFileCaseInsensitive(string directory, string expectedFileName)
    {
        if (string.IsNullOrEmpty(directory) || !Directory.Exists(directory))
            return null;

        var exact = _pathService.CombinePath(directory, expectedFileName);
        if (File.Exists(exact))
            return exact;

        try
        {
            foreach (var candidate in Directory.EnumerateFiles(directory))
            {
                if (string.Equals(Path.GetFileName(candidate), expectedFileName, StringComparison.OrdinalIgnoreCase))
                    return _pathService.CombinePath(directory, Path.GetFileName(candidate));
            }
        }
        catch
        {
            // Ignore transient filesystem enumeration failures
        }

        return null;
    }

    /// <inheritdoc/>
    public async Task<bool> SyncMissingThumbnailsAsync(IEnumerable<Game> games, CancellationToken cancellationToken = default)
    {
        if (!await _syncGate.WaitAsync(0, cancellationToken).ConfigureAwait(false))
            return false;

        try
        {
            cancellationToken.ThrowIfCancellationRequested();

            var snapshot = games?.Where(g => g != null && !string.IsNullOrWhiteSpace(g.Name)).ToList() ?? new List<Game>();
            var syncedCount = 0;

            // 1. Standalone manual generic games pull artwork from Steam CDN by AppID.
            foreach (var game in snapshot.Where(GenericGameService.IsGeneric))
            {
                cancellationToken.ThrowIfCancellationRequested();
                if (!TryGetSafeThumbnailPath(_localThumbnailsPath, game.Name, out var localPath))
                    continue;
                if (File.Exists(localPath))
                    continue;

                var appId = SteamManifestIndex.IsValidAppId(game.SteamAppId)
                    ? game.SteamAppId
                    : SteamManifestIndex.FindAppIdForPath(game.Path);

                if (await _steamArtwork.DownloadMissingAsync(appId ?? "", localPath, cancellationToken).ConfigureAwait(false))
                {
                    syncedCount++;
                    ThumbnailsUpdated?.Invoke();
                }
            }

            var supported = snapshot
                .Where(game => !GenericGameService.IsGeneric(game))
                .GroupBy(game => game.Name, StringComparer.OrdinalIgnoreCase)
                .Select(group => group.OrderByDescending(g => g.IsInstalled).First())
                .ToList();

            if (supported.Count == 0)
                return syncedCount > 0;

            var manifest = await GetThumbnailManifestAsync(cancellationToken).ConfigureAwait(false);
            var entryMap = new Dictionary<string, ThumbnailEntry>(StringComparer.OrdinalIgnoreCase);
            if (manifest?.Thumbnails != null)
            {
                foreach (var entry in manifest.Thumbnails)
                {
                    if (!string.IsNullOrWhiteSpace(entry?.Filename))
                        entryMap[entry.Filename] = entry;
                }
            }

            // 2. Prioritize installed games first so visible thumbnails update immediately.
            var installedSupported = supported.Where(g => g.IsInstalled).ToList();
            var otherSupported = supported.Where(g => !g.IsInstalled).ToList();

            var installedSynced = await SyncBatchAsync(installedSupported, entryMap, allowSteamFallback: true, cancellationToken).ConfigureAwait(false);
            if (installedSynced > 0)
            {
                syncedCount += installedSynced;
                ThumbnailsUpdated?.Invoke();
            }

            var otherSynced = await SyncBatchAsync(otherSupported, entryMap, allowSteamFallback: false, cancellationToken).ConfigureAwait(false);
            if (otherSynced > 0)
            {
                syncedCount += otherSynced;
                ThumbnailsUpdated?.Invoke();
            }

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
        finally
        {
            _syncGate.Release();
        }
    }

    private async Task<int> SyncBatchAsync(
        IReadOnlyList<Game> games,
        IReadOnlyDictionary<string, ThumbnailEntry> entryMap,
        bool allowSteamFallback,
        CancellationToken cancellationToken)
    {
        if (games.Count == 0)
            return 0;

        var batchSynced = 0;
        using var throttle = new SemaphoreSlim(MaxConcurrentDownloads, MaxConcurrentDownloads);

        var tasks = games.Select(async game =>
        {
            await throttle.WaitAsync(cancellationToken).ConfigureAwait(false);
            try
            {
                var updated = await SyncGameThumbnailAsync(game, entryMap, allowSteamFallback, cancellationToken).ConfigureAwait(false);
                if (updated)
                    Interlocked.Increment(ref batchSynced);
            }
            finally
            {
                throttle.Release();
            }
        });

        await Task.WhenAll(tasks).ConfigureAwait(false);
        return batchSynced;
    }

    private async Task<ThumbnailManifest?> GetThumbnailManifestAsync(CancellationToken cancellationToken = default)
    {
        try
        {
            using var timeoutCts = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
            timeoutCts.CancelAfter(_requestTimeout);

            var url = $"{_cloudFrontBaseUrl}manifest.json?t={DateTimeOffset.UtcNow.ToUnixTimeSeconds()}";
            using var request = SharedHttpClient.CreateNoCacheRequest(HttpMethod.Get, url);
            using var response = await _httpClient.SendAsync(request, HttpCompletionOption.ResponseContentRead, timeoutCts.Token).ConfigureAwait(false);
            if (!response.IsSuccessStatusCode)
            {
                Console.WriteLine($"Failed to get thumbnail manifest: HTTP {(int)response.StatusCode}");
                return null;
            }

            var json = await response.Content.ReadAsStringAsync(timeoutCts.Token).ConfigureAwait(false);
            return JsonSerializer.Deserialize<ThumbnailManifest>(json, ManifestJsonOptions);
        }
        catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested)
        {
            Console.WriteLine("Thumbnail manifest request timed out");
            return null;
        }
        catch (OperationCanceledException)
        {
            throw;
        }
        catch (Exception ex)
        {
            Console.WriteLine($"Failed to get thumbnail manifest: {ex.Message}");
            return null;
        }
    }

    private async Task<bool> SyncGameThumbnailAsync(
        Game game,
        IReadOnlyDictionary<string, ThumbnailEntry> entryMap,
        bool allowSteamFallback,
        CancellationToken cancellationToken)
    {
        if (!TryGetSafeThumbnailPath(_localThumbnailsPath, game.Name, out var localPath))
            return false;

        var expectedName = $"{game.Name}.jpg";
        if (entryMap.TryGetValue(expectedName, out var thumbnailEntry) &&
            thumbnailEntry != null &&
            !string.IsNullOrWhiteSpace(thumbnailEntry.Url))
        {
            // Skip if local cached version already matches manifest SHA-256
            if (File.Exists(localPath) && !string.IsNullOrWhiteSpace(thumbnailEntry.Sha256))
            {
                if (await AtomicFile.VerifySha256Async(localPath, thumbnailEntry.Sha256, cancellationToken).ConfigureAwait(false))
                    return false;
            }

            // Skip if packaged version already matches manifest SHA-256
            var packagedPath = FindFileCaseInsensitive(_packagedThumbnailsPath, expectedName);
            if (packagedPath != null && !string.IsNullOrWhiteSpace(thumbnailEntry.Sha256))
            {
                if (await AtomicFile.VerifySha256Async(packagedPath, thumbnailEntry.Sha256, cancellationToken).ConfigureAwait(false))
                    return false;
            }

            if (AtomicFile.IsTrustedHttpsUrl(thumbnailEntry.Url, SharedHttpClient.TrustedDownloadHosts))
            {
                try
                {
                    cancellationToken.ThrowIfCancellationRequested();
                    Directory.CreateDirectory(_localThumbnailsPath);

                    using var timeoutCts = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
                    timeoutCts.CancelAfter(_requestTimeout);

                    var imageData = await _httpClient.GetByteArrayAsync(thumbnailEntry.Url, timeoutCts.Token).ConfigureAwait(false);
                    if (imageData.Length > 0)
                    {
                        if (!string.IsNullOrWhiteSpace(thumbnailEntry.Sha256))
                        {
                            var actualHash = Convert.ToHexString(SHA256.HashData(imageData));
                            if (!string.Equals(actualHash, thumbnailEntry.Sha256.Trim(), StringComparison.OrdinalIgnoreCase))
                            {
                                Console.WriteLine($"Thumbnail SHA-256 mismatch for {game.Name}");
                                return false;
                            }
                        }

                        await AtomicFile.WriteAllBytesAsync(localPath, imageData, cancellationToken).ConfigureAwait(false);
                        return true;
                    }
                }
                catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested)
                {
                    Console.WriteLine($"Thumbnail download for {game.Name} timed out");
                }
                catch (OperationCanceledException)
                {
                    throw;
                }
                catch (Exception ex)
                {
                    Console.WriteLine($"Failed to download thumbnail for {game.Name}: {ex.Message}");
                }
            }
        }

        // Fallback: if an installed supported game still has no thumbnail, try Steam CDN artwork.
        if (allowSteamFallback && GetThumbnailPath(game.Name) == null)
        {
            var appId = SteamManifestIndex.IsValidAppId(game.SteamAppId)
                ? game.SteamAppId
                : (!string.IsNullOrWhiteSpace(game.Path) ? SteamManifestIndex.FindAppIdForPath(game.Path) : null);

            if (!string.IsNullOrWhiteSpace(appId))
            {
                return await _steamArtwork.DownloadMissingAsync(appId, localPath, cancellationToken).ConfigureAwait(false);
            }
        }

        return false;
    }

    private static bool TryGetSafeThumbnailPath(string baseDir, string gameName, out string fullPath)
    {
        fullPath = string.Empty;
        if (string.IsNullOrWhiteSpace(gameName) ||
            gameName.Contains('/') || gameName.Contains('\\') || gameName.Contains("..") || gameName.Contains(':'))
        {
            return false;
        }

        var fullBase = Path.GetFullPath(baseDir);
        var candidate = Path.GetFullPath(Path.Combine(fullBase, $"{gameName}.jpg"));
        var prefix = fullBase.EndsWith(Path.DirectorySeparatorChar) ? fullBase : fullBase + Path.DirectorySeparatorChar;
        var comparison = OperatingSystem.IsWindows() ? StringComparison.OrdinalIgnoreCase : StringComparison.Ordinal;
        if (!candidate.StartsWith(prefix, comparison))
            return false;

        fullPath = candidate;
        return true;
    }

    public void Dispose()
    {
        if (_ownsHttpClient)
            _httpClient.Dispose();
        _syncGate.Dispose();
    }
}

/// <summary>
/// Thumbnail manifest from CloudFront (lowercase JSON properties).
/// </summary>
public class ThumbnailManifest
{
    [JsonPropertyName("thumbnails")]
    public List<ThumbnailEntry> Thumbnails { get; set; } = new();
}

/// <summary>
/// Individual thumbnail entry in the manifest.
/// </summary>
public class ThumbnailEntry
{
    [JsonPropertyName("filename")]
    public string Filename { get; set; } = string.Empty;

    [JsonPropertyName("url")]
    public string Url { get; set; } = string.Empty;

    [JsonPropertyName("size")]
    public long Size { get; set; }

    [JsonPropertyName("sha256")]
    public string Sha256 { get; set; } = string.Empty;

    [JsonPropertyName("updated")]
    public string Updated { get; set; } = string.Empty;
}
