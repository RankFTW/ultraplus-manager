using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Reflection;
using System.Text.Json;

namespace UltraPlusModManager.Services
{
    /// <summary>
    /// Service for managing description overrides for UltraPlus settings.
    /// Loads overrides from local cache (priority 1) or embedded resource (priority 2/fallback).
    /// Supports ignore marker ('!') and empty value detection.
    /// </summary>
    public class DescriptionOverrideService : IDescriptionOverrideService
    {
        private const string CacheFileName = "description_overrides.json";
        private const string EmbeddedResourceName = "UltraPlusModManager.src.Data.UltraPlusSettings_description_overrides.json";
        
        private Dictionary<string, string> _overrides;
        private string _dataSource;

        /// <summary>
        /// Initializes a new instance of the DescriptionOverrideService.
        /// Automatically loads overrides from cache or embedded resource.
        /// </summary>
        public DescriptionOverrideService()
        {
            _overrides = new Dictionary<string, string>();
            _dataSource = "Empty";
            LoadOverrides();
        }

        /// <inheritdoc />
        public string? GetOverride(string settingKey)
        {
            if (string.IsNullOrEmpty(settingKey))
                return null;

            if (!_overrides.TryGetValue(settingKey, out var value))
                return null;

            // Check for ignore marker ('!') or empty/whitespace value
            // Requirements 3.1, 3.2: Return null if value starts with '!' or is empty/whitespace
            if (string.IsNullOrWhiteSpace(value) || value.StartsWith("!"))
                return null;

            // Requirement 3.3: Return the override description
            return value;
        }

        /// <inheritdoc />
        public bool HasOverride(string settingKey)
        {
            if (string.IsNullOrEmpty(settingKey))
                return false;

            return _overrides.ContainsKey(settingKey);
        }

        /// <inheritdoc />
        public void Reload()
        {
            LoadOverrides();
        }

        /// <inheritdoc />
        public string DataSource => _dataSource;

        /// <summary>
        /// Loads overrides from local cache (priority 1) or embedded resource (priority 2/fallback).
        /// Requirements 1.4, 1.5, 2.1, 2.2
        /// </summary>
        private void LoadOverrides()
        {
            // Priority 1: Local cache (Requirement 2.2)
            var cachePath = Path.Combine(PathService.GetDataPath(), CacheFileName);
            if (File.Exists(cachePath))
            {
                if (TryLoadFromFile(cachePath))
                {
                    _dataSource = "Cache";
                    Debug.WriteLine($"DescriptionOverrideService: Loaded {_overrides.Count} overrides from cache");
                    return;
                }
                // If cache file exists but is invalid, fall through to embedded resource
                Debug.WriteLine("DescriptionOverrideService: Cache file invalid, falling back to embedded resource");
            }

            // Priority 2: Embedded resource (Requirements 1.5, 5.3)
            if (LoadFromEmbeddedResource())
            {
                _dataSource = "Embedded";
                Debug.WriteLine($"DescriptionOverrideService: Loaded {_overrides.Count} overrides from embedded resource");
            }
            else
            {
                _dataSource = "Empty";
                _overrides = new Dictionary<string, string>();
                Debug.WriteLine("DescriptionOverrideService: No overrides loaded, using empty dictionary");
            }
        }

        /// <summary>
        /// Attempts to load overrides from a file path.
        /// </summary>
        /// <param name="path">The file path to load from</param>
        /// <returns>True if loading succeeded, false otherwise</returns>
        private bool TryLoadFromFile(string path)
        {
            try
            {
                var json = File.ReadAllText(path);
                var options = new JsonSerializerOptions { AllowTrailingCommas = true };
                var loaded = JsonSerializer.Deserialize<Dictionary<string, string>>(json, options);
                
                if (loaded != null)
                {
                    _overrides = loaded;
                    return true;
                }
                
                return false;
            }
            catch (Exception ex)
            {
                // Requirement 5.3: Log error and fall back
                Debug.WriteLine($"DescriptionOverrideService: Failed to load from file '{path}': {ex.Message}");
                return false;
            }
        }

        /// <summary>
        /// Loads overrides from the embedded resource.
        /// </summary>
        /// <returns>True if loading succeeded, false otherwise</returns>
        private bool LoadFromEmbeddedResource()
        {
            try
            {
                var assembly = Assembly.GetExecutingAssembly();
                using var stream = assembly.GetManifestResourceStream(EmbeddedResourceName);
                
                if (stream == null)
                {
                    Debug.WriteLine($"DescriptionOverrideService: Embedded resource '{EmbeddedResourceName}' not found");
                    return false;
                }

                var options = new JsonSerializerOptions { AllowTrailingCommas = true };
                var loaded = JsonSerializer.Deserialize<Dictionary<string, string>>(stream, options);
                
                if (loaded != null)
                {
                    _overrides = loaded;
                    return true;
                }
                
                return false;
            }
            catch (Exception ex)
            {
                // Requirement 5.3: Log error
                Debug.WriteLine($"DescriptionOverrideService: Failed to load from embedded resource: {ex.Message}");
                return false;
            }
        }
    }
}
