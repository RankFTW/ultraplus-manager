using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Net.Http;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using UltraPlusModManager.Models;

namespace UltraPlusModManager.Services
{
    public class ModVersionService : IDisposable
    {
        private readonly HttpClient _httpClient;
        private readonly bool _ownsHttpClient;
        private readonly string _s3BaseUrl = "https://d25cpafae92g0h.cloudfront.net/";
        private readonly string _modsManifest = "mods_manifest.json";
        private readonly string _addonsManifest = "addons_manifest.json";
        private readonly string _appDataPath;
        private static readonly TimeSpan RequestTimeout = TimeSpan.FromSeconds(15);

        private readonly object _cacheLock = new();
        private readonly Dictionary<string, CachedManifest> _manifestCache = new(StringComparer.OrdinalIgnoreCase);

        private readonly record struct CachedManifest(DateTime LastWriteTimeUtc, long Length, ModManifest Manifest);

        public ModVersionService(HttpClient httpClient = null, string dataPath = null)
        {
            _httpClient = httpClient ?? SharedHttpClient.Instance;
            _ownsHttpClient = false;
            _appDataPath = dataPath ?? PathService.GetDataPath();
        }

        /// <summary>
        /// Clears the in-memory parsed manifest cache so the next lookup reloads from disk.
        /// </summary>
        public void InvalidateCache(string manifestFile = null)
        {
            lock (_cacheLock)
            {
                if (string.IsNullOrWhiteSpace(manifestFile))
                    _manifestCache.Clear();
                else
                    _manifestCache.Remove(manifestFile);
            }
        }

        public Task<List<ModVersion>> GetLast5VersionsAsync(string gameKey, string platform = null, string modFilenamePrefix = null)
        {
            IReadOnlyList<string> prefixes = string.IsNullOrEmpty(modFilenamePrefix)
                ? null
                : new[] { modFilenamePrefix };
            return GetLast5VersionsAsync(gameKey, platform, prefixes);
        }

        public async Task<List<ModVersion>> GetLast5VersionsAsync(string gameKey, string platform, IReadOnlyList<string> modFilenamePrefixes)
        {
            try
            {
                var manifest = await GetModManifest(_modsManifest);
                if (manifest?.files == null) return new List<ModVersion>();

                var validPrefixes = modFilenamePrefixes?
                    .Where(p => !string.IsNullOrWhiteSpace(p))
                    .ToList();
                var hasPrefixes = validPrefixes != null && validPrefixes.Count > 0;

                bool MatchesPrefix(string filename, out string matchedPrefix)
                {
                    if (!hasPrefixes)
                    {
                        matchedPrefix = null;
                        return filename.StartsWith(gameKey + " Ultra", StringComparison.OrdinalIgnoreCase);
                    }

                    foreach (var prefix in validPrefixes)
                    {
                        if (filename.StartsWith(prefix, StringComparison.OrdinalIgnoreCase))
                        {
                            matchedPrefix = prefix;
                            return true;
                        }
                    }

                    matchedPrefix = null;
                    return false;
                }

                var gameVersions = manifest.files
                    .Where(f => !string.IsNullOrEmpty(f?.filename) &&
                                ModArchive.HasSupportedExtension(f.filename) &&
                                MatchesPrefix(f.filename, out var matched) &&
                                ModDownloadPlatformPolicy.Matches(f.filename, platform, matched))
                    .Select(f => (Entry: f, Updated: ParseUpdatedOrMin(f.updated)))
                    .OrderByDescending(x => x.Updated)
                    .Take(5)
                    .Select(x => new ModVersion
                    {
                        GameKey = gameKey,
                        FileName = x.Entry.filename,
                        DownloadUrl = x.Entry.url,
                        LastModified = x.Updated,
                        Size = x.Entry.size,
                        Sha256 = x.Entry.sha256,
                        Version = ExtractVersionFromFileName(x.Entry.filename)
                    })
                    .ToList();

                return gameVersions;
            }
            catch (Exception ex)
            {
                System.Diagnostics.Debug.WriteLine($"Failed to get mod versions: {ex.Message}");
                return new List<ModVersion>();
            }
        }

