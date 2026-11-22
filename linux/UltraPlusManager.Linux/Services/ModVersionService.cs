using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Net.Http;
using System.Text.Json;
using System.Threading.Tasks;
using UltraPlusManager.Linux.Models;

namespace UltraPlusManager.Linux.Services;

/// <summary>
/// Service for checking available mod versions from the cloud manifest.
/// Downloads and parses mods_manifest.json from CloudFront.
/// </summary>
public class ModVersionService : IModVersionService, IDisposable
{
    private readonly HttpClient _httpClient;
    private readonly IPathService _pathService;
    private readonly string _cloudFrontBaseUrl = "https://d25cpafae92g0h.cloudfront.net/";
    private readonly string _modsManifestFileName = "mods_manifest.json";
    
    // Cache the manifest in memory to avoid repeated downloads
    private ModManifest? _cachedManifest;
    private DateTime _cacheTime = DateTime.MinValue;
    private readonly TimeSpan _cacheExpiry = TimeSpan.FromMinutes(5);
    
    public ModVersionService(IPathService pathService)
    {
        _pathService = pathService ?? throw new ArgumentNullException(nameof(pathService));
        _httpClient = new HttpClient
        {
            Timeout = TimeSpan.FromSeconds(30)
        };
        _httpClient.DefaultRequestHeaders.Add("User-Agent", "UltraPlusManager.Linux/1.0");
    }
    
    /// <summary>
    /// Constructor for testing with custom HttpClient.
    /// </summary>
    public ModVersionService(IPathService pathService, HttpClient httpClient)
    {
        _pathService = pathService ?? throw new ArgumentNullException(nameof(pathService));
        _httpClient = httpClient ?? throw new ArgumentNullException(nameof(httpClient));
    }

    /// <inheritdoc />
    public async Task<List<ModVersion>> GetLast5VersionsAsync(string gameKey, string? platform = null, string? modFilenamePrefix = null)
    {
        try
        {
            var manifest = await GetModManifestAsync();
            if (manifest?.files == null || manifest.files.Count == 0)
            {
                return new List<ModVersion>();
            }

            // Determine the search prefix
            var searchPrefix = !string.IsNullOrEmpty(modFilenamePrefix) ? modFilenamePrefix : gameKey;
            var requiresUltra = string.IsNullOrEmpty(modFilenamePrefix);

            // Filter files by game key and platform
            var gameVersions = manifest.files
                .Where(f => MatchesGameKey(f.filename, searchPrefix, requiresUltra) &&
                           UltraPlusModManager.Services.ModArchive.HasSupportedExtension(f.filename) &&
                           MatchesPlatform(f.filename,
                               modFilenamePrefix is "UE4_Generic" or "UE5_Generic" ? null : platform))
                .OrderByDescending(f => ParseDate(f.updated))
                .Take(5)
                .Select(f => new ModVersion
                {
                    GameKey = gameKey,
                    FileName = f.filename,
                    DownloadUrl = f.url,
                    LastModified = ParseDate(f.updated),
                    Size = f.size,
                    Version = ExtractVersionFromFileName(f.filename),
                    Description = f.description
                })
                .ToList();

            return gameVersions;
        }
        catch (Exception ex)
        {
            Debug.WriteLine($"Failed to get mod versions for {gameKey}: {ex.Message}");
            return new List<ModVersion>();
        }
    }

    /// <inheritdoc />
    public async Task<ModManifest?> GetModManifestAsync()
    {
        // Check if we have a valid cached manifest
        if (_cachedManifest != null && DateTime.UtcNow - _cacheTime < _cacheExpiry)
        {
            return _cachedManifest;
        }

        try
        {
            // Try to download from CloudFront
            var manifestUrl = $"{_cloudFrontBaseUrl}{_modsManifestFileName}";
            var response = await _httpClient.GetStringAsync(manifestUrl);
            
            var manifest = JsonSerializer.Deserialize<ModManifest>(response);
            if (manifest != null)
            {
                // Update memory cache
                _cachedManifest = manifest;
                _cacheTime = DateTime.UtcNow;
                
                // Save to local cache file
                await SaveManifestToCacheAsync(response);
                
                return manifest;
            }
        }
        catch (Exception ex)
        {
            Debug.WriteLine($"Failed to download mod manifest: {ex.Message}");
        }

        // Try to load from local cache if download failed
        return await LoadManifestFromCacheAsync();
    }

