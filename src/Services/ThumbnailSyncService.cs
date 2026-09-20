using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Net.Http;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using UltraPlusModManager.Models;
using UltraPlusModManager.Services.Initialization;

namespace UltraPlusModManager.Services
{
    public class ThumbnailSyncService : IInitializableService
    {
        private readonly HttpClient _httpClient;
        private readonly SteamArtworkService _steamArtworkService;
        private readonly string _s3BaseUrl = "https://d25cpafae92g0h.cloudfront.net/thumbnails/";
        private readonly string _localThumbnailsPath;
        private readonly TimeSpan _requestTimeout = TimeSpan.FromSeconds(10);
        
        /// <summary>
        /// Gets a value indicating whether the service has been successfully initialized.
        /// </summary>
        public bool IsInitialized { get; private set; }
        
        /// <summary>
        /// Event raised when thumbnails have been updated.
        /// </summary>
        public event Action ThumbnailsUpdated;

        public ThumbnailSyncService()
        {
            // Use a longer timeout for the HttpClient itself, but we'll use per-request timeouts
            _httpClient = new HttpClient { Timeout = TimeSpan.FromSeconds(30) };
            _httpClient.DefaultRequestHeaders.Add("User-Agent", "UltraPlusModManager/1.0");
            _steamArtworkService = new SteamArtworkService(_httpClient);
            _localThumbnailsPath = Path.Combine(PathService.GetDataPath(), "Thumbnails");
        }

        /// <summary>
        /// Initializes the thumbnail sync service.
        /// </summary>
        /// <param name="cancellationToken">Token to cancel the initialization operation.</param>
        public Task InitializeAsync(CancellationToken cancellationToken = default)
        {
            cancellationToken.ThrowIfCancellationRequested();
            
            // Ensure the thumbnails directory exists
            Directory.CreateDirectory(_localThumbnailsPath);
            
            IsInitialized = true;
            System.Diagnostics.Debug.WriteLine("ThumbnailSyncService initialized");
            
            return Task.CompletedTask;
        }

        /// <summary>
        /// Synchronizes missing thumbnails for the specified games.
        /// </summary>
        /// <param name="games">The games to sync thumbnails for.</param>
        /// <param name="cancellationToken">Token to cancel the operation.</param>
        /// <returns>True if any thumbnails were synced, false otherwise.</returns>
        public async Task<bool> SyncMissingThumbnailsAsync(IEnumerable<Game> games, CancellationToken cancellationToken = default)
        {
            try
            {
                cancellationToken.ThrowIfCancellationRequested();
                
                var snapshot = games?.ToList() ?? new List<Game>();
                var syncedCount = 0;
                foreach (var game in snapshot.Where(game => UnsupportedGameLayout.IsUnsupportedGameKey(game.Name)))
                {
                    cancellationToken.ThrowIfCancellationRequested();
                    var localPath = Path.Combine(_localThumbnailsPath, $"{game.Name}.jpg");
                    if (File.Exists(localPath)) continue;
                    var appId = SteamManifestIndex.IsValidAppId(game.SteamAppId)
                        ? game.SteamAppId
                        : SteamManifestIndex.FindAppIdForPath(game.Path);
                    if (await _steamArtworkService.DownloadMissingAsync(appId, localPath, cancellationToken))
                    {
                        syncedCount++;
                        ThumbnailsUpdated?.Invoke();
                    }
                }
                var supportedGames = snapshot.Where(game => !UnsupportedGameLayout.IsUnsupportedGameKey(game.Name)).ToList();
                if (supportedGames.Count == 0) return syncedCount > 0;

                System.Diagnostics.Debug.WriteLine($"Starting thumbnail sync for {supportedGames.Count} supported games");
                var manifest = await GetThumbnailManifestAsync(cancellationToken);
                if (manifest == null) 
                {
                    System.Diagnostics.Debug.WriteLine("Failed to get thumbnail manifest");
                    return syncedCount > 0;
                }

                System.Diagnostics.Debug.WriteLine($"Got manifest with {manifest.thumbnails?.Count ?? 0} thumbnails");
                foreach (var game in supportedGames)
                {
                    cancellationToken.ThrowIfCancellationRequested();
                    
                    if (await SyncGameThumbnailAsync(game.Name, manifest, cancellationToken))
                        syncedCount++;
                }

                System.Diagnostics.Debug.WriteLine($"Synced {syncedCount} thumbnails");
                if (syncedCount > 0)
                    ThumbnailsUpdated?.Invoke();
                return syncedCount > 0;
            }
            catch (OperationCanceledException)
            {
                System.Diagnostics.Debug.WriteLine("Thumbnail sync was cancelled");
                throw;
            }
            catch (Exception ex)
            {
                System.Diagnostics.Debug.WriteLine($"Thumbnail sync failed: {ex.Message}");
                return false;
            }
        }

