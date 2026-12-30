using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Net.Http;
using System.Text.Json;
using System.Text.Json.Serialization;
using System.Threading;
using System.Threading.Tasks;
using UltraPlusModManager.Models;

namespace UltraPlusModManager.Services
{
    // ======================================================================
    //  UE4SS Update Service
    //  Updates the UE4SS.dll for games that already have UltraPlus + UE4SS
    //  installed, pulling the latest build from the UE4SS "experimental-latest"
    //  GitHub release. Only ue4ss/UE4SS.dll is copied from the release zip into
    //  the game's detected UE4SS folder; nothing else is touched.
    // ======================================================================

    /// <summary>
    /// Describes a single UE4SS release asset (the downloadable build zip).
    /// </summary>
    public class UE4SSReleaseAsset
    {
        public string FileName { get; set; }
        public string DownloadUrl { get; set; }
        public long Size { get; set; }
    }

    /// <summary>
    /// Result of updating UE4SS for a single game.
    /// </summary>
    public class UE4SSUpdateResult
    {
        public bool Success { get; set; }
        public string GameDisplayName { get; set; }
        public string Message { get; set; }
    }

    /// <summary>
    /// Progress information reported while updating UE4SS across multiple games.
    /// </summary>
    public class UE4SSBatchProgress
    {
        public int Completed { get; set; }
        public int Total { get; set; }
        public string CurrentGame { get; set; }
    }

    /// <summary>
    /// Persisted record of the most recently downloaded UE4SS build, used to avoid
    /// re-downloading the same release zip.
    /// </summary>
    public class UE4SSCacheInfo
    {
        public string FileName { get; set; }
    }

    public class UE4SSUpdateService
    {
        // GitHub API for the rolling "experimental-latest" tag. The asset names
        // change on every build, so the assets must be listed at runtime.
        private const string ReleaseApiUrl =
            "https://api.github.com/repos/UE4SS-RE/RE-UE4SS/releases/tags/experimental-latest";

        // The standard build asset is named "UE4SS_v<version>.zip". Other assets
        // in the release (zDEV-*, zCustomGameConfigs, zMapGenBP, *Xinput*) must be
        // excluded so we only ship the regular UE4SS build.
        private const string StandardAssetPrefix = "UE4SS_v";

        // Path of the dll inside the release zip (relative to the zip root).
        private const string DllEntryPathSuffix = "ue4ss/UE4SS.dll";
        private const string DllFileName = "UE4SS.dll";

        // Name of the folder (under app data) and metadata file used to cache the
        // most recently downloaded release zip across sessions.
        private const string CacheFolderName = "ue4ss_cache";
        private const string CacheMetadataFile = "ue4ss_cache.json";

        private static readonly HttpClient _httpClient = SharedHttpClient.Instance;
        private static readonly string[] TrustedGitHubHosts = { "github.com", "githubusercontent.com" };
        private static readonly TimeSpan ApiTimeout = TimeSpan.FromSeconds(15);
        private static readonly TimeSpan DownloadTimeout = TimeSpan.FromMinutes(3);

        private readonly DataPersistenceService _dataService = new();

        private string CacheDirectory => Path.Combine(_dataService.GetDataPath(), CacheFolderName);

        // ------------------------------------------------------------------
        //  Release discovery
        // ------------------------------------------------------------------

        /// <summary>
        /// Queries the GitHub release and returns the standard UE4SS build asset,
        /// or null when the release or a matching asset cannot be found.
        /// </summary>
        public async Task<UE4SSReleaseAsset> GetLatestAssetAsync(CancellationToken cancellationToken = default)
        {
            try
            {
                using var timeoutCts = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
                timeoutCts.CancelAfter(ApiTimeout);

                var json = await _httpClient.GetStringAsync(ReleaseApiUrl, timeoutCts.Token);
                var release = JsonSerializer.Deserialize<GitHubRelease>(json);

                if (release?.Assets == null || release.Assets.Count == 0)
                {
                    System.Diagnostics.Debug.WriteLine("UE4SSUpdateService: release contained no assets.");
                    return null;
                }

                // Prefer the standard "UE4SS_v*.zip" build, explicitly skipping the
                // dev/extra asset variants shipped alongside it and rejecting traversal names.
                var asset = release.Assets.FirstOrDefault(a =>
                    IsSafeAssetFileName(a.Name) &&
                    a.Name.StartsWith(StandardAssetPrefix, StringComparison.OrdinalIgnoreCase) &&
                    a.Name.EndsWith(".zip", StringComparison.OrdinalIgnoreCase) &&
                    !a.Name.Contains("Xinput", StringComparison.OrdinalIgnoreCase) &&
                    AtomicFile.IsTrustedHttpsUrl(a.BrowserDownloadUrl, TrustedGitHubHosts));

                if (asset == null)
                {
                    System.Diagnostics.Debug.WriteLine("UE4SSUpdateService: no standard UE4SS build asset found in release.");
                    return null;
                }

                return new UE4SSReleaseAsset
                {
                    FileName = asset.Name,
                    DownloadUrl = asset.BrowserDownloadUrl,
                    Size = asset.Size
                };
            }
            catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
            {
                throw;
            }
            catch (Exception ex)
            {
                System.Diagnostics.Debug.WriteLine($"UE4SSUpdateService: failed to fetch latest asset: {ex.Message}");
                return null;
            }
        }