        public async Task<List<ModVersion>> GetAvailableAddonsAsync(string gameKey, string addonName = null, int maxVersions = 5)
        {
            try
            {
                var manifest = await GetModManifest(_addonsManifest);
                if (manifest?.files == null) return new List<ModVersion>();

                IEnumerable<(ModFileEntry Entry, DateTime Updated)> query = manifest.files
                    .Where(f => !string.IsNullOrEmpty(f?.filename) &&
                                f.filename.StartsWith(gameKey + " ", StringComparison.OrdinalIgnoreCase) &&
                                ModArchive.HasSupportedExtension(f.filename) &&
                                (string.IsNullOrEmpty(addonName) || MatchesAddonName(f.filename, gameKey, addonName)))
                    .Select(f => (Entry: f, Updated: ParseUpdatedOrMin(f.updated)))
                    .OrderByDescending(x => x.Updated);

                if (maxVersions > 0)
                    query = query.Take(maxVersions);

                var addonVersions = query
                    .Select(x => new ModVersion
                    {
                        GameKey = gameKey,
                        FileName = x.Entry.filename,
                        DownloadUrl = x.Entry.url,
                        LastModified = x.Updated,
                        Size = x.Entry.size,
                        Sha256 = x.Entry.sha256,
                        Version = ExtractVersionFromFileName(x.Entry.filename),
                        Description = x.Entry.description
                    })
                    .ToList();

                return addonVersions;
            }
            catch (Exception ex)
            {
                System.Diagnostics.Debug.WriteLine($"Failed to get addon versions: {ex.Message}");
                return new List<ModVersion>();
            }
        }

        private static DateTime ParseUpdatedOrMin(string updated)
        {
            if (DateTime.TryParse(updated, CultureInfo.InvariantCulture, DateTimeStyles.RoundtripKind, out var parsed))
                return parsed;
            return DateTime.MinValue;
        }

        private async Task<ModManifest> GetModManifest(string manifestFile)
        {
            try
            {
                var localPath = Path.Combine(_appDataPath, manifestFile);
                var fileInfo = new FileInfo(localPath);
                if (fileInfo.Exists)
                {
                    var lastWriteUtc = fileInfo.LastWriteTimeUtc;
                    var length = fileInfo.Length;

                    lock (_cacheLock)
                    {
                        if (_manifestCache.TryGetValue(manifestFile, out var cached) &&
                            cached.LastWriteTimeUtc == lastWriteUtc &&
                            cached.Length == length)
                        {
                            return cached.Manifest;
                        }
                    }

                    var json = await AtomicFile.ReadAllTextSharedAsync(localPath).ConfigureAwait(false);
                    var parsed = JsonSerializer.Deserialize<ModManifest>(json);
                    if (parsed != null)
                    {
                        lock (_cacheLock)
                        {
                            _manifestCache[manifestFile] = new CachedManifest(lastWriteUtc, length, parsed);
                        }
                    }
                    return parsed;
                }

                using var timeoutCts = new CancellationTokenSource(RequestTimeout);
                var url = $"{_s3BaseUrl}{manifestFile}?t={DateTimeOffset.UtcNow.ToUnixTimeSeconds()}";
                using var request = SharedHttpClient.CreateNoCacheRequest(HttpMethod.Get, url);
                using var response = await _httpClient.SendAsync(request, HttpCompletionOption.ResponseContentRead, timeoutCts.Token).ConfigureAwait(false);
                response.EnsureSuccessStatusCode();
                var body = await response.Content.ReadAsStringAsync(timeoutCts.Token).ConfigureAwait(false);
                return JsonSerializer.Deserialize<ModManifest>(body);
            }
            catch
            {
                return null;
            }
        }

