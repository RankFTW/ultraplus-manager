using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Reflection;
using System.Text.Json;

namespace UltraPlusModManager.Services
{
    public class SettingNameOverrideService : ISettingNameOverrideService
    {
        private const string EmbeddedResourceName = "UltraPlusModManager.src.Data.UltraPlusSettings_name_overrides.json";

        private readonly string _cachePath;
        private Dictionary<string, string> _overrides;

        public SettingNameOverrideService()
            : this(Path.Combine(PathService.GetDataPath(), "name_overrides.json"))
        {
        }

        internal SettingNameOverrideService(string cachePath)
        {
            _cachePath = cachePath;
            _overrides = new Dictionary<string, string>(StringComparer.Ordinal);
            Reload();
        }

        public string GetDisplayName(string settingKey)
        {
            if (string.IsNullOrWhiteSpace(settingKey))
                return settingKey;

            return _overrides.TryGetValue(settingKey, out var displayName)
                && !string.IsNullOrWhiteSpace(displayName)
                    ? displayName
                    : settingKey;
        }

        public void Reload()
        {
            if (TryLoadFromFile(_cachePath, out var cachedOverrides))
            {
                _overrides = cachedOverrides;
                Debug.WriteLine($"SettingNameOverrideService: Loaded {_overrides.Count} overrides from cache");
                return;
            }

            _overrides = LoadEmbeddedOverrides();
            Debug.WriteLine($"SettingNameOverrideService: Loaded {_overrides.Count} overrides from embedded resource");
        }

        private static bool TryLoadFromFile(string path, out Dictionary<string, string> overrides)
        {
            overrides = null;
            if (string.IsNullOrWhiteSpace(path) || !File.Exists(path))
                return false;

            try
            {
                var options = new JsonSerializerOptions { AllowTrailingCommas = true };
                var loaded = JsonSerializer.Deserialize<Dictionary<string, string>>(File.ReadAllText(path), options);
                if (loaded == null)
                    return false;

                overrides = new Dictionary<string, string>(loaded, StringComparer.Ordinal);
                return true;
            }
            catch (Exception ex)
            {
                Debug.WriteLine($"SettingNameOverrideService: Failed to load cache '{path}': {ex.Message}");
                return false;
            }
        }

        private static Dictionary<string, string> LoadEmbeddedOverrides()
        {
            try
            {
                var assembly = Assembly.GetExecutingAssembly();
                using var stream = assembly.GetManifestResourceStream(EmbeddedResourceName);
                if (stream == null)
                {
                    Debug.WriteLine($"SettingNameOverrideService: Embedded resource '{EmbeddedResourceName}' not found");
                    return new Dictionary<string, string>(StringComparer.Ordinal);
                }

                var options = new JsonSerializerOptions { AllowTrailingCommas = true };
                var loaded = JsonSerializer.Deserialize<Dictionary<string, string>>(stream, options);
                return loaded != null
                    ? new Dictionary<string, string>(loaded, StringComparer.Ordinal)
                    : new Dictionary<string, string>(StringComparer.Ordinal);
            }
            catch (Exception ex)
            {
                Debug.WriteLine($"SettingNameOverrideService: Failed to load embedded overrides: {ex.Message}");
                return new Dictionary<string, string>(StringComparer.Ordinal);
            }
        }
    }
}