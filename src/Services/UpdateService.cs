using System;
using System.Diagnostics;
using System.IO;
using System.Net.Http;
using System.Reflection;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using UltraPlusModManager.Models;
using UltraPlusModManager.Services.Initialization;

namespace UltraPlusModManager.Services
{
    public class UpdateService : IInitializableService
    {
        private readonly HttpClient _httpClient;
        private readonly string _s3BaseUrl = "https://d25cpafae92g0h.cloudfront.net/";
        private readonly string _gameDataUrl = "https://d25cpafae92g0h.cloudfront.net/gamedata.json";
        private readonly string _gamesTableUrl = "https://d25cpafae92g0h.cloudfront.net/GAMES_TABLE.html";
        private readonly string _versionUrl = "https://d25cpafae92g0h.cloudfront.net/version.json";
        private readonly string _modsManifestFile = "mods_manifest.json";
        private readonly string _addonsManifestFile = "addons_manifest.json";
        
        /// <summary>
        /// Timeout for individual network requests (10 seconds per requirement 4.3)
        /// </summary>
        private static readonly TimeSpan RequestTimeout = TimeSpan.FromSeconds(10);

        /// <summary>
        /// Gets a value indicating whether the service has been initialized.
        /// </summary>
        public bool IsInitialized { get; private set; }

        /// <summary>
        /// Event raised when manifests are updated.
        /// The string parameter contains the name of the updated manifest.
        /// </summary>
        public event Action<string>? ManifestUpdated;

        public UpdateService()
        {
            _httpClient = new HttpClient();
            _httpClient.DefaultRequestHeaders.Add("User-Agent", "UltraPlusModManager");
            _httpClient.DefaultRequestHeaders.CacheControl = new System.Net.Http.Headers.CacheControlHeaderValue { NoCache = true };
        }

        /// <summary>
        /// Initializes the UpdateService.
        /// </summary>
        /// <param name="cancellationToken">Token to cancel the initialization operation.</param>
        public Task InitializeAsync(CancellationToken cancellationToken = default)
        {
            cancellationToken.ThrowIfCancellationRequested();
            IsInitialized = true;
            return Task.CompletedTask;
        }

        public async Task<bool> CheckForGameDataUpdate(CancellationToken cancellationToken = default)
        {
            try
            {
                using var timeoutCts = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
                timeoutCts.CancelAfter(RequestTimeout);
                
                var url = $"{_gameDataUrl}?t={DateTimeOffset.UtcNow.ToUnixTimeSeconds()}";
                var response = await _httpClient.GetAsync(url, HttpCompletionOption.ResponseHeadersRead, timeoutCts.Token);
                if (!response.IsSuccessStatusCode) return false;
                
                var lastModified = response.Content.Headers.LastModified?.DateTime;
                if (!lastModified.HasValue) return false;
                
                var localGameDataPath = GetLocalGameDataPath();
                if (!File.Exists(localGameDataPath)) return true;
                
                var localLastWrite = File.GetLastWriteTimeUtc(localGameDataPath);
                return lastModified.Value > localLastWrite;
            }
            catch (OperationCanceledException)
            {
                throw;
            }
            catch
            {
                return false;
            }
        }

        public async Task<bool> UpdateGameData(CancellationToken cancellationToken = default)
        {
            try
            {
                using var timeoutCts = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
                timeoutCts.CancelAfter(RequestTimeout);
                
                var url = $"{_gameDataUrl}?t={DateTimeOffset.UtcNow.ToUnixTimeSeconds()}";
                var gameDataContent = await _httpClient.GetStringAsync(url, timeoutCts.Token);
                var gameDataPath = GetLocalGameDataPath();
                Directory.CreateDirectory(Path.GetDirectoryName(gameDataPath)!);
                await File.WriteAllTextAsync(gameDataPath, gameDataContent, timeoutCts.Token);
                return true;
            }
            catch (OperationCanceledException)
            {
                throw;
            }
            catch
            {
                return false;
            }
        }

        public async Task<bool> UpdateGamesTable(CancellationToken cancellationToken = default)
        {
            try
            {
                using var timeoutCts = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
                timeoutCts.CancelAfter(RequestTimeout);
                
                var url = $"{_gamesTableUrl}?t={DateTimeOffset.UtcNow.ToUnixTimeSeconds()}";
                var tableContent = await _httpClient.GetStringAsync(url, timeoutCts.Token);
                var tablePath = GetLocalGamesTablePath();
                Directory.CreateDirectory(Path.GetDirectoryName(tablePath)!);
                await File.WriteAllTextAsync(tablePath, tableContent, timeoutCts.Token);
                return true;
            }
            catch (OperationCanceledException)
            {
                throw;
            }
            catch
            {
                return false;
            }
        }

        public async Task<bool> UpdateManifests(CancellationToken cancellationToken = default)
        {
            var modsSuccess = await UpdateManifestIfNeeded(_modsManifestFile, cancellationToken);
            var addonsSuccess = await UpdateManifestIfNeeded(_addonsManifestFile, cancellationToken);
            return modsSuccess && addonsSuccess;
        }

