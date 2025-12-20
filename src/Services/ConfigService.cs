using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using System.Threading.Tasks;
using UltraPlusModManager.Models;

namespace UltraPlusModManager.Services
{
    public class ConfigService
    {
        private readonly ConfigCategoryService _categoryService;
        
        public ConfigService()
        {
            _categoryService = new ConfigCategoryService();
        }

        public List<ConfigSetting> LoadConfig(string configPath)
        {
            var settings = new List<ConfigSetting>();
            
            if (!File.Exists(configPath))
            {
                return settings;
            }

            // Load parser-friendly settings for display information
            var configDir = Path.GetDirectoryName(configPath);
            var parserFriendlyPath = Path.Combine(configDir, "parser_friendly_settings.ini");
            var parserSettings = LoadParserFriendlySettings(parserFriendlyPath);

            // Load current values from UltraPlusConfig.ini
            var currentValues = LoadCurrentValues(configPath);

            // Load default values
            var defaultPath = configPath.Replace(".ini", ".default");
            var defaultValues = new Dictionary<string, string>();
            if (File.Exists(defaultPath))
            {
                defaultValues = LoadDefaultValues(defaultPath);
            }

            // Combine parser settings with current values
            foreach (var parserSetting in parserSettings)
            {
                var setting = new ConfigSetting
                {
                    Key = parserSetting.Key,
                    Value = currentValues.GetValueOrDefault(parserSetting.Key, parserSetting.DefaultValue ?? ""),
                    Options = parserSetting.Options,
                    Description = parserSetting.Description,
                    Keybind = parserSetting.Keybind,
                    DefaultValue = parserSetting.DefaultValue ?? defaultValues.GetValueOrDefault(parserSetting.Key, ""),
                    Type = parserSetting.Type,
                    Category = parserSetting.Category,
                    IsAdvanced = parserSetting.IsAdvanced,
                    ValueType = parserSetting.ValueType,
                    Min = parserSetting.Min,
                    Max = parserSetting.Max,
                    Step = parserSetting.Step
                };
                settings.Add(setting);
            }

            // Assign categories using ConfigCategoryService
            var categories = _categoryService.CategorizeSettings(settings);
            foreach (var category in categories)
            {
                foreach (var setting in category.Settings)
                {
                    setting.Category = category.Name;
                }
            }
            
            // Sort settings based on preferences
            var dataService = new DataPersistenceService();
            var preferences = dataService.LoadData<UserPreferences>("preferences.json");
            
            if (preferences.ShowCategories)
            {
                var categoryOrder = categories.Select(c => c.Name).ToList();
                
                return preferences.ShowAdvancedSeparately
                    ? settings.OrderBy(s => s.IsAdvanced)
                             .ThenBy(s => categoryOrder.IndexOf(s.Category))
                             .ThenBy(s => s.Key).ToList()
                    : settings.OrderBy(s => categoryOrder.IndexOf(s.Category))
                             .ThenBy(s => s.Key).ToList();
            }
            else
            {
                return preferences.ShowAdvancedSeparately 
                    ? settings.OrderBy(s => s.IsAdvanced).ThenBy(s => s.Key).ToList()
                    : settings.OrderBy(s => s.Key).ToList();
            }
        }

        public bool UpdateExistingSettings(List<ConfigSetting> existingSettings, string configPath)
        {
            if (!File.Exists(configPath)) return false;
            
            // Check if parser-friendly settings file has changed
            var configDir = Path.GetDirectoryName(configPath);
            var parserFriendlyPath = Path.Combine(configDir, "parser_friendly_settings.ini");
            if (File.Exists(parserFriendlyPath))
            {
                var parserSettings = LoadParserFriendlySettings(parserFriendlyPath);
                var existingKeys = existingSettings.Select(s => s.Key).ToHashSet();
                var parserKeys = parserSettings.Select(s => s.Key).ToHashSet();
                
                // Force full reload if parser settings have different keys or metadata changed
                if (!parserKeys.SetEquals(existingKeys))
                {
                    return false;
                }
                
                // Check if any parser metadata has changed
                foreach (var parserSetting in parserSettings)
                {
                    var existingSetting = existingSettings.FirstOrDefault(s => s.Key == parserSetting.Key);
                    if (existingSetting != null)
                    {
                        if (existingSetting.Description != parserSetting.Description ||
                            existingSetting.Keybind != parserSetting.Keybind ||
                            !AreOptionsEqual(existingSetting.Options, parserSetting.Options))
                        {
                            return false; // Force full reload
                        }
                    }
                }
            }
            
            var currentValues = LoadCurrentValues(configPath);
            var existingKeys2 = existingSettings.Select(s => s.Key).ToHashSet();
            
            // Check if there are new settings
            if (currentValues.Keys.Any(k => !existingKeys2.Contains(k)))
            {
                return false; // Force full reload
            }
            
            foreach (var setting in existingSettings)
            {
                if (currentValues.TryGetValue(setting.Key, out var newValue) && setting.Value != newValue)
                {
                    setting.Value = newValue;
                }
            }
            
            return true; // Incremental update successful
        }
        
