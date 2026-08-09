using System;
using System.Collections.Generic;
using System.IO;
using System.Net.Http;
using System.Reflection;
using System.Text.Json;
using System.Threading.Tasks;

namespace UltraPlusManager.Linux.Services;

/// <inheritdoc cref="ISettingNameOverrideService"/>
public class SettingNameOverrideService : ISettingNameOverrideService
{
    private const string CacheFileName = "name_overrides.json";
    private const string EmbeddedResourceName = "UltraPlusManager.Linux.Data.UltraPlusSettings_name_overrides.json";
    private const string CloudFrontUrl = "https://d25cpafae92g0h.cloudfront.net/name_overrides.json";

    private readonly IPathService _pathService;
    private readonly HttpClient _httpClient;

    private Dictionary<string, string> _overrides;

    public SettingNameOverrideService(IPathService pathService)
    {
        _pathService = pathService;
        _httpClient = new HttpClient { Timeout = TimeSpan.FromSeconds(30) };
        _httpClient.DefaultRequestHeaders.Add("User-Agent", "UltraPlusManager.Linux/1.0");

        var cachePath = GetCachePath();
        _overrides = (File.Exists(cachePath) ? TryLoadFromFile(cachePath) : null)
            ?? LoadFromEmbeddedResource()
            ?? new Dictionary<string, string>(StringComparer.Ordinal);
    }

    public string GetDisplayName(string settingKey)
    {
        if (string.IsNullOrWhiteSpace(settingKey))
            return settingKey;

        return _overrides.TryGetValue(settingKey, out var displayName) && !string.IsNullOrWhiteSpace(displayName)
            ? displayName
            : settingKey;
    }

    public async Task<bool> SyncFromCloudAsync()
    {
        try
        {
            var response = await _httpClient.GetAsync(CloudFrontUrl);
            if (!response.IsSuccessStatusCode)
                return false;

            var json = await response.Content.ReadAsStringAsync();
            var options = new JsonSerializerOptions { AllowTrailingCommas = true };
            var loaded = JsonSerializer.Deserialize<Dictionary<string, string>>(json, options);
            if (loaded == null)
                return false;

            var cachePath = GetCachePath();
            Directory.CreateDirectory(Path.GetDirectoryName(cachePath)!);
            await File.WriteAllTextAsync(cachePath, json);

            _overrides = new Dictionary<string, string>(loaded, StringComparer.Ordinal);
            return true;
        }
        catch
        {
            return false;
        }
    }

    private string GetCachePath() => Path.Combine(_pathService.GetDataPath(), CacheFileName);

    private static Dictionary<string, string>? TryLoadFromFile(string path)
    {
        try
        {
            var options = new JsonSerializerOptions { AllowTrailingCommas = true };
            var loaded = JsonSerializer.Deserialize<Dictionary<string, string>>(File.ReadAllText(path), options);
            return loaded != null ? new Dictionary<string, string>(loaded, StringComparer.Ordinal) : null;
        }
        catch
        {
            return null;
        }
    }

    private static Dictionary<string, string>? LoadFromEmbeddedResource()
    {
        try
        {
            var assembly = Assembly.GetExecutingAssembly();
            using var stream = assembly.GetManifestResourceStream(EmbeddedResourceName);
            if (stream == null)
                return null;

            var options = new JsonSerializerOptions { AllowTrailingCommas = true };
            var loaded = JsonSerializer.Deserialize<Dictionary<string, string>>(stream, options);
            return loaded != null ? new Dictionary<string, string>(loaded, StringComparer.Ordinal) : null;
        }
        catch
        {
            return null;
        }
    }
}
