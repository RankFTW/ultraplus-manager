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
                    .Where(f => f.filename.Contains(searchPrefix, StringComparison.OrdinalIgnoreCase) && 
                               (!requiresUltra || f.filename.Contains("Ultra", StringComparison.OrdinalIgnoreCase)) &&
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
                    .Where(f => f.filename.Contains(gameKey, StringComparison.OrdinalIgnoreCase) &&
                               f.filename.EndsWith(".zip", StringComparison.OrdinalIgnoreCase) &&
                               (string.IsNullOrEmpty(addonName) || f.filename.Contains(addonName, StringComparison.OrdinalIgnoreCase)))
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