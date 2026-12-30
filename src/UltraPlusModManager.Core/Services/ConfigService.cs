using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Text.Json;
using System.Text.RegularExpressions;
using System.Threading.Tasks;
using UltraPlusModManager.Models;

namespace UltraPlusModManager.Services
{
    public class ConfigService
    {
        private readonly ConfigCategoryService _categoryService;
        private readonly IDescriptionOverrideService _descriptionOverrideService;
        private readonly ISettingNameOverrideService _settingNameOverrideService;
        private readonly Dictionary<string, Dictionary<string, string>> _performanceCosts;
        private readonly IPathResolutionService _pathService;
        
        /// <summary>
        /// Strips inline comments from an INI value.
        /// Handles the format: value; comment text
        /// Preserves values that are purely semicolons or start with semicolons as part of the value.
        /// </summary>
        private static string StripInlineComment(string value)
        {
            // Look for "; " (semicolon followed by space) which indicates an inline comment
            // Plain ";" at position 0 is a comment line (handled elsewhere), but mid-value 
            // semicolons like "0.2; description" need the comment stripped
            var idx = value.IndexOf("; ", StringComparison.Ordinal);
            if (idx > 0)
                return value.Substring(0, idx).TrimEnd();
            return value;
        }

        public ConfigService() : this(
            new PathResolutionService(),
            new DescriptionOverrideService(),
            new SettingNameOverrideService())
        {
        }

        public ConfigService(IPathResolutionService pathService) : this(
            pathService,
            new DescriptionOverrideService(),
            new SettingNameOverrideService())
        {
        }

        public ConfigService(IPathResolutionService pathService, IDescriptionOverrideService descriptionOverrideService)
            : this(pathService, descriptionOverrideService, new SettingNameOverrideService())
        {
        }

        public ConfigService(
            IPathResolutionService pathService,
            IDescriptionOverrideService descriptionOverrideService,
            ISettingNameOverrideService settingNameOverrideService)
        {
            _categoryService = new ConfigCategoryService();
            _descriptionOverrideService = descriptionOverrideService ?? new DescriptionOverrideService();
            _settingNameOverrideService = settingNameOverrideService ?? new SettingNameOverrideService();
            _performanceCosts = LoadPerformanceCosts();
            _pathService = pathService ?? new PathResolutionService();
        }

        private Dictionary<string, Dictionary<string, string>> LoadPerformanceCosts()
        {
            try
            {
                var assembly = Assembly.GetExecutingAssembly();
                var resourceName = "UltraPlusModManager.src.Data.UltraPlusSettings_performance.json";
                using var stream = assembly.GetManifestResourceStream(resourceName);
                if (stream != null)
                {
                    var options = new JsonSerializerOptions { AllowTrailingCommas = true };
                    return JsonSerializer.Deserialize<Dictionary<string, Dictionary<string, string>>>(stream, options) ?? new Dictionary<string, Dictionary<string, string>>();
                }
            }
            catch { }
            return new Dictionary<string, Dictionary<string, string>>();
        }

