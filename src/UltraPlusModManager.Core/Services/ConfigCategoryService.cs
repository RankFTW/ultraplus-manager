using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Text.Json;
using UltraPlusModManager.Models;

namespace UltraPlusModManager.Services
{
    public class ConfigCategoryService
    {
        private readonly string _cacheFileName = "ui_categories.json";
        private Dictionary<string, List<string>> _categories;
        private string _dataSource;

        public ConfigCategoryService()
        {
            _categories = new Dictionary<string, List<string>>();
            _dataSource = "Empty";
            LoadCategories();
        }

        /// <summary>
        /// Gets the source of the currently loaded categories ("Cache" or "Embedded").
        /// </summary>
        public string DataSource => _dataSource;

        /// <summary>
        /// Reloads categories from cache or embedded resource.
        /// </summary>
        public void Reload()
        {
            LoadCategories();
        }

        /// <summary>
        /// Loads categories from local cache (priority 1) or embedded resource (priority 2/fallback).
        /// Requirements 1.1, 1.5, 2.1, 2.2
        /// </summary>
        private void LoadCategories()
        {
            // Priority 1: Local cache (Requirement 2.2)
            var cachePath = Path.Combine(PathService.GetDataPath(), _cacheFileName);
            if (File.Exists(cachePath))
            {
                if (TryLoadFromFile(cachePath))
                {
                    _dataSource = "Cache";
                    Debug.WriteLine($"ConfigCategoryService: Loaded {_categories.Count} categories from cache");
                    return;
                }
                // If cache file exists but is invalid, fall through to embedded resource (Requirement 4.3)
                Debug.WriteLine("ConfigCategoryService: Cache file invalid, falling back to embedded resource");
            }

            // Priority 2: Embedded resource (Requirements 1.5, 4.3)
            LoadFromEmbeddedResource();
        }

        /// <summary>
        /// Attempts to load categories from a file path.
        /// </summary>
        /// <param name="path">The file path to load from</param>
        /// <returns>True if loading succeeded, false otherwise</returns>
        private bool TryLoadFromFile(string path)
        {
            try
            {
                var json = File.ReadAllText(path);
                var options = new JsonSerializerOptions { AllowTrailingCommas = true };
                var loaded = JsonSerializer.Deserialize<Dictionary<string, List<string>>>(json, options);

                if (loaded != null)
                {
                    _categories = loaded;
                    return true;
                }

                return false;
            }
            catch (Exception ex)
            {
                Debug.WriteLine($"ConfigCategoryService: Failed to load from file '{path}': {ex.Message}");
                return false;
            }
        }

        /// <summary>
        /// Loads categories from the embedded resource.
        /// </summary>
        private void LoadFromEmbeddedResource()
        {
            try
            {
                var assembly = Assembly.GetExecutingAssembly();
                using var stream = assembly.GetManifestResourceStream("UltraPlusModManager.src.Data.UltraPlusSettings_UI.json");
                if (stream != null)
                {
                    using var reader = new StreamReader(stream);
                    var json = reader.ReadToEnd();
                    _categories = JsonSerializer.Deserialize<Dictionary<string, List<string>>>(json)
                        ?? new Dictionary<string, List<string>>();
                    _dataSource = "Embedded";
                    Debug.WriteLine($"ConfigCategoryService: Loaded {_categories.Count} categories from embedded resource");
                }
                else
                {
                    _categories = new Dictionary<string, List<string>>();
                    _dataSource = "Empty";
                    Debug.WriteLine("ConfigCategoryService: Embedded resource not found, using empty dictionary");
                }
            }
            catch (Exception ex)
            {
                _categories = new Dictionary<string, List<string>>();
                _dataSource = "Empty";
                Debug.WriteLine($"ConfigCategoryService: Failed to load from embedded resource: {ex.Message}");
            }
        }

        public List<ConfigCategory> CategorizeSettings(List<ConfigSetting> settings)
        {
            var categories = new List<ConfigCategory>();
            var categorizedKeys = new HashSet<string>();
            var settingsDict = settings.ToDictionary(s => s.Key, s => s);
            
            foreach (var category in _categories)
            {
                var categorySettings = new List<ConfigSetting>();
                foreach (var settingKey in category.Value)
                {
                    if (settingsDict.TryGetValue(settingKey, out var setting))
                    {
                        categorySettings.Add(setting);
                        categorizedKeys.Add(settingKey);
                    }
                }

                if (categorySettings.Any())
                {
                    categories.Add(new ConfigCategory
                    {
                        Name = category.Key,
                        Settings = categorySettings
                    });
                }
            }

            // Uncategorized settings
            var uncategorized = settings.Where(s => !categorizedKeys.Contains(s.Key)).ToList();
            if (uncategorized.Any())
            {
                categories.Add(new ConfigCategory
                {
                    Name = "Other",
                    Settings = uncategorized
                });
            }
            
            return categories;
        }
    }

    public class ConfigCategory
    {
        public string Name { get; set; }
        public List<ConfigSetting> Settings { get; set; } = new();
    }
}