        /// <summary>
        /// Checks if a manifest needs updating by comparing Last-Modified header with local file time.
        /// Only downloads if the remote file is newer, saving bandwidth and time.
        /// </summary>
        private async Task<bool> UpdateManifestIfNeeded(string manifestFile, CancellationToken cancellationToken = default)
        {
            try
            {
                var manifestPath = GetLocalManifestPath(manifestFile);
                
                // Check if we need to update using HEAD request
                if (File.Exists(manifestPath))
                {
                    var needsUpdate = await CheckManifestNeedsUpdate(manifestFile, manifestPath, cancellationToken);
                    if (!needsUpdate)
                    {
                        // Manifest is up to date, no download needed
                        return true;
                    }
                }
                
                // Download the manifest
                return await DownloadManifest(manifestFile, manifestPath, cancellationToken);
            }
            catch (OperationCanceledException)
            {
                throw;
            }
            catch
            {
                return false;
            }
        }

        /// <summary>
        /// Checks if a manifest needs updating by comparing remote Last-Modified with local file time.
        /// Uses HTTP HEAD request for minimal bandwidth.
        /// </summary>
        private async Task<bool> CheckManifestNeedsUpdate(string manifestFile, string localPath, CancellationToken cancellationToken)
        {
            try
            {
                using var timeoutCts = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
                timeoutCts.CancelAfter(RequestTimeout);
                
                var url = $"{_s3BaseUrl}{manifestFile}";
                using var request = new HttpRequestMessage(HttpMethod.Head, url);
                var response = await _httpClient.SendAsync(request, timeoutCts.Token);
                
                if (!response.IsSuccessStatusCode)
                {
                    // Can't determine freshness, assume update needed
                    return true;
                }
                
                var lastModified = response.Content.Headers.LastModified?.UtcDateTime;
                if (!lastModified.HasValue)
                {
                    // No Last-Modified header, assume update needed
                    return true;
                }
                
                var localLastWrite = File.GetLastWriteTimeUtc(localPath);
                
                // Add 1 second tolerance for filesystem time precision
                return lastModified.Value > localLastWrite.AddSeconds(1);
            }
            catch (OperationCanceledException)
            {
                throw;
            }
            catch
            {
                // On error, assume update needed
                return true;
            }
        }

        /// <summary>
        /// Downloads a manifest file and saves it locally.
        /// </summary>
        private async Task<bool> DownloadManifest(string manifestFile, string manifestPath, CancellationToken cancellationToken)
        {
            try
            {
                using var timeoutCts = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
                timeoutCts.CancelAfter(RequestTimeout);
                
                var url = $"{_s3BaseUrl}{manifestFile}?t={DateTimeOffset.UtcNow.ToUnixTimeSeconds()}";
                var response = await _httpClient.GetAsync(url, timeoutCts.Token);
                response.EnsureSuccessStatusCode();
                
                var manifestContent = await response.Content.ReadAsStringAsync(timeoutCts.Token);
                
                Directory.CreateDirectory(Path.GetDirectoryName(manifestPath)!);
                await File.WriteAllTextAsync(manifestPath, manifestContent, timeoutCts.Token);
                
                // Set local file time to match server's Last-Modified for accurate future comparisons
                var lastModified = response.Content.Headers.LastModified?.UtcDateTime;
                if (lastModified.HasValue)
                {
                    File.SetLastWriteTimeUtc(manifestPath, lastModified.Value);
                }
                
                // Raise the ManifestUpdated event
                ManifestUpdated?.Invoke(manifestFile);
                
                return true;
            }
            catch (OperationCanceledException)
            {
                throw;
            }
            catch
            {
                return false;
            }
        }

        private string GetLocalGameDataPath()
        {
            return Path.Combine(PathService.GetDataPath(), "gamedata.json");
        }

        public static string GetLocalGamesTablePath()
        {
            return Path.Combine(PathService.GetDataPath(), "GAMES_TABLE.html");
        }

        private string GetLocalManifestPath(string manifestFile)
        {
            return Path.Combine(PathService.GetDataPath(), manifestFile);
        }

        public async Task<VersionInfo?> CheckForAppUpdate(CancellationToken cancellationToken = default)
        {
            try
            {
                using var timeoutCts = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
                timeoutCts.CancelAfter(RequestTimeout);
                
                var url = $"{_versionUrl}?t={DateTimeOffset.UtcNow.ToUnixTimeSeconds()}";
                var json = await _httpClient.GetStringAsync(url, timeoutCts.Token);
                var remoteVersion = JsonSerializer.Deserialize<VersionInfo>(json, new JsonSerializerOptions { PropertyNameCaseInsensitive = true });
                
                if (remoteVersion == null) return null;
                
                var currentVersion = Assembly.GetExecutingAssembly().GetName().Version;
                var remoteVer = Version.Parse(remoteVersion.Version);
                
                return remoteVer > currentVersion ? remoteVersion : null;
            }
            catch (OperationCanceledException)
            {
                throw;
            }
            catch
            {
                return null;
            }
        }

        public async Task<bool> DownloadInstaller(string url, string savePath, CancellationToken cancellationToken = default)
        {
            try
            {
                // Use a longer timeout for installer downloads as they can be large
                using var timeoutCts = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
                timeoutCts.CancelAfter(TimeSpan.FromMinutes(5));
                
                var response = await _httpClient.GetAsync(url, timeoutCts.Token);
                response.EnsureSuccessStatusCode();
                
                Directory.CreateDirectory(Path.GetDirectoryName(savePath)!);
                await using var fs = new FileStream(savePath, FileMode.Create);
                await response.Content.CopyToAsync(fs, timeoutCts.Token);
                return true;
            }
            catch (OperationCanceledException)
            {
                throw;
            }
            catch
            {
                return false;
            }
        }

        public void LaunchInstaller(string installerPath)
        {
            Process.Start(new ProcessStartInfo
            {
                FileName = installerPath,
                UseShellExecute = true
            });
        }
    }
}