        private static bool IsSafeAssetFileName(string name)
        {
            if (string.IsNullOrWhiteSpace(name)) return false;
            if (name.Contains('/') || name.Contains('\\') || name.Contains("..") || name.Contains(':'))
                return false;
            return string.Equals(Path.GetFileName(name), name, StringComparison.Ordinal);
        }

        // ------------------------------------------------------------------
        //  Path resolution
        // ------------------------------------------------------------------

        /// <summary>
        /// Resolves the game's UE4SS folder (the folder that contains UE4SS.dll).
        /// Prefers the path cached during detection, falling back to a fresh lookup.
        /// Returns null when the folder cannot be located.
        /// </summary>
        public static string ResolveUE4SSPath(Game game)
        {
            if (game == null) return null;

            if (!string.IsNullOrEmpty(game.CachedUE4SSPath) && Directory.Exists(game.CachedUE4SSPath))
                return game.CachedUE4SSPath;

            var ue4ssPath = GamePathService.GetUE4SSPath(game);
            return Directory.Exists(ue4ssPath) ? ue4ssPath : null;
        }

        // ------------------------------------------------------------------
        //  Single-game update
        // ------------------------------------------------------------------

        /// <summary>
        /// Downloads the supplied UE4SS build (or fetches the latest when none is
        /// supplied) and replaces only UE4SS.dll in the game's UE4SS folder.
        /// </summary>
        public async Task<UE4SSUpdateResult> UpdateGameAsync(
            Game game,
            UE4SSReleaseAsset asset = null,
            IProgress<(long bytesDownloaded, long totalBytes)> downloadProgress = null,
            CancellationToken cancellationToken = default)
        {
            var result = new UE4SSUpdateResult { GameDisplayName = game?.DisplayName ?? game?.Name };

            var ue4ssPath = ResolveUE4SSPath(game);
            if (ue4ssPath == null)
            {
                result.Message = "Could not locate the UE4SS folder for this game.";
                System.Diagnostics.Debug.WriteLine($"UE4SSUpdateService: no UE4SS path for {result.GameDisplayName}.");
                return result;
            }

            asset ??= await GetLatestAssetAsync(cancellationToken);
            if (asset == null || string.IsNullOrEmpty(asset.DownloadUrl))
            {
                result.Message = "Could not find the latest UE4SS build to download.";
                return result;
            }

            try
            {
                // Reuse the cached build when the release filename is unchanged;
                // otherwise download (and cache) the new build.
                var localZip = await EnsureBuildDownloadedAsync(asset, downloadProgress, cancellationToken);
                var targetDll = Path.Combine(ue4ssPath, DllFileName);
                ExtractDllFromZip(localZip, targetDll);

                result.Success = true;
                result.Message = $"Updated UE4SS from {asset.FileName}.";
                System.Diagnostics.Debug.WriteLine($"UE4SSUpdateService: updated {result.GameDisplayName} -> {targetDll}");
            }
            catch (OperationCanceledException)
            {
                throw;
            }
            catch (Exception ex)
            {
                result.Message = ex.Message;
                System.Diagnostics.Debug.WriteLine($"UE4SSUpdateService: update failed for {result.GameDisplayName}: {ex.Message}");
            }

            return result;
        }

        // ------------------------------------------------------------------
        //  Batch update (all detected UE4SS games)
        // ------------------------------------------------------------------

