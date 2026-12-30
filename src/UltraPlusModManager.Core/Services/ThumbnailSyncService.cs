using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Net.Http;
using System.Security.Cryptography;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using UltraPlusModManager.Models;
using UltraPlusModManager.Services.Initialization;

namespace UltraPlusModManager.Services
{
    public class ThumbnailSyncService : IInitializableService, IDisposable
    {
        private readonly HttpClient _httpClient;
        private readonly bool _ownsHttpClient;
        private readonly SteamArtworkService _steamArtworkService;
        private readonly string _s3BaseUrl = "https://d25cpafae92g0h.cloudfront.net/thumbnails/";
        private readonly string _localThumbnailsPath;
        private readonly TimeSpan _requestTimeout = TimeSpan.FromSeconds(10);
        private readonly SemaphoreSlim _syncGate = new(1, 1);
        private const int MaxConcurrentDownloads = 4;

        public bool IsInitialized { get; private set; }

        public event Action ThumbnailsUpdated;

        public ThumbnailSyncService(HttpClient httpClient = null)
        {
            _httpClient = httpClient ?? SharedHttpClient.Instance;
            _ownsHttpClient = false;
            _steamArtworkService = new SteamArtworkService(_httpClient);
            _localThumbnailsPath = Path.Combine(PathService.GetDataPath(), "Thumbnails");
        }

        public Task InitializeAsync(CancellationToken cancellationToken = default)
        {
            cancellationToken.ThrowIfCancellationRequested();
            Directory.CreateDirectory(_localThumbnailsPath);
            IsInitialized = true;
            return Task.CompletedTask;
        }

        public async Task<bool> SyncMissingThumbnailsAsync(IEnumerable<Game> games, CancellationToken cancellationToken = default)
        {
            if (!await _syncGate.WaitAsync(0, cancellationToken).ConfigureAwait(false))
            {
                return false;
            }

            try
            {
                cancellationToken.ThrowIfCancellationRequested();

                var snapshot = games?.ToList() ?? new List<Game>();
                var syncedCount = 0;
                foreach (var game in snapshot.Where(game => UnsupportedGameLayout.IsUnsupportedGameKey(game.Name)))
                {
                    cancellationToken.ThrowIfCancellationRequested();
                    if (!TryGetSafeThumbnailPath(_localThumbnailsPath, game.Name, out var localPath)) continue;
                    if (File.Exists(localPath)) continue;
                    var appId = SteamManifestIndex.IsValidAppId(game.SteamAppId)
                        ? game.SteamAppId
                        : SteamManifestIndex.FindAppIdForPath(game.Path);
                    if (await _steamArtworkService.DownloadMissingAsync(appId, localPath, cancellationToken).ConfigureAwait(false))
                    {
                        syncedCount++;
                        ThumbnailsUpdated?.Invoke();
                    }
                }
                var supportedGames = snapshot
                    .Where(game => !UnsupportedGameLayout.IsUnsupportedGameKey(game.Name))
                    .Select(game => game.Name)
                    .Where(name => !string.IsNullOrWhiteSpace(name))
                    .Distinct(StringComparer.OrdinalIgnoreCase)
                    .ToList();
                if (supportedGames.Count == 0) return syncedCount > 0;

                var manifest = await GetThumbnailManifestAsync(cancellationToken).ConfigureAwait(false);
                if (manifest == null)
                    return syncedCount > 0;

                var entryMap = new Dictionary<string, ThumbnailEntry>(StringComparer.OrdinalIgnoreCase);
                if (manifest.thumbnails != null)
                {
                    foreach (var entry in manifest.thumbnails)
                    {
                        if (!string.IsNullOrEmpty(entry?.filename))
                            entryMap[entry.filename] = entry;
                    }
                }

                using var throttle = new SemaphoreSlim(MaxConcurrentDownloads, MaxConcurrentDownloads);
                var downloadTasks = supportedGames.Select(async gameName =>
                {
                    await throttle.WaitAsync(cancellationToken).ConfigureAwait(false);
                    try
                    {
                        if (await SyncGameThumbnailAsync(gameName, entryMap, cancellationToken).ConfigureAwait(false))
                        {
                            Interlocked.Increment(ref syncedCount);
                        }
                    }
                    finally
                    {
                        throttle.Release();
                    }
                });

                await Task.WhenAll(downloadTasks).ConfigureAwait(false);

                if (syncedCount > 0)
                    ThumbnailsUpdated?.Invoke();
                return syncedCount > 0;
            }
            catch (OperationCanceledException)
            {
                throw;
            }
            catch (Exception ex)
            {
                System.Diagnostics.Debug.WriteLine($"Thumbnail sync failed: {ex.Message}");
                return false;
            }
            finally
            {
                _syncGate.Release();
            }
        }