        private async Task<ThumbnailManifest> GetThumbnailManifestAsync(CancellationToken cancellationToken = default)
        {
            try
            {
                using var timeoutCts = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
                timeoutCts.CancelAfter(_requestTimeout);
                
                var response = await _httpClient.GetStringAsync($"{_s3BaseUrl}manifest.json", timeoutCts.Token);
                System.Diagnostics.Debug.WriteLine($"Manifest response: {response}");
                return JsonSerializer.Deserialize<ThumbnailManifest>(response);
            }
            catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested)
            {
                System.Diagnostics.Debug.WriteLine("Manifest request timed out after 10 seconds");
                return null;
            }
            catch (OperationCanceledException)
            {
                throw; // Re-throw if it was the original cancellation token
            }
            catch (Exception ex)
            {
                System.Diagnostics.Debug.WriteLine($"Failed to get manifest: {ex.GetType().Name} - {ex.Message}");
                if (ex.InnerException != null)
                    System.Diagnostics.Debug.WriteLine($"Inner exception: {ex.InnerException.Message}");
                return null;
            }
        }

        private async Task<bool> SyncGameThumbnailAsync(string gameName, ThumbnailManifest manifest, CancellationToken cancellationToken = default)
        {
            var localPath = Path.Combine(_localThumbnailsPath, $"{gameName}.jpg");
            System.Diagnostics.Debug.WriteLine($"Checking thumbnail for {gameName} at {localPath}");
            
            var thumbnailEntry = manifest.thumbnails?.Find(t => t.filename == $"{gameName}.jpg");
            if (thumbnailEntry == null) 
            {
                System.Diagnostics.Debug.WriteLine($"No thumbnail entry found for {gameName}.jpg");
                return false;
            }
            
            // Check AppData thumbnail first
            if (File.Exists(localPath) && !string.IsNullOrEmpty(thumbnailEntry.sha256))
            {
                var localHash = System.Security.Cryptography.SHA256.HashData(File.ReadAllBytes(localPath));
                var localHashString = Convert.ToHexString(localHash).ToLowerInvariant();
                if (localHashString == thumbnailEntry.sha256.ToLowerInvariant())
                {
                    System.Diagnostics.Debug.WriteLine($"AppData thumbnail for {gameName} is up to date");
                    return false;
                }
            }
            
            // Check packaged thumbnail if no AppData version or it's outdated
            var packagedPath = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "Assets", "Thumbnails", $"{gameName}.jpg");
            if (File.Exists(packagedPath) && !string.IsNullOrEmpty(thumbnailEntry.sha256))
            {
                var packagedHash = System.Security.Cryptography.SHA256.HashData(File.ReadAllBytes(packagedPath));
                var packagedHashString = Convert.ToHexString(packagedHash).ToLowerInvariant();
                if (packagedHashString == thumbnailEntry.sha256.ToLowerInvariant())
                {
                    System.Diagnostics.Debug.WriteLine($"Packaged thumbnail for {gameName} is up to date");
                    return false;
                }
            }

            try
            {
                cancellationToken.ThrowIfCancellationRequested();
                
                System.Diagnostics.Debug.WriteLine($"Downloading thumbnail for {gameName} from {thumbnailEntry.url}");
                Directory.CreateDirectory(_localThumbnailsPath);
                
                using var timeoutCts = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
                timeoutCts.CancelAfter(_requestTimeout);
                
                var imageData = await _httpClient.GetByteArrayAsync(thumbnailEntry.url, timeoutCts.Token);
                await File.WriteAllBytesAsync(localPath, imageData, cancellationToken);
                System.Diagnostics.Debug.WriteLine($"Successfully downloaded thumbnail for {gameName}");
                return true;
            }
            catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested)
            {
                System.Diagnostics.Debug.WriteLine($"Thumbnail download for {gameName} timed out after 10 seconds");
                return false;
            }
            catch (OperationCanceledException)
            {
                throw; // Re-throw if it was the original cancellation token
            }
            catch (Exception ex)
            {
                System.Diagnostics.Debug.WriteLine($"Failed to download thumbnail for {gameName}: {ex.Message}");
                return false;
            }
        }

        public void Dispose()
        {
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