        /// <summary>
        /// Updates UE4SS for every supplied game, fetching the release asset once
        /// and reporting progress as each game completes.
        /// </summary>
        public async Task<List<UE4SSUpdateResult>> UpdateAllGamesAsync(
            IReadOnlyList<Game> games,
            IProgress<UE4SSBatchProgress> progress = null,
            CancellationToken cancellationToken = default)
        {
            var results = new List<UE4SSUpdateResult>();
            if (games == null || games.Count == 0)
                return results;

            var asset = await GetLatestAssetAsync(cancellationToken);
            if (asset == null)
            {
                results.Add(new UE4SSUpdateResult
                {
                    Success = false,
                    Message = "Could not find the latest UE4SS build to download."
                });
                return results;
            }

            var total = games.Count;
            for (var i = 0; i < total; i++)
            {
                cancellationToken.ThrowIfCancellationRequested();
                var game = games[i];

                progress?.Report(new UE4SSBatchProgress
                {
                    Completed = i,
                    Total = total,
                    CurrentGame = game?.DisplayName ?? game?.Name
                });

                var result = await UpdateGameAsync(game, asset, null, cancellationToken);
                results.Add(result);
            }

            progress?.Report(new UE4SSBatchProgress { Completed = total, Total = total });
            return results;
        }

        // ------------------------------------------------------------------
        //  Internals
        // ------------------------------------------------------------------

        /// <summary>
        /// Returns a local path to the release zip, reusing the cached download when
        /// the release filename matches the last one we fetched. Otherwise clears the
        /// stale cache, downloads the new build, and records it as the current cache.
        /// </summary>
        private async Task<string> EnsureBuildDownloadedAsync(
            UE4SSReleaseAsset asset,
            IProgress<(long bytesDownloaded, long totalBytes)> progress,
            CancellationToken cancellationToken)
        {
            if (!IsSafeAssetFileName(asset.FileName))
                throw new InvalidDataException($"Invalid UE4SS release filename: {asset.FileName}");
            if (!AtomicFile.IsTrustedHttpsUrl(asset.DownloadUrl, TrustedGitHubHosts))
                throw new InvalidOperationException("Refusing to download UE4SS from an untrusted URL.");

            var fullCacheDir = Path.GetFullPath(CacheDirectory);
            Directory.CreateDirectory(fullCacheDir);
            var cachedZipPath = Path.GetFullPath(Path.Combine(fullCacheDir, asset.FileName));
            var cachePrefix = fullCacheDir.EndsWith(Path.DirectorySeparatorChar)
                ? fullCacheDir
                : fullCacheDir + Path.DirectorySeparatorChar;
            if (!cachedZipPath.StartsWith(cachePrefix, StringComparison.OrdinalIgnoreCase))
                throw new InvalidDataException($"UE4SS cache path escapes cache directory: {asset.FileName}");

            var cacheInfo = _dataService.LoadData<UE4SSCacheInfo>(CacheMetadataFile);

            // Cache hit: same release filename, file exists, and size matches when known.
            if (string.Equals(cacheInfo.FileName, asset.FileName, StringComparison.OrdinalIgnoreCase)
                && File.Exists(cachedZipPath)
                && (asset.Size <= 0 || new FileInfo(cachedZipPath).Length == asset.Size))
            {
                System.Diagnostics.Debug.WriteLine($"UE4SSUpdateService: reusing cached build {asset.FileName}");
                progress?.Report((asset.Size, asset.Size));
                return cachedZipPath;
            }

            // A different (or missing/corrupt) build — drop any stale zips before downloading.
            ClearCacheDirectory();
            Directory.CreateDirectory(fullCacheDir);

            await DownloadToFileAsync(asset, cachedZipPath, progress, cancellationToken);
            _dataService.SaveData(CacheMetadataFile, new UE4SSCacheInfo { FileName = asset.FileName });
            return cachedZipPath;
        }

