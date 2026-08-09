using System;
using System.Collections.Generic;
using System.IO;
using System.Reflection;
using System.Text.Json;

namespace UltraPlusManager.Linux.Services;

/// <inheritdoc cref="IDescriptionOverrideService"/>
public class DescriptionOverrideService : IDescriptionOverrideService
{
    private const string CacheFileName = "description_overrides.json";
    private const string EmbeddedResourceName = "UltraPlusManager.Linux.Data.UltraPlusSettings_description_overrides.json";

    private readonly Dictionary<string, string> _overrides;

    public DescriptionOverrideService(IPathService pathService)
    {
        var cachePath = Path.Combine(pathService.GetDataPath(), CacheFileName);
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
