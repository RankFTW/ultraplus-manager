#nullable enable
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Net;
using System.Net.Http;
using System.Net.Http.Headers;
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
        private readonly string? _dataPathOverride;
        private readonly Func<DateTimeOffset> _utcNow;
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
        private const string ManifestEtagsFileName = "manifest_etags.json";

        private static readonly TimeSpan RequestTimeout = TimeSpan.FromSeconds(10);
        private static readonly TimeSpan ManifestRequestTimeout = TimeSpan.FromSeconds(15);
        private static readonly TimeSpan InstallerDownloadTimeout = TimeSpan.FromMinutes(5);
        private static readonly JsonSerializerOptions TrailingCommaJsonOptions = new() { AllowTrailingCommas = true };
        private static readonly JsonSerializerOptions CaseInsensitiveJsonOptions = new() { PropertyNameCaseInsensitive = true };
        private static readonly JsonSerializerOptions FaqJsonOptions = new() { AllowTrailingCommas = true, PropertyNameCaseInsensitive = true };

        private readonly object _manifestSyncLock = new();
        private Task<bool>? _inFlightManifestUpdate;

        private readonly object _etagLock = new();
        private Dictionary<string, string>? _manifestEtags;

        private readonly object _versionCacheLock = new();
        private string? _lastVersionEtag;
        private VersionInfo? _lastRemoteVersion;

        public bool IsInitialized { get; private set; }

        /// <summary>
        /// UTC timestamp of the most recent successful manifest check (either 304 Not Modified or 200 OK).
        /// </summary>
        public DateTimeOffset? LastManifestCheckUtc { get; private set; }

        public event Action<string>? ManifestUpdated;

        public UpdateService(
            HttpClient? httpClient = null,
            string? dataPath = null,
            Func<DateTimeOffset>? utcNowProvider = null)
        {
            _httpClient = httpClient ?? SharedHttpClient.Instance;
            _dataPathOverride = dataPath;
            _utcNow = utcNowProvider ?? (() => DateTimeOffset.UtcNow);
        }

        public Task InitializeAsync(CancellationToken cancellationToken = default)
        {
            cancellationToken.ThrowIfCancellationRequested();
            IsInitialized = true;
            return Task.CompletedTask;
        }

        public Task<bool> CheckForGameDataUpdate(CancellationToken cancellationToken = default) =>
            CheckRemoteNewerAsync(_gameDataUrl, GetLocalGameDataPath(), cancellationToken);

        public Task<bool> CheckForDescriptionOverridesUpdate(CancellationToken cancellationToken = default) =>
            CheckRemoteNewerAsync(_descriptionOverridesUrl, GetLocalDescriptionOverridesPath(), cancellationToken);

        public Task<bool> CheckForNameOverridesUpdate(CancellationToken cancellationToken = default) =>
            CheckRemoteNewerAsync(_nameOverridesUrl, GetLocalNameOverridesPath(), cancellationToken);

        public Task<bool> CheckForUiCategoriesUpdate(CancellationToken cancellationToken = default) =>
            CheckRemoteNewerAsync(_uiCategoriesUrl, GetLocalUiCategoriesPath(), cancellationToken);

        public Task<bool> CheckForFaqUpdate(CancellationToken cancellationToken = default) =>
            CheckRemoteNewerAsync(_faqUrl, GetLocalFaqPath(), cancellationToken);

        private async Task<bool> CheckRemoteNewerAsync(string baseUrl, string localPath, CancellationToken cancellationToken)
        {
            try
            {
                using var timeoutCts = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
                timeoutCts.CancelAfter(RequestTimeout);

                var url = $"{baseUrl}?t={DateTimeOffset.UtcNow.ToUnixTimeSeconds()}";
                using var request = SharedHttpClient.CreateNoCacheRequest(HttpMethod.Head, url);
                using var response = await _httpClient.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, timeoutCts.Token);
                if (!response.IsSuccessStatusCode) return false;

                var lastModified = response.Content.Headers.LastModified?.UtcDateTime;
                if (!lastModified.HasValue) return false;

                if (!File.Exists(localPath)) return true;

                var localLastWrite = File.GetLastWriteTimeUtc(localPath);
                return lastModified.Value > localLastWrite.AddSeconds(1);
            }
            catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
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
            return await DownloadValidatedTextAsync(
                _gameDataUrl,
                GetLocalGameDataPath(),
                content =>
                {
                    var parsed = JsonSerializer.Deserialize<GameDataFile>(content, CaseInsensitiveJsonOptions);
                    return parsed?.SupportedGames != null && parsed.SupportedGames.Count > 0;
                },
                cancellationToken);
        }

        public async Task<bool> UpdateDescriptionOverrides(CancellationToken cancellationToken = default)
        {
            return await DownloadValidatedTextAsync(
                _descriptionOverridesUrl,
                GetLocalDescriptionOverridesPath(),
                content => JsonSerializer.Deserialize<Dictionary<string, string>>(content, TrailingCommaJsonOptions) != null,
                cancellationToken);
        }

        public async Task<bool> UpdateNameOverrides(CancellationToken cancellationToken = default)
        {
            return await DownloadValidatedTextAsync(
                _nameOverridesUrl,
                GetLocalNameOverridesPath(),
                content => JsonSerializer.Deserialize<Dictionary<string, string>>(content, TrailingCommaJsonOptions) != null,
                cancellationToken);
        }

        public async Task<bool> UpdateUiCategories(CancellationToken cancellationToken = default)
        {
            return await DownloadValidatedTextAsync(
                _uiCategoriesUrl,
                GetLocalUiCategoriesPath(),
                content => JsonSerializer.Deserialize<Dictionary<string, List<string>>>(content, TrailingCommaJsonOptions) != null,
                cancellationToken);
        }

        public async Task<bool> UpdateFaq(CancellationToken cancellationToken = default)
        {
            return await DownloadValidatedTextAsync(
                _faqUrl,
                GetLocalFaqPath(),
                content => JsonSerializer.Deserialize<List<FaqEntry>>(content, FaqJsonOptions) != null,
                cancellationToken);
        }

        public async Task<bool> UpdateGamesTable(CancellationToken cancellationToken = default)
        {
            return await DownloadValidatedTextAsync(
                _gamesTableUrl,
                GetLocalGamesTablePath(),
                content => !string.IsNullOrWhiteSpace(content) && content.Contains("<table", StringComparison.OrdinalIgnoreCase),
                cancellationToken);
        }

        private async Task<bool> DownloadValidatedTextAsync(
            string baseUrl,
            string localPath,
            Func<string, bool> validator,
            CancellationToken cancellationToken)
        {
            try
            {
                using var timeoutCts = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
                timeoutCts.CancelAfter(RequestTimeout);

                var url = $"{baseUrl}?t={DateTimeOffset.UtcNow.ToUnixTimeSeconds()}";
                using var request = SharedHttpClient.CreateNoCacheRequest(HttpMethod.Get, url);
                using var response = await _httpClient.SendAsync(request, HttpCompletionOption.ResponseContentRead, timeoutCts.Token);
                if (!response.IsSuccessStatusCode) return false;

                var content = await response.Content.ReadAsStringAsync(timeoutCts.Token);
                if (!validator(content)) return false;

                await AtomicFile.WriteAllTextAsync(localPath, content, cancellationToken: cancellationToken);

                var lastModified = response.Content.Headers.LastModified?.UtcDateTime;
                if (lastModified.HasValue)
                {
                    try { File.SetLastWriteTimeUtc(localPath, lastModified.Value); } catch { }
                }

                return true;
            }
            catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
            {
                throw;
            }
            catch
            {
                return false;
            }
        }

        public Task<bool> UpdateManifests(CancellationToken cancellationToken = default)
        {
            Task<bool> task;
            lock (_manifestSyncLock)
            {
                task = _inFlightManifestUpdate ??= RunUpdateManifestsAsync();
            }

            return cancellationToken.CanBeCanceled ? task.WaitAsync(cancellationToken) : task;
        }

        /// <summary>
        /// Updates manifests only if at least <paramref name="minInterval"/> has elapsed since the last
        /// successful manifest check (or if either local manifest file is missing).
        /// </summary>
        public Task<bool> UpdateManifestsIfStaleAsync(TimeSpan minInterval, CancellationToken cancellationToken = default)
        {
            var lastCheck = LastManifestCheckUtc;
            if (lastCheck.HasValue &&
                (_utcNow() - lastCheck.Value) < minInterval &&
                File.Exists(GetLocalManifestPath(_modsManifestFile)) &&
                File.Exists(GetLocalManifestPath(_addonsManifestFile)))
            {
                return Task.FromResult(true);
            }

            return UpdateManifests(cancellationToken);
        }

        private readonly record struct ManifestUpdateOutcome(bool Success, bool Updated);

        private async Task<bool> RunUpdateManifestsAsync()
        {
            ManifestUpdateOutcome modsResult = default;
            ManifestUpdateOutcome addonsResult = default;

            try
            {
                var modsTask = UpdateManifestIfNeededAsync(_modsManifestFile);
                var addonsTask = UpdateManifestIfNeededAsync(_addonsManifestFile);
                await Task.WhenAll(modsTask, addonsTask).ConfigureAwait(false);

                modsResult = modsTask.Result;
                addonsResult = addonsTask.Result;

                if (modsResult.Success || addonsResult.Success)
                {
                    LastManifestCheckUtc = _utcNow();
                }
            }
            finally
            {
                lock (_manifestSyncLock)
                {
                    _inFlightManifestUpdate = null;
                }
            }

            // Fire ManifestUpdated only after both manifests finish writing so readers never
            // contend with an in-progress atomic replace or miss the second manifest update.
            if (modsResult.Updated)
                ManifestUpdated?.Invoke(_modsManifestFile);
            if (addonsResult.Updated)
                ManifestUpdated?.Invoke(_addonsManifestFile);

            return modsResult.Success && addonsResult.Success;
        }

        /// <summary>
        /// Performs a single-round-trip conditional GET using If-None-Match (ETag) with
        /// If-Modified-Since fallback. Unchanged manifests return 304 Not Modified with zero
        /// body bytes downloaded; updated manifests return 200 OK in the same request.
        /// </summary>
        private async Task<ManifestUpdateOutcome> UpdateManifestIfNeededAsync(string manifestFile)
        {
            try
            {
                var manifestPath = GetLocalManifestPath(manifestFile);
                var localExists = File.Exists(manifestPath);

                using var timeoutCts = new CancellationTokenSource(ManifestRequestTimeout);
                var url = $"{_s3BaseUrl}{manifestFile}?t={_utcNow().ToUnixTimeSeconds()}";
                using var request = SharedHttpClient.CreateNoCacheRequest(HttpMethod.Get, url);

                if (localExists)
                {
                    var cachedEtag = TryGetManifestEtag(manifestFile);
                    if (!string.IsNullOrWhiteSpace(cachedEtag) &&
                        EntityTagHeaderValue.TryParse(cachedEtag, out var etagHeader))
                    {
                        request.Headers.IfNoneMatch.Add(etagHeader);
                    }
                    else
                    {
                        var localLastWrite = File.GetLastWriteTimeUtc(manifestPath);
                        request.Headers.IfModifiedSince = new DateTimeOffset(localLastWrite, TimeSpan.Zero);
                    }
                }

                using var response = await _httpClient
                    .SendAsync(request, HttpCompletionOption.ResponseHeadersRead, timeoutCts.Token)
                    .ConfigureAwait(false);

                if (response.StatusCode == HttpStatusCode.NotModified)
                {
                    if (response.Headers.ETag != null)
                    {
                        SaveManifestEtag(manifestFile, response.Headers.ETag.ToString());
                    }
                    return new ManifestUpdateOutcome(Success: true, Updated: false);
                }

                if (!response.IsSuccessStatusCode)
                {
                    Debug.WriteLine($"Manifest fetch for {manifestFile} returned {(int)response.StatusCode} {response.ReasonPhrase}");
                    return new ManifestUpdateOutcome(Success: false, Updated: false);
                }

                var manifestContent = await response.Content.ReadAsStringAsync(timeoutCts.Token).ConfigureAwait(false);
                var parsed = JsonSerializer.Deserialize<ModManifest>(manifestContent);
                if (parsed?.files == null)
                {
                    Debug.WriteLine($"Manifest fetch for {manifestFile} returned invalid JSON structure.");
                    return new ManifestUpdateOutcome(Success: false, Updated: false);
                }

                await AtomicFile.WriteAllTextAsync(manifestPath, manifestContent, cancellationToken: timeoutCts.Token).ConfigureAwait(false);

                var lastModified = response.Content.Headers.LastModified?.UtcDateTime;
                if (lastModified.HasValue)
                {
                    try { File.SetLastWriteTimeUtc(manifestPath, lastModified.Value); } catch { }
                }

                if (response.Headers.ETag != null)
                {
                    SaveManifestEtag(manifestFile, response.Headers.ETag.ToString());
                }

                return new ManifestUpdateOutcome(Success: true, Updated: true);
            }
            catch (Exception ex)
            {
                Debug.WriteLine($"Manifest update failed for {manifestFile}: {ex.GetType().Name} - {ex.Message}");
                return new ManifestUpdateOutcome(Success: false, Updated: false);
            }
        }

        private string? TryGetManifestEtag(string manifestFile)
        {
            lock (_etagLock)
            {
                EnsureManifestEtagsLoadedLocked();
                return _manifestEtags!.TryGetValue(manifestFile, out var etag) ? etag : null;
            }
        }

        private void SaveManifestEtag(string manifestFile, string? etag)
        {
            if (string.IsNullOrWhiteSpace(etag)) return;

            string? serialized = null;
            string? etagsPath = null;
            lock (_etagLock)
            {
                EnsureManifestEtagsLoadedLocked();
                if (_manifestEtags!.TryGetValue(manifestFile, out var existing) &&
                    string.Equals(existing, etag, StringComparison.Ordinal))
                {
                    return;
                }

                _manifestEtags[manifestFile] = etag;
                serialized = JsonSerializer.Serialize(_manifestEtags);
                etagsPath = GetLocalManifestEtagsPath();
            }

            try
            {
                AtomicFile.WriteAllText(etagsPath!, serialized!);
            }
            catch (Exception ex)
            {
                Debug.WriteLine($"Failed to persist manifest ETag: {ex.Message}");
            }
        }

        private void EnsureManifestEtagsLoadedLocked()
        {
            if (_manifestEtags != null) return;

            _manifestEtags = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            try
            {
                var path = GetLocalManifestEtagsPath();
                if (!File.Exists(path)) return;
                var json = File.ReadAllText(path);
                var loaded = JsonSerializer.Deserialize<Dictionary<string, string>>(json);
                if (loaded != null)
                {
                    foreach (var kvp in loaded)
                    {
                        if (!string.IsNullOrWhiteSpace(kvp.Key) && !string.IsNullOrWhiteSpace(kvp.Value))
                            _manifestEtags[kvp.Key] = kvp.Value;
                    }
                }
            }
            catch
            {
                // Corrupt or unreadable ETag cache — fall back cleanly to If-Modified-Since.
            }
        }

        private string GetDataPath() => _dataPathOverride ?? PathService.GetDataPath();
        private string GetLocalGameDataPath() => Path.Combine(GetDataPath(), "gamedata.json");
        private string GetLocalDescriptionOverridesPath() => Path.Combine(GetDataPath(), "description_overrides.json");
        private string GetLocalNameOverridesPath() => Path.Combine(GetDataPath(), "name_overrides.json");
        private string GetLocalUiCategoriesPath() => Path.Combine(GetDataPath(), "ui_categories.json");
        private string GetLocalFaqPath() => Path.Combine(GetDataPath(), "faq.json");
        public static string GetLocalGamesTablePath() => Path.Combine(PathService.GetDataPath(), "GAMES_TABLE.html");
        private string GetLocalManifestPath(string manifestFile) => Path.Combine(GetDataPath(), manifestFile);
        private string GetLocalManifestEtagsPath() => Path.Combine(GetDataPath(), ManifestEtagsFileName);

        public async Task<VersionInfo?> CheckForAppUpdate(CancellationToken cancellationToken = default)
        {
            try
            {
                using var timeoutCts = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
                timeoutCts.CancelAfter(RequestTimeout);

                var url = $"{_versionUrl}?t={_utcNow().ToUnixTimeSeconds()}";
                using var request = SharedHttpClient.CreateNoCacheRequest(HttpMethod.Get, url);

                string? cachedEtag;
                VersionInfo? cachedVersion;
                lock (_versionCacheLock)
                {
                    cachedEtag = _lastVersionEtag;
                    cachedVersion = _lastRemoteVersion;
                }

                if (!string.IsNullOrWhiteSpace(cachedEtag) &&
                    cachedVersion != null &&
                    EntityTagHeaderValue.TryParse(cachedEtag, out var etagHeader))
                {
                    request.Headers.IfNoneMatch.Add(etagHeader);
                }

                using var response = await _httpClient
                    .SendAsync(request, HttpCompletionOption.ResponseHeadersRead, timeoutCts.Token)
                    .ConfigureAwait(false);

                VersionInfo? remoteVersion;
                if (response.StatusCode == HttpStatusCode.NotModified)
                {
                    remoteVersion = cachedVersion;
                }
                else
                {
                    if (!response.IsSuccessStatusCode) return null;

                    var json = await response.Content.ReadAsStringAsync(timeoutCts.Token).ConfigureAwait(false);
                    remoteVersion = JsonSerializer.Deserialize<VersionInfo>(json, CaseInsensitiveJsonOptions);

                    if (remoteVersion != null && !string.IsNullOrWhiteSpace(remoteVersion.Version))
                    {
                        lock (_versionCacheLock)
                        {
                            _lastRemoteVersion = remoteVersion;
                            _lastVersionEtag = response.Headers.ETag?.ToString();
                        }
                    }
                }

                if (remoteVersion == null || string.IsNullOrWhiteSpace(remoteVersion.Version)) return null;

                var currentVersion = (Assembly.GetEntryAssembly() ?? Assembly.GetExecutingAssembly()).GetName().Version;
                return IsNewerAppVersion(remoteVersion.Version, currentVersion) ? remoteVersion : null;
            }
            catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
            {
                throw;
            }
            catch
            {
                return null;
            }
        }

        public static bool IsNewerAppVersion(string? remoteVersionText, Version? currentVersion)
        {
            if (string.IsNullOrWhiteSpace(remoteVersionText) || currentVersion == null)
                return false;

            var cleanRemote = remoteVersionText.Trim().TrimStart('v', 'V').Split('-', '_', '+')[0];
            if (!Version.TryParse(cleanRemote, out var remoteVer))
                return false;

            var normalizedRemote = new Version(
                remoteVer.Major,
                remoteVer.Minor,
                Math.Max(0, remoteVer.Build),
                Math.Max(0, remoteVer.Revision));
            var normalizedCurrent = new Version(
                currentVersion.Major,
                currentVersion.Minor,
                Math.Max(0, currentVersion.Build),
                Math.Max(0, currentVersion.Revision));

            return normalizedRemote > normalizedCurrent;
        }

        public async Task<bool> DownloadInstaller(
            string url,
            string savePath,
            string? expectedSha256 = null,
            long expectedSize = 0,
            CancellationToken cancellationToken = default)
        {
            if (!AtomicFile.IsTrustedHttpsUrl(url, SharedHttpClient.TrustedDownloadHosts))
            {
                Debug.WriteLine($"Refusing to download installer from untrusted URL: {url}");
                return false;
            }

            var directory = Path.GetDirectoryName(savePath);
            if (string.IsNullOrEmpty(directory)) return false;
            Directory.CreateDirectory(directory);

            var tempPath = $"{savePath}.{Guid.NewGuid():N}.downloading";
            try
            {
                using var timeoutCts = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
                timeoutCts.CancelAfter(InstallerDownloadTimeout);

                using var request = SharedHttpClient.CreateNoCacheRequest(HttpMethod.Get, url);
                using var response = await _httpClient.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, timeoutCts.Token);
                response.EnsureSuccessStatusCode();

                await using (var fs = new FileStream(tempPath, FileMode.Create, FileAccess.Write, FileShare.None, bufferSize: 81920, useAsync: true))
                {
                    await response.Content.CopyToAsync(fs, timeoutCts.Token);
                }

                if (expectedSize > 0)
                {
                    var actualSize = new FileInfo(tempPath).Length;
                    if (actualSize != expectedSize)
                    {
                        Debug.WriteLine($"Installer size mismatch: expected {expectedSize}, got {actualSize}");
                        return false;
                    }
                }

                if (!string.IsNullOrWhiteSpace(expectedSha256))
                {
                    var hashValid = await AtomicFile.VerifySha256Async(tempPath, expectedSha256, cancellationToken);
                    if (!hashValid)
                    {
                        Debug.WriteLine("Installer failed SHA-256 verification.");
                        return false;
                    }
                }

                AtomicFile.ClearReadOnly(savePath);
                File.Move(tempPath, savePath, overwrite: true);
                return true;
            }
            catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
            {
                throw;
            }
            catch (Exception ex)
            {
                Debug.WriteLine($"Installer download failed: {ex.Message}");
                return false;
            }
            finally
            {
                AtomicFile.SafeDelete(tempPath);
            }
        }

        public void LaunchInstaller(string installerPath)
        {
            if (string.IsNullOrWhiteSpace(installerPath) || !File.Exists(installerPath))
                throw new FileNotFoundException("Downloaded installer was not found.", installerPath);

            using var process = Process.Start(new ProcessStartInfo
            {
                FileName = installerPath,
                UseShellExecute = true
            });
        }
    }
}
