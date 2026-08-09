using System;
using System.Collections.Generic;
using System.IO;
using System.Reflection;
using System.Text.Json;

namespace UltraPlusManager.Linux.Services;

/// <inheritdoc cref="ISettingNameOverrideService"/>
public class SettingNameOverrideService : ISettingNameOverrideService
{
    private const string CacheFileName = "name_overrides.json";
    private const string EmbeddedResourceName = "UltraPlusManager.Linux.Data.UltraPlusSettings_name_overrides.json";

    private readonly Dictionary<string, string> _overrides;

    public SettingNameOverrideService(IPathService pathService)
    {
        var cachePath = Path.Combine(pathService.GetDataPath(), CacheFileName);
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