        private bool AreOptionsEqual(string[] options1, string[] options2)
        {
            if (options1 == null && options2 == null) return true;
            if (options1 == null || options2 == null) return false;
            if (options1.Length != options2.Length) return false;
            
            for (int i = 0; i < options1.Length; i++)
            {
                if (options1[i] != options2[i]) return false;
            }
            return true;
        }

        private List<ConfigSetting> LoadParserFriendlySettings(string parserPath)
        {
            var settings = new List<ConfigSetting>();
            
            if (!File.Exists(parserPath))
            {
                return settings;
            }

            try
            {
                var lines = File.ReadAllLines(parserPath);
                var currentSetting = new ConfigSetting();
                
                foreach (var line in lines)
                {
                    var trimmed = line.Trim();
                    if (string.IsNullOrEmpty(trimmed)) 
                    {
                        if (!string.IsNullOrEmpty(currentSetting.Key))
                        {
                            settings.Add(currentSetting);
                            currentSetting = new ConfigSetting();
                        }
                        continue;
                    }
                    
                    var parts = trimmed.Split('=', 2);
                    if (parts.Length != 2) continue;
                    
                    var keyParts = parts[0].Split('.');
                    if (keyParts.Length != 2) continue;
                    
                    var settingKey = keyParts[0];
                    var property = keyParts[1];
                    var value = parts[1].Trim('"');
                    
                    if (currentSetting.Key != settingKey)
                    {
                        if (!string.IsNullOrEmpty(currentSetting.Key))
                        {
                            settings.Add(currentSetting);
                        }
                        currentSetting = new ConfigSetting { Key = settingKey };
                    }
                    
                    switch (property)
                    {
                        case "Comment":
                            var semicolonIndex = value.IndexOf(';');
                            currentSetting.Description = semicolonIndex >= 0 ? value.Substring(semicolonIndex + 1).Trim() : value;
                            break;
                        case "Type":
                            currentSetting.Type = value;
                            break;
                        case "Default":
                            currentSetting.DefaultValue = value;
                            break;
                        case "Category":
                            currentSetting.IsAdvanced = value == "Advanced";
                            break;
                        case "Values":
                        case "UserSettings":
                            currentSetting.Options = value.Split(',');
                            break;
                        case "Shortcut":
                            currentSetting.Keybind = value;
                            break;
                        case "ValueType":
                            currentSetting.ValueType = value;
                            break;
                        case "Min":
                            if (double.TryParse(value, NumberStyles.Float, CultureInfo.InvariantCulture, out var min)) currentSetting.Min = min;
                            break;
                        case "Max":
                            if (double.TryParse(value, NumberStyles.Float, CultureInfo.InvariantCulture, out var max)) currentSetting.Max = max;
                            break;
                        case "Step":
                            if (double.TryParse(value, NumberStyles.Float, CultureInfo.InvariantCulture, out var step)) currentSetting.Step = step;
                            break;
                    }
                }
                
                if (!string.IsNullOrEmpty(currentSetting.Key))
                {
                    settings.Add(currentSetting);
                }
            }
            catch { }
            
            return settings;
        }

        private Dictionary<string, string> LoadCurrentValues(string configPath)
        {
            var values = new Dictionary<string, string>();
            
            try
            {
                var lines = File.ReadAllLines(configPath);
                foreach (var line in lines)
                {
                    var trimmed = line.Trim();
                    if (string.IsNullOrEmpty(trimmed) || trimmed.StartsWith(";")) continue;
                    
                    var match = Regex.Match(trimmed, @"^(\w+)=(.+)$");
                    if (match.Success)
                    {
                        values[match.Groups[1].Value] = match.Groups[2].Value;
                    }
                }
            }
            catch { }
            
            return values;
        }

        private Dictionary<string, string> LoadDefaultValues(string defaultPath)
        {
            var defaults = new Dictionary<string, string>();
            try
            {
                var lines = File.ReadAllLines(defaultPath);
                foreach (var line in lines)
                {
                    var trimmed = line.Trim();
                    if (string.IsNullOrEmpty(trimmed) || trimmed.StartsWith(";")) continue;
                    
                    var match = Regex.Match(trimmed, @"^(\w+)=(.+)$");
                    if (match.Success)
                    {
                        defaults[match.Groups[1].Value] = match.Groups[2].Value;
                    }
                }
            }
            catch { }
            return defaults;
        }

