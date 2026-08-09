using System;
using System.Collections.Generic;
using System.IO;
using System.Net.Http;
using System.Reflection;
using System.Text.Json;
using System.Threading.Tasks;

namespace UltraPlusManager.Linux.Services;

/// <inheritdoc cref="IDescriptionOverrideService"/>
public class DescriptionOverrideService : IDescriptionOverrideService
{
    private const string CacheFileName = "description_overrides.json";
    private const string EmbeddedResourceName = "UltraPlusManager.Linux.Data.UltraPlusSettings_description_overrides.json";
    private const string CloudFrontUrl = "https://d25cpafae92g0h.cloudfront.net/description_overrides.json";

    private readonly IPathService _pathService;
    private readonly HttpClient _httpClient;

    private Dictionary<string, string> _overrides;

    public DescriptionOverrideService(IPathService pathService)
    {
        _pathService = pathService;
        _httpClient = new HttpClient { Timeout = TimeSpan.FromSeconds(30) };
        _httpClient.DefaultRequestHeaders.Add("User-Agent", "UltraPlusManager.Linux/1.0");

        var cachePath = GetCachePath();
        _overrides = (File.Exists(cachePath) ? TryLoadFromFile(cachePath) : null)
            ?? LoadFromEmbeddedResource()
            ?? new Dictionary<string, string>();
    }

    public string? GetOverride(string settingKey)
    {
        if (string.IsNullOrEmpty(settingKey))
            return null;

        if (!_overrides.TryGetValue(settingKey, out var value))
            return null;

        return string.IsNullOrWhiteSpace(value) || value.StartsWith('!') ? null : value;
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

            _overrides = loaded;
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
            return JsonSerializer.Deserialize<Dictionary<string, string>>(File.ReadAllText(path), options);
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
            return JsonSerializer.Deserialize<Dictionary<string, string>>(stream, options);
        }
        catch
        {
            return null;
        }
    }
}
