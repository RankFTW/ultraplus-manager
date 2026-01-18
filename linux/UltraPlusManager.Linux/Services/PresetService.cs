using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using UltraPlusManager.Linux.Models;

namespace UltraPlusManager.Linux.Services;

/// <summary>
/// Service for managing configuration presets.
/// Presets are INI files with naming convention preset_*.ini.
/// Custom presets are marked with ;custom_preset as the first line.
/// </summary>
public class PresetService : IPresetService
{
    private const string PresetPrefix = "preset_";
    private const string PresetExtension = ".ini";
    private const string CustomPresetMarker = ";custom_preset";

    /// <inheritdoc/>
    public List<string> GetAvailablePresets(string configDir)
    {
        var presets = new List<string>();

        if (string.IsNullOrEmpty(configDir) || !Directory.Exists(configDir))
            return presets;

        try
        {
            var presetFiles = Directory.GetFiles(configDir, $"{PresetPrefix}*{PresetExtension}");
            foreach (var file in presetFiles)
            {
                var fileName = Path.GetFileNameWithoutExtension(file);
                var presetName = fileName.Substring(PresetPrefix.Length);
                presets.Add(presetName);
            }
        }
        catch (Exception ex)
        {
            Console.WriteLine($"Error getting presets: {ex.Message}");
        }

        return presets;
    }

    /// <inheritdoc/>
    public bool ApplyPreset(string configDir, string presetName, List<ConfigSetting> currentSettings)
    {
        if (string.IsNullOrEmpty(configDir) || string.IsNullOrEmpty(presetName) || currentSettings == null)
            return false;

        var presetPath = GetPresetPath(configDir, presetName);
        if (!File.Exists(presetPath))
            return false;

        try
        {
            var presetValues = IniParser.ParseFile(presetPath);

            foreach (var kvp in presetValues)
            {
                var setting = currentSettings.FirstOrDefault(s => s.Key == kvp.Key);
                if (setting != null)
                {
                    // Validate against options if present
                    if (setting.Options == null || setting.Options.Length == 0 || setting.Options.Contains(kvp.Value))
                    {
                        setting.Value = kvp.Value;
                    }
                }
            }

            return true;
        }
        catch (Exception ex)
        {
            Console.WriteLine($"Error applying preset: {ex.Message}");
            return false;
        }
    }

    /// <inheritdoc/>
    public async Task<bool> SavePresetAsync(string configDir, string presetName, List<ConfigSetting> settings)
    {
        if (string.IsNullOrEmpty(configDir) || string.IsNullOrEmpty(presetName) || settings == null)
            return false;

        try
        {
            // Ensure directory exists
            if (!Directory.Exists(configDir))
                Directory.CreateDirectory(configDir);

            var presetPath = GetPresetPath(configDir, presetName);

            // Build content with custom preset marker
            var lines = new List<string> { CustomPresetMarker };
            
            foreach (var setting in settings)
            {
                lines.Add($"{setting.Key}={setting.Value}");
            }

            await File.WriteAllLinesAsync(presetPath, lines);
            return true;
        }
        catch (Exception ex)
        {
            Console.WriteLine($"Error saving preset: {ex.Message}");
            return false;
        }
    }

    /// <inheritdoc/>
    public bool DeletePreset(string configDir, string presetName)
    {
        if (string.IsNullOrEmpty(configDir) || string.IsNullOrEmpty(presetName))
            return false;

        // Only allow deleting custom presets
        if (!IsCustomPreset(configDir, presetName))
            return false;

        try
        {
            var presetPath = GetPresetPath(configDir, presetName);
            if (File.Exists(presetPath))
            {
                File.Delete(presetPath);
                return true;
            }
            return false;
        }
        catch (Exception ex)
        {
            Console.WriteLine($"Error deleting preset: {ex.Message}");
            return false;
        }
    }

    /// <inheritdoc/>
    public bool IsCustomPreset(string configDir, string presetName)
    {
        if (string.IsNullOrEmpty(configDir) || string.IsNullOrEmpty(presetName))
            return false;

        var presetPath = GetPresetPath(configDir, presetName);
        if (!File.Exists(presetPath))
            return false;

        try
        {
            using var reader = new StreamReader(presetPath);
            var firstLine = reader.ReadLine();
            return firstLine == CustomPresetMarker;
        }
        catch
        {
            return false;
        }
    }

    /// <summary>
    /// Gets the full path for a preset file.
    /// </summary>
    private static string GetPresetPath(string configDir, string presetName)
    {
        return Path.Combine(configDir, $"{PresetPrefix}{presetName}{PresetExtension}");
    }
}
