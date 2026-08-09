using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Net.Http;
using System.Reflection;
using System.Text.Json;
using System.Threading.Tasks;
using UltraPlusManager.Linux.Models;

namespace UltraPlusManager.Linux.Services;

/// <inheritdoc cref="IConfigCategoryService"/>
public class ConfigCategoryService : IConfigCategoryService
{
    private const string CacheFileName = "ui_categories.json";
    private const string EmbeddedResourceName = "UltraPlusManager.Linux.Data.UltraPlusSettings_UI.json";
    private const string CloudFrontUrl = "https://d25cpafae92g0h.cloudfront.net/ui_categories.json";

    private readonly IPathService _pathService;
    private readonly HttpClient _httpClient;

    private Dictionary<string, List<string>> _categories;

    public ConfigCategoryService(IPathService pathService)
    {
        _pathService = pathService;
        _httpClient = new HttpClient { Timeout = TimeSpan.FromSeconds(30) };
        _httpClient.DefaultRequestHeaders.Add("User-Agent", "UltraPlusManager.Linux/1.0");

        var cachePath = GetCachePath();
        _categories = (File.Exists(cachePath) ? TryLoadFromFile(cachePath) : null)
            ?? LoadFromEmbeddedResource()
            ?? new Dictionary<string, List<string>>();
    }

    public List<ConfigCategoryGroup> CategorizeSettings(IReadOnlyList<ConfigSetting> settings)
    {
        var groups = new List<ConfigCategoryGroup>();
        var categorizedKeys = new HashSet<string>();
        var settingsByKey = settings.ToDictionary(s => s.Key, s => s);

        foreach (var category in _categories)
        {
            var group = new ConfigCategoryGroup { Name = category.Key };
            foreach (var settingKey in category.Value)
            {
                if (settingsByKey.TryGetValue(settingKey, out var setting))
                {
                    group.Settings.Add(setting);
                    categorizedKeys.Add(settingKey);
                }
            }

            if (group.Settings.Count > 0)
                groups.Add(group);
        }

        var uncategorized = settings.Where(s => !categorizedKeys.Contains(s.Key)).ToList();
        if (uncategorized.Count > 0)
        {
            var other = new ConfigCategoryGroup { Name = "Other" };
            foreach (var setting in uncategorized)
                other.Settings.Add(setting);
            groups.Add(other);
        }

        return groups;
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
            var loaded = JsonSerializer.Deserialize<Dictionary<string, List<string>>>(json, options);
            if (loaded == null)
                return false;

            var cachePath = GetCachePath();
            Directory.CreateDirectory(Path.GetDirectoryName(cachePath)!);
            await File.WriteAllTextAsync(cachePath, json);

            _categories = loaded;
            return true;
        }
        catch
        {
            return false;
        }
    }

    private string GetCachePath() => Path.Combine(_pathService.GetDataPath(), CacheFileName);

    private static Dictionary<string, List<string>>? TryLoadFromFile(string path)
    {
        try
        {
            var options = new JsonSerializerOptions { AllowTrailingCommas = true };
            return JsonSerializer.Deserialize<Dictionary<string, List<string>>>(File.ReadAllText(path), options);
        }
        catch
        {
            return null;
        }
    }

    private static Dictionary<string, List<string>>? LoadFromEmbeddedResource()
    {
        try
        {
            var assembly = Assembly.GetExecutingAssembly();
            using var stream = assembly.GetManifestResourceStream(EmbeddedResourceName);
            if (stream == null)
                return null;

            var options = new JsonSerializerOptions { AllowTrailingCommas = true };
            return JsonSerializer.Deserialize<Dictionary<string, List<string>>>(stream, options);
        }
        catch
        {
            return null;
        }
    }
}