        public Task SaveConfig(string configPath, List<ConfigSetting> settings)
        {
            try
            {
                var lines = File.Exists(configPath) ? File.ReadAllLines(configPath).ToList() : new List<string>();
                var settingsDict = settings.ToDictionary(s => s.Key, s => s.Value);

                for (int i = 0; i < lines.Count; i++)
                {
                    var line = lines[i].Trim();
                    var match = Regex.Match(line, @"^(\w+)=(.+)$");
                    if (match.Success && settingsDict.ContainsKey(match.Groups[1].Value))
                    {
                        lines[i] = $"{match.Groups[1].Value}={settingsDict[match.Groups[1].Value]}";
                        settingsDict.Remove(match.Groups[1].Value);
                    }
                }

                foreach (var kvp in settingsDict)
                {
                    lines.Add($"{kvp.Key}={kvp.Value}");
                }

                File.WriteAllLines(configPath, lines);
                return Task.CompletedTask;
            }
            catch (Exception ex)
            {
                System.Diagnostics.Debug.WriteLine($"Config save error: {ex.Message}");
                return Task.FromException(ex);
            }
        }
        
        public List<string> GetAvailablePresets(string configPath)
        {
            var presets = new List<string>();
            var configDir = Path.GetDirectoryName(configPath);
            
            if (Directory.Exists(configDir))
            {
                var presetFiles = Directory.GetFiles(configDir, "preset_*.ini");
                foreach (var file in presetFiles)
                {
                    var fileName = Path.GetFileNameWithoutExtension(file);
                    var presetName = fileName.Replace("preset_", "");
                    presets.Add(presetName);
                }
            }
            
            return presets;
        }
        
        public bool ApplyPreset(string configPath, string presetName, List<ConfigSetting> currentSettings)
        {
            var configDir = Path.GetDirectoryName(configPath);
            var presetPath = Path.Combine(configDir, $"preset_{presetName}.ini");
            
            System.Diagnostics.Debug.WriteLine($"ApplyPreset: presetName={presetName}, presetPath={presetPath}");
            
            if (!File.Exists(presetPath))
            {
                System.Diagnostics.Debug.WriteLine($"Preset file not found: {presetPath}");
                return false;
            }
            
            string[] lines;
            try
            {
                lines = File.ReadAllLines(presetPath);
            }
            catch (IOException)
            {
                System.Diagnostics.Debug.WriteLine($"Unable to read preset file: {presetPath}");
                return false;
            }
            catch (UnauthorizedAccessException)
            {
                System.Diagnostics.Debug.WriteLine($"Access denied to preset file: {presetPath}");
                return false;
            }
            var presetValues = new Dictionary<string, string>();
            
            foreach (var line in lines)
            {
                var trimmed = line.Trim();
                if (string.IsNullOrEmpty(trimmed) || trimmed.StartsWith(";")) continue;
                
                var match = Regex.Match(trimmed, @"^(\w+)=(.+)$");
                if (match.Success)
                {
                    presetValues[match.Groups[1].Value] = match.Groups[2].Value;
                }
            }
            
            System.Diagnostics.Debug.WriteLine($"Loaded {presetValues.Count} preset values");
            
            foreach (var kvp in presetValues)
            {
                try
                {
                    var currentSetting = currentSettings.FirstOrDefault(s => s.Key == kvp.Key);
                    if (currentSetting != null)
                    {
                        // Validate the preset value is in the setting's options
                        if (currentSetting.Options != null && currentSetting.Options.Length > 0)
                        {
                            if (currentSetting.Options.Contains(kvp.Value))
                            {
                                System.Diagnostics.Debug.WriteLine($"Applying: {kvp.Key} = {currentSetting.Value} -> {kvp.Value}");
                                currentSetting.Value = kvp.Value;
                            }
                            else
                            {
                                System.Diagnostics.Debug.WriteLine($"Invalid preset value '{kvp.Value}' for {kvp.Key}, skipping");
                            }
                        }
                        else
                        {
                            // No options validation needed, apply directly
                            System.Diagnostics.Debug.WriteLine($"Applying: {kvp.Key} = {currentSetting.Value} -> {kvp.Value}");
                            currentSetting.Value = kvp.Value;
                        }
                    }
                    else
                    {
                        System.Diagnostics.Debug.WriteLine($"Setting not found: {kvp.Key}");
                    }
                }
                catch (Exception ex)
                {
                    System.Diagnostics.Debug.WriteLine($"Error applying preset value {kvp.Key}={kvp.Value}: {ex.Message}");
                }
            }
            
            return true;
        }


    }
}