        /// <summary>
        /// Streams the release zip to the given destination, reporting download progress.
        /// </summary>
        private async Task DownloadToFileAsync(
            UE4SSReleaseAsset asset,
            string destinationPath,
            IProgress<(long bytesDownloaded, long totalBytes)> progress,
            CancellationToken cancellationToken)
        {
            var tempPath = $"{destinationPath}.{Guid.NewGuid():N}.downloading";
            try
            {
                using var timeoutCts = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
                timeoutCts.CancelAfter(DownloadTimeout);

                using var request = new HttpRequestMessage(HttpMethod.Get, asset.DownloadUrl);
                using var response = await _httpClient.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, timeoutCts.Token);
                response.EnsureSuccessStatusCode();

                var totalBytes = response.Content.Headers.ContentLength ?? asset.Size;

                await using (var contentStream = await response.Content.ReadAsStreamAsync(timeoutCts.Token))
                await using (var fileStream = new FileStream(tempPath, FileMode.Create, FileAccess.Write, FileShare.None, bufferSize: 81920, useAsync: true))
                {
                    var buffer = new byte[81920];
                    long bytesDownloaded = 0;
                    int bytesRead;

                    while ((bytesRead = await contentStream.ReadAsync(buffer, 0, buffer.Length, timeoutCts.Token)) > 0)
                    {
                        await fileStream.WriteAsync(buffer, 0, bytesRead, timeoutCts.Token);
                        bytesDownloaded += bytesRead;
                        progress?.Report((bytesDownloaded, totalBytes));
                    }
                }

                if (asset.Size > 0 && new FileInfo(tempPath).Length != asset.Size)
                    throw new InvalidDataException("Downloaded UE4SS archive size does not match GitHub release metadata.");

                AtomicFile.ClearReadOnly(destinationPath);
                File.Move(tempPath, destinationPath, overwrite: true);
            }
            catch
            {
                AtomicFile.SafeDelete(tempPath);
                throw;
            }
            finally
            {
                AtomicFile.SafeDelete(tempPath);
            }
        }

        /// <summary>
        /// Removes the cached release zip(s). Best-effort; failures are logged only.
        /// </summary>
        private void ClearCacheDirectory()
        {
            try
            {
                if (Directory.Exists(CacheDirectory))
                    Directory.Delete(CacheDirectory, true);
            }
            catch (Exception ex)
            {
                System.Diagnostics.Debug.WriteLine($"UE4SSUpdateService: cache cleanup failed: {ex.Message}");
            }
        }

        /// <summary>
        /// Extracts only ue4ss/UE4SS.dll from the release zip and writes it atomically to the
        /// target path so an extraction failure cannot truncate an existing UE4SS.dll.
        /// </summary>
        private void ExtractDllFromZip(string zipFilePath, string targetDllPath)
        {
            using var fileStream = new FileStream(zipFilePath, FileMode.Open, FileAccess.Read, FileShare.Read, bufferSize: 81920);
            using var archive = new ZipArchive(fileStream, ZipArchiveMode.Read);

            var dllEntry = FindDllEntry(archive);
            if (dllEntry == null)
                throw new Exception("UE4SS.dll was not found in the downloaded release.");

            using var entryStream = dllEntry.Open();
            AtomicFile.WriteStream(targetDllPath, entryStream);
        }

        /// <summary>
        /// Locates the ue4ss/UE4SS.dll entry in the archive. Falls back to any
        /// entry named UE4SS.dll to stay resilient to layout changes.
        /// </summary>
        private static ZipArchiveEntry FindDllEntry(ZipArchive archive)
        {
            foreach (var entry in archive.Entries)
            {
                var normalized = entry.FullName.Replace('\\', '/');
                if (normalized.EndsWith(DllEntryPathSuffix, StringComparison.OrdinalIgnoreCase))
                    return entry;
            }

            return archive.Entries.FirstOrDefault(e =>
                string.Equals(Path.GetFileName(e.FullName), DllFileName, StringComparison.OrdinalIgnoreCase));
        }

        private static void TryDeleteFile(string path)
        {
            if (string.IsNullOrEmpty(path)) return;
            try { if (File.Exists(path)) File.Delete(path); }
            catch (Exception ex) { System.Diagnostics.Debug.WriteLine($"UE4SSUpdateService: temp cleanup failed: {ex.Message}"); }
        }

        // ------------------------------------------------------------------
        //  GitHub API JSON models (only the fields we consume)
        // ------------------------------------------------------------------

        private class GitHubRelease
        {
            [JsonPropertyName("assets")]
            public List<GitHubAsset> Assets { get; set; }
        }

        private class GitHubAsset
        {
            [JsonPropertyName("name")]
            public string Name { get; set; }

            [JsonPropertyName("browser_download_url")]
            public string BrowserDownloadUrl { get; set; }

            [JsonPropertyName("size")]
            public long Size { get; set; }
        }
    }
}
