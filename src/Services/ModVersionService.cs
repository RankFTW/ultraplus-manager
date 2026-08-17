using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Net.Http;
using System.Text.Json;
using System.Threading.Tasks;
using UltraPlusModManager.Models;

namespace UltraPlusModManager.Services
{
    public class ModVersionService
    {
        private readonly HttpClient _httpClient;
        private readonly string _s3BaseUrl = "https://d25cpafae92g0h.cloudfront.net/";
        private readonly string _modsManifest = "mods_manifest.json";
        private readonly string _addonsManifest = "addons_manifest.json";
        private readonly string _appDataPath;

        public ModVersionService()
        {
            _httpClient = new HttpClient();
            _httpClient.DefaultRequestHeaders.Add("User-Agent", "UltraPlusModManager/1.0");
            _appDataPath = PathService.GetDataPath();
        }

        public async Task<List<ModVersion>> GetLast5VersionsAsync(string gameKey, string platform = null, string modFilenamePrefix = null)
        {
            try
            {
                var manifest = await GetModManifest(_modsManifest);
                if (manifest?.files == null) return new List<ModVersion>();

                var searchPrefix = !string.IsNullOrEmpty(modFilenamePrefix) ? modFilenamePrefix : gameKey;
                var requiresUltra = string.IsNullOrEmpty(modFilenamePrefix);

                var gameVersions = manifest.files
                    .Where(f => (requiresUltra ? f.filename.StartsWith(searchPrefix + " Ultra", StringComparison.OrdinalIgnoreCase) : f.filename.StartsWith(searchPrefix, StringComparison.OrdinalIgnoreCase)) &&
                               f.filename.EndsWith(".zip", StringComparison.OrdinalIgnoreCase) &&
                               (platform == "GamePass" ? f.filename.Contains("gamepass", StringComparison.OrdinalIgnoreCase) : !f.filename.Contains("gamepass", StringComparison.OrdinalIgnoreCase)))
                    .OrderByDescending(f => DateTime.Parse(f.updated, CultureInfo.InvariantCulture))
                    .Take(5)
                    .Select(f => new ModVersion
                    {
                        GameKey = gameKey,
                        FileName = f.filename,
                        DownloadUrl = f.url,
                        LastModified = DateTime.Parse(f.updated, CultureInfo.InvariantCulture),
                        Size = f.size,
                        Version = ExtractVersionFromFileName(f.filename)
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

                IEnumerable<ModFileEntry> query = manifest.files
                    .Where(f => f.filename.StartsWith(gameKey + " ", StringComparison.OrdinalIgnoreCase) &&
                               f.filename.EndsWith(".zip", StringComparison.OrdinalIgnoreCase) &&
                               (string.IsNullOrEmpty(addonName) || MatchesAddonName(f.filename, gameKey, addonName)))
                    .OrderByDescending(f => DateTime.Parse(f.updated, CultureInfo.InvariantCulture));
                
                if (maxVersions > 0)
                    query = query.Take(maxVersions);
                
                var addonVersions = query
                    .Select(f => new ModVersion
                    {
                        GameKey = gameKey,
                        FileName = f.filename,
                        DownloadUrl = f.url,
                        LastModified = DateTime.Parse(f.updated, CultureInfo.InvariantCulture),
                        Size = f.size,
                        Version = ExtractVersionFromFileName(f.filename),
                        Description = f.description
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

        private async Task<ModManifest> GetModManifest(string manifestFile)
        {
            try
            {
                var localPath = Path.Combine(_appDataPath, manifestFile);
                if (File.Exists(localPath))
                {
                    var json = await File.ReadAllTextAsync(localPath);
                    return JsonSerializer.Deserialize<ModManifest>(json);
                }
                
                var response = await _httpClient.GetStringAsync($"{_s3BaseUrl}{manifestFile}");
                return JsonSerializer.Deserialize<ModManifest>(response);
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
            // Filename format: "GameKey AddonName Ultra Plus vX.X.zip"
            // Extract the addon name portion between gameKey and version
            var nameWithoutExt = Path.GetFileNameWithoutExtension(filename);
            var prefix = gameKey + " ";
            
            if (!nameWithoutExt.StartsWith(prefix, StringComparison.OrdinalIgnoreCase))
                return false;
            
            var afterGameKey = nameWithoutExt.Substring(prefix.Length);
            
            // Find version marker " v" to isolate addon name
            var vIndex = afterGameKey.LastIndexOf(" v", StringComparison.OrdinalIgnoreCase);
            var extractedAddonName = vIndex >= 0 ? afterGameKey.Substring(0, vIndex) : afterGameKey;
            
            // Remove "Ultra Plus" suffix if present
            if (extractedAddonName.EndsWith(" Ultra Plus", StringComparison.OrdinalIgnoreCase))
                extractedAddonName = extractedAddonName.Substring(0, extractedAddonName.Length - " Ultra Plus".Length);
            
            // Exact match on addon name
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
            
            var nameWithoutExt = Path.GetFileNameWithoutExtension(version);
            
            // Find version marker " v" to isolate the part before version
            var vIndex = nameWithoutExt.LastIndexOf(" v", StringComparison.OrdinalIgnoreCase);
            var beforeVersion = vIndex >= 0 ? nameWithoutExt.Substring(0, vIndex) : nameWithoutExt;
            
            // Remove "Ultra Plus" suffix if present
            if (beforeVersion.EndsWith(" Ultra Plus", StringComparison.OrdinalIgnoreCase))
                beforeVersion = beforeVersion.Substring(0, beforeVersion.Length - " Ultra Plus".Length);
            
            // Now beforeVersion is "GameKey AddonName"
            // Check if it ends with the exact addon name (with space before it)
            return beforeVersion.EndsWith(" " + addonFileName, StringComparison.OrdinalIgnoreCase) ||
                   beforeVersion.Equals(addonFileName, StringComparison.OrdinalIgnoreCase);
        }

        private string ExtractVersionFromFileName(string fileName)
        {
            var nameWithoutExt = System.IO.Path.GetFileNameWithoutExtension(fileName);
            var vIndex = nameWithoutExt.LastIndexOf(" v");
            if (vIndex >= 0)
            {
                return nameWithoutExt.Substring(vIndex + 2).Replace("-gamepass", "").Replace("_gamepass", "");
            }
            return "Unknown";
        }

        public void Dispose()
        {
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