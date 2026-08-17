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
        private readonly string _descriptionOverridesUrl = "https://d25cpafae92g0h.cloudfront.net/description_overrides.json";
        private readonly string _nameOverridesUrl = "https://d25cpafae92g0h.cloudfront.net/name_overrides.json";
        private readonly string _uiCategoriesUrl = "https://d25cpafae92g0h.cloudfront.net/ui_categories.json";
        private readonly string _faqUrl = "https://d25cpafae92g0h.cloudfront.net/faq.json";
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

        /// <summary>
        /// Checks if a newer version of description_overrides.json is available on CloudFront.
        /// Uses HEAD request to check Last-Modified header and compares with local file timestamp.
        /// </summary>
        /// <param name="cancellationToken">Token to cancel the operation.</param>
        /// <returns>True if an update is available, false otherwise.</returns>
        public async Task<bool> CheckForDescriptionOverridesUpdate(CancellationToken cancellationToken = default)
        {
            try
            {
                using var timeoutCts = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
                timeoutCts.CancelAfter(RequestTimeout);
                
                var url = $"{_descriptionOverridesUrl}?t={DateTimeOffset.UtcNow.ToUnixTimeSeconds()}";
                var response = await _httpClient.GetAsync(url, HttpCompletionOption.ResponseHeadersRead, timeoutCts.Token);
                if (!response.IsSuccessStatusCode) return false;
                
                var lastModified = response.Content.Headers.LastModified?.DateTime;
                if (!lastModified.HasValue) return false;
                
                var localPath = GetLocalDescriptionOverridesPath();
                if (!File.Exists(localPath)) return true;
                
                var localLastWrite = File.GetLastWriteTimeUtc(localPath);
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

        /// <summary>
        /// Checks whether a newer name_overrides.json is available on CloudFront.
        /// </summary>
        public async Task<bool> CheckForNameOverridesUpdate(CancellationToken cancellationToken = default)
        {
            try
            {
                using var timeoutCts = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
                timeoutCts.CancelAfter(RequestTimeout);

                var url = $"{_nameOverridesUrl}?t={DateTimeOffset.UtcNow.ToUnixTimeSeconds()}";
                var response = await _httpClient.GetAsync(url, HttpCompletionOption.ResponseHeadersRead, timeoutCts.Token);
                if (!response.IsSuccessStatusCode) return false;

                var lastModified = response.Content.Headers.LastModified?.DateTime;
                if (!lastModified.HasValue) return false;

                var localPath = GetLocalNameOverridesPath();
                if (!File.Exists(localPath)) return true;

                return lastModified.Value > File.GetLastWriteTimeUtc(localPath);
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
        /// Checks if a newer version of ui_categories.json is available on CloudFront.
        /// Uses GET request to check Last-Modified header and compares with local file timestamp.
        /// </summary>
        /// <param name="cancellationToken">Token to cancel the operation.</param>
        /// <returns>True if an update is available, false otherwise.</returns>
        public async Task<bool> CheckForUiCategoriesUpdate(CancellationToken cancellationToken = default)
        {
            try
            {
                using var timeoutCts = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
                timeoutCts.CancelAfter(RequestTimeout);
                
                var url = $"{_uiCategoriesUrl}?t={DateTimeOffset.UtcNow.ToUnixTimeSeconds()}";
                var response = await _httpClient.GetAsync(url, HttpCompletionOption.ResponseHeadersRead, timeoutCts.Token);
                if (!response.IsSuccessStatusCode) return false;
                
                var lastModified = response.Content.Headers.LastModified?.DateTime;
                if (!lastModified.HasValue) return false;
                
                var localPath = GetLocalUiCategoriesPath();
                if (!File.Exists(localPath)) return true;
                
                var localLastWrite = File.GetLastWriteTimeUtc(localPath);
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

        /// <summary>
        /// Downloads the latest description_overrides.json from CloudFront and saves it to the local cache.
        /// Validates the JSON content before saving to ensure it's a valid dictionary format.
        /// </summary>
        /// <param name="cancellationToken">Token to cancel the operation.</param>
        /// <returns>True if the update was successful, false otherwise.</returns>
        public async Task<bool> UpdateDescriptionOverrides(CancellationToken cancellationToken = default)
        {
            try
            {
                using var timeoutCts = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
                timeoutCts.CancelAfter(RequestTimeout);
                
                var url = $"{_descriptionOverridesUrl}?t={DateTimeOffset.UtcNow.ToUnixTimeSeconds()}";
                var content = await _httpClient.GetStringAsync(url, timeoutCts.Token);
                
                // Validate JSON before saving - must be a valid Dictionary<string, string>
                var options = new JsonSerializerOptions { AllowTrailingCommas = true };
                JsonSerializer.Deserialize<System.Collections.Generic.Dictionary<string, string>>(content, options);
                
                var path = GetLocalDescriptionOverridesPath();
                Directory.CreateDirectory(Path.GetDirectoryName(path)!);
                await File.WriteAllTextAsync(path, content, timeoutCts.Token);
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

        /// <summary>
        /// Downloads and validates the latest name_overrides.json from CloudFront.
        /// </summary>
        public async Task<bool> UpdateNameOverrides(CancellationToken cancellationToken = default)
        {
            try
            {
                using var timeoutCts = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
                timeoutCts.CancelAfter(RequestTimeout);

                var url = $"{_nameOverridesUrl}?t={DateTimeOffset.UtcNow.ToUnixTimeSeconds()}";
                var content = await _httpClient.GetStringAsync(url, timeoutCts.Token);

                var options = new JsonSerializerOptions { AllowTrailingCommas = true };
                var overrides = JsonSerializer.Deserialize<System.Collections.Generic.Dictionary<string, string>>(content, options);
                if (overrides == null)
                    return false;

                var path = GetLocalNameOverridesPath();
                Directory.CreateDirectory(Path.GetDirectoryName(path)!);
                await File.WriteAllTextAsync(path, content, timeoutCts.Token);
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

        /// <summary>
        /// Downloads the latest ui_categories.json from CloudFront and saves it to the local cache.
        /// Validates the JSON content before saving to ensure it's a valid dictionary of string to list of strings.
        /// </summary>
        /// <param name="cancellationToken">Token to cancel the operation.</param>
        /// <returns>True if the update was successful, false otherwise.</returns>
        public async Task<bool> UpdateUiCategories(CancellationToken cancellationToken = default)
        {
            try
            {
                using var timeoutCts = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
                timeoutCts.CancelAfter(RequestTimeout);
                
                var url = $"{_uiCategoriesUrl}?t={DateTimeOffset.UtcNow.ToUnixTimeSeconds()}";
                var content = await _httpClient.GetStringAsync(url, timeoutCts.Token);
                
                // Validate JSON before saving - must be a valid Dictionary<string, List<string>>
                var options = new JsonSerializerOptions { AllowTrailingCommas = true };
                JsonSerializer.Deserialize<System.Collections.Generic.Dictionary<string, System.Collections.Generic.List<string>>>(content, options);
                
                var path = GetLocalUiCategoriesPath();
                Directory.CreateDirectory(Path.GetDirectoryName(path)!);
                await File.WriteAllTextAsync(path, content, timeoutCts.Token);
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

        /// <summary>
        /// Checks if a newer version of faq.json is available on CloudFront.
        /// Uses GET request to check Last-Modified header and compares with local file timestamp.
        /// </summary>
        /// <param name="cancellationToken">Token to cancel the operation.</param>
        /// <returns>True if an update is available, false otherwise.</returns>
        public async Task<bool> CheckForFaqUpdate(CancellationToken cancellationToken = default)
        {
            try
            {
                using var timeoutCts = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
                timeoutCts.CancelAfter(RequestTimeout);

                var url = $"{_faqUrl}?t={DateTimeOffset.UtcNow.ToUnixTimeSeconds()}";
                var response = await _httpClient.GetAsync(url, HttpCompletionOption.ResponseHeadersRead, timeoutCts.Token);
                if (!response.IsSuccessStatusCode) return false;

                var lastModified = response.Content.Headers.LastModified?.DateTime;
                if (!lastModified.HasValue) return false;

                var localPath = GetLocalFaqPath();
                if (!File.Exists(localPath)) return true;

                var localLastWrite = File.GetLastWriteTimeUtc(localPath);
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

        /// <summary>
        /// Downloads the latest faq.json from CloudFront and saves it to the local cache.
        /// Validates the JSON content before saving to ensure it's a valid list of FAQ entries.
        /// </summary>
        /// <param name="cancellationToken">Token to cancel the operation.</param>
        /// <returns>True if the update was successful, false otherwise.</returns>
        public async Task<bool> UpdateFaq(CancellationToken cancellationToken = default)
        {
            try
            {
                using var timeoutCts = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
                timeoutCts.CancelAfter(RequestTimeout);

                var url = $"{_faqUrl}?t={DateTimeOffset.UtcNow.ToUnixTimeSeconds()}";
                var content = await _httpClient.GetStringAsync(url, timeoutCts.Token);

                // Validate JSON before saving - must be a valid list of FAQ entries
                var options = new JsonSerializerOptions { AllowTrailingCommas = true, PropertyNameCaseInsensitive = true };
                JsonSerializer.Deserialize<System.Collections.Generic.List<Models.FaqEntry>>(content, options);

                var path = GetLocalFaqPath();
                Directory.CreateDirectory(Path.GetDirectoryName(path)!);
                await File.WriteAllTextAsync(path, content, timeoutCts.Token);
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

        /// <summary>
        /// Gets the local file path for the cached description_overrides.json file.
        /// </summary>
        /// <returns>The full path to the local description overrides cache file.</returns>
        private string GetLocalDescriptionOverridesPath()
        {
            return Path.Combine(PathService.GetDataPath(), "description_overrides.json");
        }

        /// <summary>
        /// Gets the local file path for the cached name_overrides.json file.
        /// </summary>
        private string GetLocalNameOverridesPath()
        {
            return Path.Combine(PathService.GetDataPath(), "name_overrides.json");
        }

        /// <summary>
        /// Gets the local file path for the cached ui_categories.json file.
        /// </summary>
        /// <returns>The full path to the local UI categories cache file.</returns>
        private string GetLocalUiCategoriesPath()
        {
            return Path.Combine(PathService.GetDataPath(), "ui_categories.json");
        }

        /// <summary>
        /// Gets the local file path for the cached faq.json file.
        /// </summary>
        /// <returns>The full path to the local FAQ cache file.</returns>
        private string GetLocalFaqPath()
        {
            return Path.Combine(PathService.GetDataPath(), "faq.json");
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