        public List<ConfigSetting> LoadConfig(string configPath, Game game = null)
        {
            var settings = new List<ConfigSetting>();
            
            // Resolve the config path in case it's a symlink
            var resolvedConfigPath = _pathService.ResolvePath(configPath);
            if (resolvedConfigPath == null || !File.Exists(resolvedConfigPath))
            {
                return settings;
            }

            // Determine parser config directory - if legacy path, find UE4SS location
            var parserConfigDir = GetParserConfigDirectory(resolvedConfigPath, game);
            
            // Load parser-friendly settings from UE4SS location
            var parserFriendlyPath = Path.Combine(parserConfigDir, "parser_friendly_settings.ini");
            var parserSettings = LoadParserFriendlySettings(parserFriendlyPath);

            // Load current values from actual config location
            var currentValues = LoadCurrentValues(resolvedConfigPath);

            // Load default values
            var defaultPath = resolvedConfigPath.Replace(".ini", ".default");
            var resolvedDefaultPath = _pathService.ResolvePath(defaultPath) ?? defaultPath;
            var defaultValues = new Dictionary<string, string>();
            if (File.Exists(resolvedDefaultPath))
            {
                defaultValues = LoadDefaultValues(resolvedDefaultPath);
            }

            // Combine parser settings with current values
            foreach (var parserSetting in parserSettings)
            {
                var performanceCost = "none";
                if (_performanceCosts.TryGetValue(parserSetting.Key, out var costs))
                {
                    var currentValue = currentValues.GetValueOrDefault(parserSetting.Key, parserSetting.DefaultValue ?? "");
                    performanceCost = costs.GetValueOrDefault(currentValue, "none");
                }

                var setting = new ConfigSetting
                {
                    Key = parserSetting.Key,
                    FriendlyName = _settingNameOverrideService.GetDisplayName(parserSetting.Key),
                    // Set Type, Min, Max, Step BEFORE Value so numeric normalization works
                    Type = parserSetting.Type,
                    Min = parserSetting.Min,
                    Max = parserSetting.Max,
                    Step = parserSetting.Step,
                    Value = currentValues.GetValueOrDefault(parserSetting.Key, parserSetting.DefaultValue ?? ""),
                    Options = parserSetting.Options,
                    Description = parserSetting.UseModDescription
                        ? parserSetting.Description
                        : _descriptionOverrideService.GetOverride(parserSetting.Key) ?? parserSetting.Description,
                    Keybind = parserSetting.Keybind,
                    DefaultValue = parserSetting.DefaultValue ?? defaultValues.GetValueOrDefault(parserSetting.Key, ""),
                    PerformanceCost = performanceCost,
                    Category = parserSetting.Category,
                    IsAdvanced = parserSetting.IsAdvanced,
                    ValueType = parserSetting.ValueType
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
            
            return settings;
        }

        public bool UpdateExistingSettings(List<ConfigSetting> existingSettings, string configPath, Game game = null)
        {
            if (!File.Exists(configPath)) return false;
            
            // Determine parser config directory - if legacy path, find UE4SS location
            var parserConfigDir = GetParserConfigDirectory(configPath, game);
            var parserFriendlyPath = Path.Combine(parserConfigDir, "parser_friendly_settings.ini");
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
                
                // Check if any parser metadata has changed (comparing against effective overridden description)
                foreach (var parserSetting in parserSettings)
                {
                    var existingSetting = existingSettings.FirstOrDefault(s => s.Key == parserSetting.Key);
                    if (existingSetting != null)
                    {
                        var expectedDescription = parserSetting.UseModDescription
                            ? parserSetting.Description
                            : (_descriptionOverrideService.GetOverride(parserSetting.Key) ?? parserSetting.Description);
                        if (existingSetting.Description != expectedDescription ||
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
                if (currentValues.TryGetValue(setting.Key, out var newValue))
                {
                    // Normalize numeric values before comparison
                    var normalizedNew = setting.Type == "numeric" 
                        ? ConfigSetting.NormalizeNumericString(newValue, setting.Step) 
                        : newValue;
                    
                    if (setting.Value != normalizedNew)
                    {
                        setting.Value = normalizedNew;
                    
                        // Update performance cost using normalized value
                        if (_performanceCosts.TryGetValue(setting.Key, out var costs))
                        {
                            setting.PerformanceCost = costs.GetValueOrDefault(normalizedNew, "none");
                        }
                    }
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
                            // '!' prefix on options means this mod provides its own description — skip overrides
                            if (value.StartsWith("!"))
                                currentSetting.UseModDescription = true;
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
                        values[match.Groups[1].Value] = StripInlineComment(match.Groups[2].Value);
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
                // Resolve the config path in case it's a symlink
                var resolvedConfigPath = _pathService.ResolvePath(configPath);
                if (resolvedConfigPath == null)
                {
                    throw new Exception($"Could not resolve config path: {configPath}");
                }
                
                var lines = File.Exists(resolvedConfigPath) ? File.ReadAllLines(resolvedConfigPath).ToList() : new List<string>();
                var settingsDict = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
                foreach (var s in settings)
                {
                    if (!string.IsNullOrEmpty(s?.Key))
                        settingsDict[s.Key] = s.Value ?? string.Empty;
                }

                for (int i = 0; i < lines.Count; i++)
                {
                    var trimmed = lines[i].Trim();
                    var match = Regex.Match(trimmed, @"^(\w+)\s*=\s*(.*)$");
                    if (match.Success && settingsDict.TryGetValue(match.Groups[1].Value, out var updatedValue))
                    {
                        var key = match.Groups[1].Value;
                        var rawValue = match.Groups[2].Value;
                        // Preserve inline comment if present
                        var commentIdx = rawValue.IndexOf("; ", StringComparison.Ordinal);
                        var comment = commentIdx >= 0 ? rawValue.Substring(commentIdx) : "";
                        lines[i] = $"{key}={updatedValue}{comment}";
                        settingsDict.Remove(key);
                    }
                }

                foreach (var kvp in settingsDict)
                {
                    lines.Add($"{kvp.Key}={kvp.Value}");
                }

                AtomicFile.WriteAllLines(resolvedConfigPath, lines);
                
                var modifiedPath = Path.Combine(Path.GetDirectoryName(resolvedConfigPath), "config_modified");
                AtomicFile.WriteAllText(modifiedPath, string.Empty);
                
                return Task.CompletedTask;
            }
            catch (Exception ex)
            {
                System.Diagnostics.Debug.WriteLine($"Config save error: {ex.Message}");
                return Task.FromException(ex);
            }
        }
        
        public List<string> GetAvailablePresets(string configPath, Game game = null)
        {
            var presets = new List<string>();
            var configDir = GetPresetDirectory(configPath, game);
            
            // Resolve the config directory in case it's a symlink
            var resolvedConfigDir = _pathService.ResolvePath(configDir);
            if (resolvedConfigDir == null)
            {
                return presets;
            }
            
            if (Directory.Exists(resolvedConfigDir))
            {
                var presetFiles = Directory.GetFiles(resolvedConfigDir, "preset_*.ini");
                foreach (var file in presetFiles)
                {
                    var fileName = Path.GetFileNameWithoutExtension(file);
                    var presetName = fileName.Replace("preset_", "");
                    presets.Add(PresetNameAlias.ToDisplayName(presetName));
                }
            }
            
            return presets.Distinct(StringComparer.OrdinalIgnoreCase).ToList();
        }
        
        public bool ApplyPreset(string configPath, string presetName, List<ConfigSetting> currentSettings, Game game = null)
        {
            var presetValues = GetPresetValues(configPath, presetName, game);
            if (presetValues == null) return false;
            
            foreach (var kvp in presetValues)
            {
                var setting = currentSettings.FirstOrDefault(s => s.Key == kvp.Key);
                if (setting == null) continue;
                
                var presetValue = kvp.Value;
                
                // Normalize numeric values so "2.0" matches option "2", etc.
                if (setting.Type == "numeric")
                    presetValue = ConfigSetting.NormalizeNumericString(presetValue, setting.Step);
                
                if (setting.Options == null || setting.Options.Length == 0 || setting.Options.Contains(presetValue))
                    setting.Value = presetValue;
            }
            
            return true;
        }

        public Dictionary<string, string> GetPresetValues(string configPath, string presetName, Game game = null)
        {
            var configDir = GetPresetDirectory(configPath, game);
            var storageName = PresetNameAlias.ToStorageName(presetName);
            var presetPath = Path.Combine(configDir, $"preset_{storageName}.ini");
            if (!File.Exists(presetPath)) return null;

            var presetValues = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            foreach (var line in File.ReadAllLines(presetPath))
            {
                var trimmed = line.Trim();
                if (string.IsNullOrEmpty(trimmed) || trimmed.StartsWith(";")) continue;

                var match = Regex.Match(trimmed, @"^(\w+)=(.+)$");
                if (match.Success)
                    presetValues[match.Groups[1].Value] = StripInlineComment(match.Groups[2].Value);
            }

            return presetValues;
        }

        public string GetPresetDescription(string configPath, string presetName, Game game = null)
        {
            try
            {
                var configDir = GetPresetDirectory(configPath, game);
                var storageName = PresetNameAlias.ToStorageName(presetName);
                var presetPath = Path.Combine(configDir, $"preset_{storageName}.ini");
                if (!File.Exists(presetPath)) return string.Empty;

                const string prefix = ";description=";
                var descriptionLine = File.ReadLines(presetPath).FirstOrDefault(line =>
                    line.StartsWith(prefix, StringComparison.OrdinalIgnoreCase));
                return descriptionLine == null ? string.Empty : descriptionLine.Substring(prefix.Length).Trim();
            }
            catch
            {
                return string.Empty;
            }
        }

        public bool IsCustomPreset(string configPath, string presetName, Game game = null)
        {
            try
            {
                var configDir = GetPresetDirectory(configPath, game);
                var storageName = PresetNameAlias.ToStorageName(presetName);
                var presetPath = Path.Combine(configDir, $"preset_{storageName}.ini");
                if (!File.Exists(presetPath)) return false;
                var firstLine = File.ReadLines(presetPath).FirstOrDefault();
                return firstLine == ";custom_preset";
            }
            catch
            {
                return false;
            }
        }

        public bool DeletePreset(string configPath, string presetName, Game game = null)
        {
            try
            {
                if (!IsCustomPreset(configPath, presetName, game)) return false;
                var configDir = GetPresetDirectory(configPath, game);
                var storageName = PresetNameAlias.ToStorageName(presetName);
                var presetPath = Path.Combine(configDir, $"preset_{storageName}.ini");
                File.Delete(presetPath);
                return true;
            }
            catch
            {
                return false;
            }
        }

        public List<Keybind> LoadKeybinds(string configPath)
        {
            var keybinds = new List<Keybind>();
            var configDir = Path.GetDirectoryName(configPath);
            var keybindsPath = Path.Combine(configDir, "keybinds.ini");
            
            if (!File.Exists(keybindsPath))
            {
                return GetDefaultKeybinds();
            }

            try
            {
                var lines = File.ReadAllLines(keybindsPath);
                string currentComment = "";
                
                foreach (var line in lines)
                {
                    var trimmed = line.Trim();
                    
                    if (trimmed.StartsWith(";"))
                    {
                        currentComment = trimmed.Substring(1).Trim();
                        continue;
                    }
                    
                    if (string.IsNullOrEmpty(trimmed) || trimmed.StartsWith("[")) 
                    {
                        currentComment = "";
                        continue;
                    }
                    
                    var parts = trimmed.Split('=', 2);
                    if (parts.Length == 2)
                    {
                        keybinds.Add(new Keybind
                        {
                            Action = parts[0].Trim(),
                            Key = parts[1].Trim(),
                            Description = currentComment
                        });
                        currentComment = "";
                    }
                }
            }
            catch { }
            
            return keybinds.Count > 0 ? keybinds : GetDefaultKeybinds();
        }

        public Task SaveKeybinds(string configPath, List<Keybind> keybinds)
        {
            try
            {
                var resolvedConfigPath = _pathService.ResolvePath(configPath) ?? configPath;
                var configDir = Path.GetDirectoryName(resolvedConfigPath);
                var keybindsPath = Path.Combine(configDir, "keybinds.ini");
                
                var lines = new List<string>
                {
                    "[GlobalKeybinds]"
                };
                
                foreach (var keybind in keybinds)
                {
                    if (!string.IsNullOrEmpty(keybind.Description))
                    {
                        lines.Add($"; {keybind.Description}");
                    }
                    lines.Add($"{keybind.Action}={keybind.Key}");
                    lines.Add("");
                }
                
                AtomicFile.WriteAllLines(keybindsPath, lines);
                return Task.CompletedTask;
            }
            catch (Exception ex)
            {
                System.Diagnostics.Debug.WriteLine($"Keybinds save error: {ex.Message}");
                return Task.FromException(ex);
            }
        }

        private List<Keybind> GetDefaultKeybinds()
        {
            return new List<Keybind>
            {
                new Keybind { Action = "ApplySettings", Key = "F12", Description = "Apply settings keybind" },
                new Keybind { Action = "DisableDynamicFPS", Key = "ALT+F12", Description = "Turn off dynamic FPS keybind" },
                new Keybind { Action = "ResetToGameDefaults", Key = "ALT+F2", Description = "Reset to game defaults keybind" }
            };
        }

        public bool ValidateKeybind(string keybind)
        {
            if (string.IsNullOrWhiteSpace(keybind)) return false;
            
            var validModifiers = new[] { "ALT", "CTRL", "CONTROL", "SHIFT" };
            var parts = keybind.Split('+');
            
            if (parts.Length > 2) return false;
            if (parts.Length == 2 && !validModifiers.Contains(parts[0].ToUpper())) return false;
            
            var key = parts.Length == 2 ? parts[1] : parts[0];
            return !string.IsNullOrWhiteSpace(key);
        }

        private string GetParserConfigDirectory(string configPath, Game game)
        {
            // Check if this is a legacy path (beside the executable: in a Binaries/Win* folder, or the game's executable_directory)
            if (!configPath.Contains("ue4ss", StringComparison.OrdinalIgnoreCase) &&
                (configPath.Contains("binaries", StringComparison.OrdinalIgnoreCase) || GamePathService.HasExecutableDirectory(game)))
            {
                // Legacy path - find UE4SS location
                if (game != null)
                {
                    var ue4ssPath = GamePathService.GetUE4SSPath(game, _pathService);
                    if (ue4ssPath != null)
                    {
                        var parserDir = Path.Combine(ue4ssPath, "Mods", "UltraPlusExtensions", "scripts", "config");
                        // Resolve the parser directory in case it's a symlink
                        return _pathService.ResolvePath(parserDir) ?? parserDir;
                    }
                }
            }
            var configDir = Path.GetDirectoryName(configPath);
            // Resolve the config directory in case it's a symlink
            return _pathService.ResolvePath(configDir) ?? configDir;
        }

        private string GetPresetDirectory(string configPath, Game game)
        {
            // Presets are always in UE4SS location, never in legacy location
            if (game != null)
            {
                var ue4ssPath = GamePathService.GetUE4SSPath(game, _pathService);
                if (ue4ssPath != null)
                {
                    var presetDir = Path.Combine(ue4ssPath, "Mods", "UltraPlusExtensions", "scripts", "config");
                    // Resolve the preset directory in case it's a symlink
                    return _pathService.ResolvePath(presetDir) ?? presetDir;
                }
            }
            var configDir = Path.GetDirectoryName(configPath);
            // Resolve the config directory in case it's a symlink
            return _pathService.ResolvePath(configDir) ?? configDir;
        }

        private string GetLegacyConfigPath(Game game)
        {
            if (game == null) return null;
            
            try
            {
                var winFolder = GamePathService.FindWinFolder(game, _pathService);
                if (winFolder != null)
                {
                    var legacyPath = Path.Combine(winFolder, "UltraPlusConfig.ini");
                    // Resolve the legacy path in case it's a symlink
                    var resolvedPath = _pathService.ResolvePath(legacyPath);
                    if (resolvedPath != null && File.Exists(resolvedPath)) return resolvedPath;
                }
            }
            catch { }
            return null;
        }

        public void UpdatePerformanceCost(ConfigSetting setting)
        {
            if (setting == null) return;
            
            if (_performanceCosts.TryGetValue(setting.Key, out var costs))
            {
                setting.PerformanceCost = costs.GetValueOrDefault(setting.Value, "none");
            }
        }

        public Dictionary<string, Dictionary<string, string>> GetPerformanceCosts()
        {
            return _performanceCosts;
        }

        /// <summary>
        /// Reloads description overrides from the local cache or embedded resource.
        /// Call this after downloading updated description overrides to apply the new values.
        /// </summary>
        public void ReloadDescriptionOverrides()
        {
            _descriptionOverrideService.Reload();
        }

        /// <summary>
        /// Reloads setting name overrides and applies them to settings already in memory.
        /// </summary>
        public void ReloadSettingNameOverrides()
        {
            _settingNameOverrideService.Reload();
        }

        public void ApplySettingNameOverrides(IEnumerable<ConfigSetting> settings)
        {
            if (settings == null) return;
            foreach (var setting in settings)
            {
                setting.FriendlyName = _settingNameOverrideService.GetDisplayName(setting.Key);
            }
        }

        /// <summary>
        /// Reloads UI categories from the local cache or embedded resource.
        /// Call this after downloading updated UI categories to apply the new values.
        /// </summary>
        public void ReloadCategories()
        {
            _categoryService.Reload();
        }

        /// <summary>
        /// Categorizes settings using the internal ConfigCategoryService instance.
        /// Use this instead of creating a new ConfigCategoryService to ensure
        /// reloaded/cached categories are used consistently.
        /// </summary>
        public List<ConfigCategory> CategorizeSettings(List<ConfigSetting> settings)
        {
            return _categoryService.CategorizeSettings(settings);
        }

    }
}