        private async Task<ThumbnailManifest> GetThumbnailManifestAsync(CancellationToken cancellationToken = default)
        {
            try
            {
                using var timeoutCts = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
                timeoutCts.CancelAfter(_requestTimeout);

                using var request = SharedHttpClient.CreateNoCacheRequest(HttpMethod.Get, $"{_s3BaseUrl}manifest.json");
                using var response = await _httpClient.SendAsync(request, HttpCompletionOption.ResponseContentRead, timeoutCts.Token);
                if (!response.IsSuccessStatusCode) return null;

                var json = await response.Content.ReadAsStringAsync(timeoutCts.Token);
                return JsonSerializer.Deserialize<ThumbnailManifest>(json);
            }
            catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested)
            {
                return null;
            }
            catch (OperationCanceledException)
            {
                throw;
            }
            catch (Exception ex)
            {
                System.Diagnostics.Debug.WriteLine($"Failed to get thumbnail manifest: {ex.Message}");
                return null;
            }
        }

        private async Task<bool> SyncGameThumbnailAsync(string gameName, IReadOnlyDictionary<string, ThumbnailEntry> entryMap, CancellationToken cancellationToken = default)
        {
            if (!TryGetSafeThumbnailPath(_localThumbnailsPath, gameName, out var localPath))
                return false;

            var expectedName = $"{gameName}.jpg";
            if (!entryMap.TryGetValue(expectedName, out var thumbnailEntry) || thumbnailEntry == null)
                return false;

            if (File.Exists(localPath) && !string.IsNullOrEmpty(thumbnailEntry.sha256))
            {
                if (await AtomicFile.VerifySha256Async(localPath, thumbnailEntry.sha256, cancellationToken))
                    return false;
            }

            if (TryGetSafeThumbnailPath(Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "Assets", "Thumbnails"), gameName, out var packagedPath) &&
                File.Exists(packagedPath) && !string.IsNullOrEmpty(thumbnailEntry.sha256))
            {
                if (await AtomicFile.VerifySha256Async(packagedPath, thumbnailEntry.sha256, cancellationToken))
                    return false;
            }

            if (!AtomicFile.IsTrustedHttpsUrl(thumbnailEntry.url, SharedHttpClient.TrustedDownloadHosts))
                return false;

            try
            {
                cancellationToken.ThrowIfCancellationRequested();
                Directory.CreateDirectory(_localThumbnailsPath);

                using var timeoutCts = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
                timeoutCts.CancelAfter(_requestTimeout);

                var imageData = await _httpClient.GetByteArrayAsync(thumbnailEntry.url, timeoutCts.Token);
                if (!string.IsNullOrWhiteSpace(thumbnailEntry.sha256))
                {
                    var actualHash = Convert.ToHexString(SHA256.HashData(imageData));
                    if (!string.Equals(actualHash, thumbnailEntry.sha256.Trim(), StringComparison.OrdinalIgnoreCase))
                    {
                        System.Diagnostics.Debug.WriteLine($"Thumbnail SHA-256 mismatch for {gameName}");
                        return false;
                    }
                }

                await AtomicFile.WriteAllBytesAsync(localPath, imageData, cancellationToken);
                return true;
            }
            catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested)
            {
                return false;
            }
            catch (OperationCanceledException)
            {
                throw;
            }
            catch (Exception ex)
            {
                System.Diagnostics.Debug.WriteLine($"Failed to download thumbnail for {gameName}: {ex.Message}");
                return false;
            }
        }

        private static bool TryGetSafeThumbnailPath(string baseDir, string gameName, out string fullPath)
        {
            fullPath = null;
            if (string.IsNullOrWhiteSpace(gameName) ||
                gameName.Contains('/') || gameName.Contains('\\') || gameName.Contains("..") || gameName.Contains(':'))
            {
                return false;
            }

            var fullBase = Path.GetFullPath(baseDir);
            var candidate = Path.GetFullPath(Path.Combine(fullBase, $"{gameName}.jpg"));
            var prefix = fullBase.EndsWith(Path.DirectorySeparatorChar) ? fullBase : fullBase + Path.DirectorySeparatorChar;
            if (!candidate.StartsWith(prefix, StringComparison.OrdinalIgnoreCase))
                return false;

            fullPath = candidate;
            return true;
        }

        public void Dispose()
        {
            if (_ownsHttpClient)
                _httpClient?.Dispose();
        }
    }

    public class ThumbnailManifest
    {
        public List<ThumbnailEntry> thumbnails { get; set; } = new();
    }

    public class ThumbnailEntry
    {
        public string filename { get; set; }
        public string url { get; set; }
        public long size { get; set; }
        public string sha256 { get; set; }
        public string updated { get; set; }
    }
}