    /// <inheritdoc />
    public string ExtractVersionFromFileName(string fileName)
    {
        if (string.IsNullOrEmpty(fileName))
        {
            return "Unknown";
        }

        // Remove file extension
        var nameWithoutExt = Path.GetFileNameWithoutExtension(fileName);
        
        // Look for " v" pattern (e.g., "GameName Ultra v1.2.3")
        var vIndex = nameWithoutExt.LastIndexOf(" v", StringComparison.OrdinalIgnoreCase);
        if (vIndex >= 0)
        {
            var version = nameWithoutExt.Substring(vIndex + 2);
            
            // Remove platform suffixes like "-gamepass" or "_gamepass"
            version = version.Replace("-gamepass", "", StringComparison.OrdinalIgnoreCase)
                           .Replace("_gamepass", "", StringComparison.OrdinalIgnoreCase);
            
            return version.Trim();
        }

        return "Unknown";
    }

    /// <summary>
    /// Checks if a filename matches the game key pattern.
    /// </summary>
    private static bool MatchesGameKey(string filename, string searchPrefix, bool requiresUltra)
    {
        if (string.IsNullOrEmpty(filename) || string.IsNullOrEmpty(searchPrefix))
        {
            return false;
        }

        if (requiresUltra)
        {
            // Default pattern: "GameKey Ultra ..."
            return filename.StartsWith(searchPrefix + " Ultra", StringComparison.OrdinalIgnoreCase);
        }
        else
        {
            // Custom prefix pattern
            return filename.StartsWith(searchPrefix, StringComparison.OrdinalIgnoreCase);
        }
    }

    /// <summary>
    /// Checks if a filename matches the platform filter.
    /// </summary>
    private static bool MatchesPlatform(string filename, string? platform)
    {
        if (string.IsNullOrEmpty(platform))
        {
            // No platform filter - exclude GamePass versions
            return !filename.Contains("gamepass", StringComparison.OrdinalIgnoreCase);
        }

        if (platform.Equals("GamePass", StringComparison.OrdinalIgnoreCase))
        {
            // GamePass platform - only include GamePass versions
            return filename.Contains("gamepass", StringComparison.OrdinalIgnoreCase);
        }

        // Other platforms - exclude GamePass versions
        return !filename.Contains("gamepass", StringComparison.OrdinalIgnoreCase);
    }

    /// <summary>
    /// Parses a date string from the manifest.
    /// </summary>
    private static DateTime ParseDate(string dateString)
    {
        if (string.IsNullOrEmpty(dateString))
        {
            return DateTime.MinValue;
        }

        if (DateTime.TryParse(dateString, CultureInfo.InvariantCulture, DateTimeStyles.AssumeUniversal, out var date))
        {
            return date;
        }

        return DateTime.MinValue;
    }

    /// <summary>
    /// Saves the manifest JSON to a local cache file.
    /// </summary>
    private async Task SaveManifestToCacheAsync(string json)
    {
        try
        {
            var cachePath = GetCachePath();
            await File.WriteAllTextAsync(cachePath, json);
        }
        catch (Exception ex)
        {
            Debug.WriteLine($"Failed to save manifest cache: {ex.Message}");
        }
    }

    /// <summary>
    /// Loads the manifest from the local cache file.
    /// </summary>
    private async Task<ModManifest?> LoadManifestFromCacheAsync()
    {
        try
        {
            var cachePath = GetCachePath();
            if (File.Exists(cachePath))
            {
                var json = await File.ReadAllTextAsync(cachePath);
                var manifest = JsonSerializer.Deserialize<ModManifest>(json);
                
                if (manifest != null)
                {
                    // Update memory cache
                    _cachedManifest = manifest;
                    _cacheTime = DateTime.UtcNow;
                }
                
                return manifest;
            }
        }
        catch (Exception ex)
        {
            Debug.WriteLine($"Failed to load manifest cache: {ex.Message}");
        }

        return null;
    }

    /// <summary>
    /// Gets the path to the local manifest cache file.
    /// </summary>
    private string GetCachePath()
    {
        return _pathService.CombinePath(_pathService.GetDataPath(), _modsManifestFileName);
    }

    public void Dispose()
    {
        _httpClient?.Dispose();
    }
}