        /// <summary>
        /// Checks if a filename exactly matches an addon name (not substring).
        /// Handles format: "GameKey AddonName Ultra Plus vX.X.zip" or "GameKey AddonName vX.X.zip"
        /// </summary>
        public static bool MatchesAddonName(string filename, string gameKey, string addonName)
        {
            if (string.IsNullOrEmpty(filename) || string.IsNullOrEmpty(gameKey) || string.IsNullOrEmpty(addonName))
                return false;

            var nameWithoutExt = StripArchiveExtension(filename);
            var prefix = gameKey + " ";

            if (!nameWithoutExt.StartsWith(prefix, StringComparison.OrdinalIgnoreCase))
                return false;

            var afterGameKey = nameWithoutExt.Substring(prefix.Length);

            var vIndex = afterGameKey.LastIndexOf(" v", StringComparison.OrdinalIgnoreCase);
            var extractedAddonName = vIndex >= 0 ? afterGameKey.Substring(0, vIndex) : afterGameKey;

            if (extractedAddonName.EndsWith(" Ultra Plus", StringComparison.OrdinalIgnoreCase))
                extractedAddonName = extractedAddonName.Substring(0, extractedAddonName.Length - " Ultra Plus".Length);

            return extractedAddonName.Equals(addonName, StringComparison.OrdinalIgnoreCase);
        }

        /// <summary>
        /// Checks if a version string (from registry) matches an addon filename exactly.
        /// Registry format: "GameKey AddonName Ultra Plus vX.X.X.zip" or "GameKey AddonName vX.X.zip"
        /// addonFileName is just the identifier like "NoEnvRimLight"
        /// </summary>
        public static bool VersionMatchesAddon(string version, string addonFileName)
        {
            if (string.IsNullOrEmpty(version) || string.IsNullOrEmpty(addonFileName))
                return false;

            var nameWithoutExt = StripArchiveExtension(version);

            var vIndex = nameWithoutExt.LastIndexOf(" v", StringComparison.OrdinalIgnoreCase);
            var beforeVersion = vIndex >= 0 ? nameWithoutExt.Substring(0, vIndex) : nameWithoutExt;

            if (beforeVersion.EndsWith(" Ultra Plus", StringComparison.OrdinalIgnoreCase))
                beforeVersion = beforeVersion.Substring(0, beforeVersion.Length - " Ultra Plus".Length);

            return beforeVersion.EndsWith(" " + addonFileName, StringComparison.OrdinalIgnoreCase) ||
                   beforeVersion.Equals(addonFileName, StringComparison.OrdinalIgnoreCase);
        }

        private static string StripArchiveExtension(string fileName)
        {
            foreach (var ext in ModArchive.SupportedExtensions)
            {
                if (fileName.EndsWith(ext, StringComparison.OrdinalIgnoreCase))
                    return fileName.Substring(0, fileName.Length - ext.Length);
            }
            return fileName;
        }

        private string ExtractVersionFromFileName(string fileName)
        {
            var nameWithoutExt = StripArchiveExtension(fileName);
            var vIndex = nameWithoutExt.LastIndexOf(" v", StringComparison.OrdinalIgnoreCase);
            if (vIndex >= 0)
            {
                return nameWithoutExt.Substring(vIndex + 2)
                    .Replace("-gamepass", "", StringComparison.OrdinalIgnoreCase)
                    .Replace("_gamepass", "", StringComparison.OrdinalIgnoreCase);
            }
            return "Unknown";
        }

        public void Dispose()
        {
            if (_ownsHttpClient)
                _httpClient?.Dispose();
        }
    }

    public class ModManifest
    {
        public List<ModFileEntry> files { get; set; } = new();
    }

    public class ModFileEntry
    {
        public string filename { get; set; }
        public string url { get; set; }
        public long size { get; set; }
        public string sha256 { get; set; }
        public string updated { get; set; }
        public string description { get; set; }
    }
}
