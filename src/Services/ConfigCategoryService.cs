using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Runtime.CompilerServices;
using System.Text.Json;
using UltraPlusModManager.Models;

namespace UltraPlusModManager.Services
{
    public class ConfigCategoryService
    {
        private Dictionary<string, List<string>> _categories;

        public ConfigCategoryService()
        {
            LoadCategories();
        }

        private void LoadCategories()
        {
            try
            {
                var assembly = Assembly.GetExecutingAssembly();
                using var stream = assembly.GetManifestResourceStream("UltraPlusModManager.src.Data.UltraPlusSettings_UI.json");
                if (stream != null)
                {
                    using var reader = new StreamReader(stream);
                    var json = reader.ReadToEnd();
                    _categories = JsonSerializer.Deserialize<Dictionary<string, List<string>>>(json) ?? new();
                }
                else
                {
                    _categories = new Dictionary<string, List<string>>();
                }
            }
            catch
            {
                _categories = new Dictionary<string, List<string>>();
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