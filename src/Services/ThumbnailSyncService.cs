using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Net.Http;
using System.Text.Json;
using System.Threading.Tasks;
using UltraPlusModManager.Models;

namespace UltraPlusModManager.Services
{
    public class ThumbnailSyncService
    {
        private readonly HttpClient _httpClient;
        private readonly string _s3BaseUrl = "https://d25cpafae92g0h.cloudfront.net/thumbnails/";
        private readonly string _localThumbnailsPath;
        
        public event Action ThumbnailsUpdated;

        public ThumbnailSyncService()
        {
            _httpClient = new HttpClient { Timeout = TimeSpan.FromSeconds(30) };
            _httpClient.DefaultRequestHeaders.Add("User-Agent", "UltraPlusModManager/1.0");
            _localThumbnailsPath = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "UltraPlusManager", "Thumbnails");
        }

        public async Task<bool> SyncMissingThumbnails(IEnumerable<Game> games)
        {
            try
            {
                System.Diagnostics.Debug.WriteLine($"Starting thumbnail sync for {games?.Count() ?? 0} games");
                var manifest = await GetThumbnailManifest();
                if (manifest == null) 
                {
                    System.Diagnostics.Debug.WriteLine("Failed to get thumbnail manifest");
                    return false;
                }

                System.Diagnostics.Debug.WriteLine($"Got manifest with {manifest.thumbnails?.Count ?? 0} thumbnails");
                var syncedCount = 0;
                foreach (var game in games)
                {
                    if (await SyncGameThumbnail(game.Name, manifest))
                        syncedCount++;
                }

                System.Diagnostics.Debug.WriteLine($"Synced {syncedCount} thumbnails");
                if (syncedCount > 0)
                    ThumbnailsUpdated?.Invoke();
                return syncedCount > 0;
            }
            catch (Exception ex)
            {
                System.Diagnostics.Debug.WriteLine($"Thumbnail sync failed: {ex.Message}");
                return false;
            }
        }

        private async Task<ThumbnailManifest> GetThumbnailManifest()
        {
            try
            {
                var response = await _httpClient.GetStringAsync($"{_s3BaseUrl}manifest.json");
                System.Diagnostics.Debug.WriteLine($"Manifest response: {response}");
                return JsonSerializer.Deserialize<ThumbnailManifest>(response);
            }
            catch (Exception ex)
            {
                System.Diagnostics.Debug.WriteLine($"Failed to get manifest: {ex.GetType().Name} - {ex.Message}");
                if (ex.InnerException != null)
                    System.Diagnostics.Debug.WriteLine($"Inner exception: {ex.InnerException.Message}");
                return null;
            }
        }

        private async Task<bool> SyncGameThumbnail(string gameName, ThumbnailManifest manifest)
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
                System.Diagnostics.Debug.WriteLine($"Downloading thumbnail for {gameName} from {thumbnailEntry.url}");
                Directory.CreateDirectory(_localThumbnailsPath);
                var imageData = await _httpClient.GetByteArrayAsync(thumbnailEntry.url);
                await File.WriteAllBytesAsync(localPath, imageData);
                System.Diagnostics.Debug.WriteLine($"Successfully downloaded thumbnail for {gameName}");
                return true;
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