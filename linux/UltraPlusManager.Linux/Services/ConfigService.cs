using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using UltraPlusManager.Linux.Models;

namespace UltraPlusManager.Linux.Services;

/// <summary>
/// Service for managing game configuration files.
/// Handles loading, saving, and updating INI-format config files.
/// </summary>
public class ConfigService : IConfigService
{
    private readonly IPathService _pathService;
    private readonly ISettingNameOverrideService _nameOverrideService;
    private readonly IDescriptionOverrideService _descriptionOverrideService;

    public ConfigService(IPathService pathService)
        : this(pathService, new SettingNameOverrideService(pathService), new DescriptionOverrideService(pathService))
    {
    }

    public ConfigService(
        IPathService pathService,
        ISettingNameOverrideService nameOverrideService,
        IDescriptionOverrideService descriptionOverrideService)
    {
        _pathService = pathService;
        _nameOverrideService = nameOverrideService;
        _descriptionOverrideService = descriptionOverrideService;
    }

    /// <inheritdoc/>
    public List<ConfigSetting> LoadConfig(string configPath)
    {
        var settings = new List<ConfigSetting>();

        if (string.IsNullOrEmpty(configPath) || !File.Exists(configPath))
            return settings;

        try
        {
            // Load current values from config file
            var currentValues = IniParser.ParseFile(configPath);

            // Load parser-friendly settings if available (contains metadata)
            var configDir = Path.GetDirectoryName(configPath) ?? "";
            var parserFriendlyPath = Path.Combine(configDir, "parser_friendly_settings.ini");
            var parserSettings = LoadParserFriendlySettings(parserFriendlyPath);

            // Load default values if available
            var defaultPath = configPath.Replace(".ini", ".default");
            var defaultValues = File.Exists(defaultPath) 
                ? IniParser.ParseFile(defaultPath) 
                : new Dictionary<string, string>();

            if (parserSettings.Count > 0)
            {
                // Use parser settings as template, fill in current values
                foreach (var parserSetting in parserSettings)
                {
                    var setting = new ConfigSetting
                    {
                        Key = parserSetting.Key,
                        FriendlyName = _nameOverrideService.GetDisplayName(parserSetting.Key),
                        Description = _descriptionOverrideService.GetOverride(parserSetting.Key) ?? parserSetting.Description,
                        DefaultValue = parserSetting.DefaultValue ?? defaultValues.GetValueOrDefault(parserSetting.Key, ""),
                        Category = parserSetting.Category,
                        // Set numeric properties first
                        Min = parserSetting.Min,
                        Max = parserSetting.Max,
                        Step = parserSetting.Step,
                        Type = parserSetting.Type,
                        // Set options after type/min/max/step (only if explicitly provided)
                        Options = parserSetting.Options,
                        // Set value last
                        Value = currentValues.GetValueOrDefault(parserSetting.Key, parserSetting.DefaultValue ?? "")
                    };
                    // Ensure numeric options are populated if needed
                    setting.EnsureOptionsPopulated();
                    settings.Add(setting);
                }
            }
            else
            {
                // No parser settings, create basic settings from current values
                foreach (var kvp in currentValues)
                {
                    settings.Add(new ConfigSetting
                    {
                        Key = kvp.Key,
                        FriendlyName = _nameOverrideService.GetDisplayName(kvp.Key),
                        Description = _descriptionOverrideService.GetOverride(kvp.Key),
                        Value = kvp.Value,
                        DefaultValue = defaultValues.GetValueOrDefault(kvp.Key, "")
                    });
                }
            }
        }
        catch (Exception ex)
        {
            Console.WriteLine($"Error loading config: {ex.Message}");
        }

        return settings;
    }

    /// <inheritdoc/>
    public async Task SaveConfigAsync(string configPath, List<ConfigSetting> settings)
    {
        if (string.IsNullOrEmpty(configPath))
            throw new ArgumentException("Config path cannot be empty", nameof(configPath));

        try
        {
            // Read existing content to preserve comments and order
            var existingContent = File.Exists(configPath) 
                ? await File.ReadAllTextAsync(configPath) 
                : "";

            // Build updates dictionary
            var updates = settings.ToDictionary(s => s.Key, s => s.Value);

            // Update content preserving structure
            var newContent = IniParser.UpdateContent(existingContent, updates);

            // Ensure directory exists
            var dir = Path.GetDirectoryName(configPath);
            if (!string.IsNullOrEmpty(dir) && !Directory.Exists(dir))
                Directory.CreateDirectory(dir);

            await File.WriteAllTextAsync(configPath, newContent);

            // Create marker file to indicate config was modified
            var markerPath = Path.Combine(Path.GetDirectoryName(configPath) ?? "", "config_modified");
            await File.WriteAllTextAsync(markerPath, "");
        }
        catch (Exception ex)
        {
            Console.WriteLine($"Error saving config: {ex.Message}");
            throw;
        }
    }

    /// <inheritdoc/>
    public bool UpdateSettingValue(List<ConfigSetting> settings, string key, string value)
    {
        var setting = settings.FirstOrDefault(s => s.Key == key);
        if (setting == null)
            return false;

        // Validate value against options if present
        if (setting.Options != null && setting.Options.Length > 0)
        {
            if (!setting.Options.Contains(value))
                return false;
        }

        // Validate numeric range if present
        if (setting.Min.HasValue && setting.Max.HasValue)
        {
            if (double.TryParse(value, NumberStyles.Float, CultureInfo.InvariantCulture, out var numValue))
            {
                if (numValue < setting.Min.Value || numValue > setting.Max.Value)
                    return false;
            }
        }

        setting.Value = value;
        return true;
    }

    /// <inheritdoc/>
    public string? GetConfigPath(Game game)
    {
        if (game == null || string.IsNullOrEmpty(game.Path))
            return null;

        // Build paths based on game config structure (matching Windows GamePathService logic)
        var ueGamePath = game.Config?.ue_game_path ?? "";
        var contentPath = Path.Combine(game.Path, ueGamePath);
        var binariesPath = Path.Combine(contentPath, "Binaries");
        
        // Find Win folder (Win64, WinGDK, etc.)
        string? winFolder = UltraPlusModManager.Services.ExecutableDirectoryLayout.GetDirectory(
                game.Path, game.Config?.executable_directory)
            ?? (GenericGameService.UsesGenericMod(game)
                ? Path.GetDirectoryName(Path.Combine(game.Path, (game.Config?.exe_path ?? "").Replace('\\', Path.DirectorySeparatorChar))) : null);
        if (winFolder == null && Directory.Exists(binariesPath))
        {
            try
            {
                var winFolders = Directory.GetDirectories(binariesPath, "Win*");
                winFolder = winFolders.FirstOrDefault();
            }
            catch { }
        }

        var possiblePaths = new List<string>();
        
        // UE4SS location (preferred) - inside Win folder
        if (winFolder != null)
        {
            possiblePaths.Add(Path.Combine(winFolder, "ue4ss", "Mods", "UltraPlusExtensions", "scripts", "config", "UltraPlusConfig.ini"));
            // Legacy location next to executable
            possiblePaths.Add(Path.Combine(winFolder, "UltraPlusConfig.ini"));
        }
        
        // Also check directly in game path for simpler structures
        possiblePaths.Add(Path.Combine(game.Path, "ue4ss", "Mods", "UltraPlusExtensions", "scripts", "config", "UltraPlusConfig.ini"));
        possiblePaths.Add(Path.Combine(game.Path, "Binaries", "Win64", "ue4ss", "Mods", "UltraPlusExtensions", "scripts", "config", "UltraPlusConfig.ini"));
        possiblePaths.Add(Path.Combine(game.Path, "Binaries", "Win64", "UltraPlusConfig.ini"));

        foreach (var path in possiblePaths)
        {
            // Normalize path for Linux
            var normalizedPath = path.Replace('\\', '/');
            if (File.Exists(normalizedPath))
            {
                Console.WriteLine($"Found config at: {normalizedPath}");
                return normalizedPath;
            }
        }

        // Log what we searched for debugging
        Console.WriteLine($"No config found for {game.DisplayName}. Searched paths:");
        foreach (var path in possiblePaths)
        {
            Console.WriteLine($"  - {path.Replace('\\', '/')}");
        }

        return null;
    }

    /// <summary>
    /// Loads parser-friendly settings file which contains metadata about settings.
    /// </summary>
    private List<ConfigSetting> LoadParserFriendlySettings(string parserPath)
    {
        var settings = new List<ConfigSetting>();

        if (!File.Exists(parserPath))
            return settings;

        try
        {
            var lines = File.ReadAllLines(parserPath);
            ConfigSetting? currentSetting = null;

            foreach (var line in lines)
            {
                var trimmed = line.Trim();
                if (string.IsNullOrEmpty(trimmed))
                {
                    if (currentSetting != null && !string.IsNullOrEmpty(currentSetting.Key))
                    {
                        settings.Add(currentSetting);
                        currentSetting = null;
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

                if (currentSetting == null || currentSetting.Key != settingKey)
                {
                    if (currentSetting != null && !string.IsNullOrEmpty(currentSetting.Key))
                    {
                        settings.Add(currentSetting);
                    }
                    currentSetting = new ConfigSetting { Key = settingKey };
                }

                switch (property)
                {
                    case "Comment":
                        var semicolonIndex = value.IndexOf(';');
                        currentSetting.Description = semicolonIndex >= 0 
                            ? value.Substring(semicolonIndex + 1).Trim() 
                            : value;
                        break;
                    case "Type":
                        currentSetting.Type = value;
                        break;
                    case "Default":
                        currentSetting.DefaultValue = value;
                        break;
                    case "Category":
                        currentSetting.Category = value;
                        break;
                    case "Values":
                    case "UserSettings":
                        currentSetting.Options = value.Split(',');
                        break;
                    case "Min":
                        if (double.TryParse(value, NumberStyles.Float, CultureInfo.InvariantCulture, out var min))
                            currentSetting.Min = min;
                        break;
                    case "Max":
                        if (double.TryParse(value, NumberStyles.Float, CultureInfo.InvariantCulture, out var max))
                            currentSetting.Max = max;
                        break;
                    case "Step":
                        if (double.TryParse(value, NumberStyles.Float, CultureInfo.InvariantCulture, out var step))
                            currentSetting.Step = step;
                        break;
                }
            }

            // Don't forget the last setting
            if (currentSetting != null && !string.IsNullOrEmpty(currentSetting.Key))
            {
                settings.Add(currentSetting);
            }
        }
        catch (Exception ex)
        {
            Console.WriteLine($"Error loading parser-friendly settings: {ex.Message}");
        }

        return settings;
    }
}
