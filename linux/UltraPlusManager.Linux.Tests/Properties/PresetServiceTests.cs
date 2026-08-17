using FsCheck;
using FsCheck.Xunit;
using UltraPlusManager.Linux.Models;
using UltraPlusManager.Linux.Services;
using Xunit;

namespace UltraPlusManager.Linux.Tests.Properties;

/// <summary>
/// Property-based tests for PresetService.
/// Feature: avalonia-linux-port
/// </summary>
public class PresetServiceTests : IDisposable
{
    private readonly PresetService _presetService;
    private readonly string _testDir;

    public PresetServiceTests()
    {
        _presetService = new PresetService();
        _testDir = Path.Combine(Path.GetTempPath(), $"PresetTests_{Guid.NewGuid()}");
        Directory.CreateDirectory(_testDir);
    }

    public void Dispose()
    {
        if (Directory.Exists(_testDir))
        {
            Directory.Delete(_testDir, true);
        }
    }

    /// <summary>
    /// Property 11: Preset File Discovery
    /// For any directory containing N preset_*.ini files,
    /// GetAvailablePresets should return exactly N preset names.
    /// Validates: Requirements 5.1
    /// </summary>
    [Property(MaxTest = 50)]
    public bool GetAvailablePresets_ReturnsCorrectCount(PositiveInt presetCount)
    {
        // Limit to reasonable number
        var count = Math.Min(presetCount.Get, 10);
        
        // Create test directory with preset files
        var testSubDir = Path.Combine(_testDir, $"test_{Guid.NewGuid()}");
        Directory.CreateDirectory(testSubDir);

        try
        {
            // Create N preset files
            for (int i = 0; i < count; i++)
            {
                var presetPath = Path.Combine(testSubDir, $"preset_test{i}.ini");
                File.WriteAllText(presetPath, $"Key{i}=Value{i}");
            }

            // Get presets
            var presets = _presetService.GetAvailablePresets(testSubDir);

            return presets.Count == count;
        }
        finally
        {
            if (Directory.Exists(testSubDir))
                Directory.Delete(testSubDir, true);
        }
    }

    /// <summary>
    /// Property 14: Preset Deletion Permission
    /// Custom presets (marked with ;custom_preset) can be deleted.
    /// Built-in presets cannot be deleted.
    /// Validates: Requirements 5.5, 5.6
    /// </summary>
    [Fact]
    public void DeletePreset_CustomPreset_CanBeDeleted()
    {
        // Create a custom preset
        var presetPath = Path.Combine(_testDir, "preset_custom.ini");
        File.WriteAllLines(presetPath, new[] { ";custom_preset", "Key=Value" });

        var result = _presetService.DeletePreset(_testDir, "custom");

        Assert.True(result);
        Assert.False(File.Exists(presetPath));
    }

    /// <summary>
    /// Built-in presets cannot be deleted.
    /// </summary>
    [Fact]
    public void DeletePreset_BuiltInPreset_CannotBeDeleted()
    {
        // Create a built-in preset (no custom marker)
        var presetPath = Path.Combine(_testDir, "preset_builtin.ini");
        File.WriteAllText(presetPath, "Key=Value");

        var result = _presetService.DeletePreset(_testDir, "builtin");

        Assert.False(result);
        Assert.True(File.Exists(presetPath)); // File should still exist
    }

    /// <summary>
    /// GetAvailablePresets returns empty list for non-existent directory.
    /// </summary>
    [Fact]
    public void GetAvailablePresets_NonExistentDir_ReturnsEmptyList()
    {
        var presets = _presetService.GetAvailablePresets("/nonexistent/path");

        Assert.Empty(presets);
    }

    /// <summary>
    /// GetAvailablePresets returns empty list for null directory.
    /// </summary>
    [Fact]
    public void GetAvailablePresets_NullDir_ReturnsEmptyList()
    {
        var presets = _presetService.GetAvailablePresets(null!);

        Assert.Empty(presets);
    }

    /// <summary>
    /// GetAvailablePresets ignores non-preset files.
    /// </summary>
    [Fact]
    public void GetAvailablePresets_IgnoresNonPresetFiles()
    {
        // Create preset and non-preset files
        File.WriteAllText(Path.Combine(_testDir, "preset_valid.ini"), "Key=Value");
        File.WriteAllText(Path.Combine(_testDir, "config.ini"), "Key=Value");
        File.WriteAllText(Path.Combine(_testDir, "preset_another.txt"), "Key=Value");

        var presets = _presetService.GetAvailablePresets(_testDir);

        Assert.Single(presets);
        Assert.Equal("valid", presets[0]);
    }

    /// <summary>
    /// ApplyPreset updates settings from preset file.
    /// </summary>
    [Fact]
    public void ApplyPreset_UpdatesSettings()
    {
        // Create preset file
        File.WriteAllLines(Path.Combine(_testDir, "preset_test.ini"), new[]
        {
            "Quality=High",
            "RenderScale=1.5"
        });

        var settings = new List<ConfigSetting>
        {
            new ConfigSetting { Key = "Quality", Value = "Low" },
            new ConfigSetting { Key = "RenderScale", Value = "1.0" }
        };

        var result = _presetService.ApplyPreset(_testDir, "test", settings);

        Assert.True(result);
        Assert.Equal("High", settings[0].Value);
        Assert.Equal("1.5", settings[1].Value);
    }

    /// <summary>
    /// ApplyPreset respects option constraints.
    /// </summary>
    [Fact]
    public void ApplyPreset_RespectsOptionConstraints()
    {
        // Create preset with invalid option value
        File.WriteAllLines(Path.Combine(_testDir, "preset_test.ini"), new[]
        {
            "Quality=Invalid"
        });

        var settings = new List<ConfigSetting>
        {
            new ConfigSetting 
            { 
                Key = "Quality", 
                Value = "Low",
                Options = new[] { "Low", "Medium", "High" }
            }
        };

        var result = _presetService.ApplyPreset(_testDir, "test", settings);

        Assert.True(result); // Apply succeeds
        Assert.Equal("Low", settings[0].Value); // But invalid value is not applied
    }

    /// <summary>
    /// ApplyPreset returns false for non-existent preset.
    /// </summary>
    [Fact]
    public void ApplyPreset_NonExistentPreset_ReturnsFalse()
    {
        var settings = new List<ConfigSetting>
        {
            new ConfigSetting { Key = "Quality", Value = "Low" }
        };

        var result = _presetService.ApplyPreset(_testDir, "nonexistent", settings);

        Assert.False(result);
    }

    /// <summary>
    /// SavePresetAsync creates preset file with custom marker.
    /// </summary>
    [Fact]
    public async Task SavePresetAsync_CreatesFileWithMarker()
    {
        var settings = new List<ConfigSetting>
        {
            new ConfigSetting { Key = "Quality", Value = "High" },
            new ConfigSetting { Key = "RenderScale", Value = "1.5" }
        };

        var result = await _presetService.SavePresetAsync(_testDir, "mypreset", settings);

        Assert.True(result);
        
        var presetPath = Path.Combine(_testDir, "preset_mypreset.ini");
        Assert.True(File.Exists(presetPath));
        
        var lines = File.ReadAllLines(presetPath);
        Assert.Equal(";custom_preset", lines[0]);
        Assert.Contains("Quality=High", lines);
        Assert.Contains("RenderScale=1.5", lines);
    }

    /// <summary>
    /// IsCustomPreset returns true for custom presets.
    /// </summary>
    [Fact]
    public void IsCustomPreset_CustomPreset_ReturnsTrue()
    {
        File.WriteAllLines(Path.Combine(_testDir, "preset_custom.ini"), new[]
        {
            ";custom_preset",
            "Key=Value"
        });

        var result = _presetService.IsCustomPreset(_testDir, "custom");

        Assert.True(result);
    }

    /// <summary>
    /// IsCustomPreset returns false for built-in presets.
    /// </summary>
    [Fact]
    public void IsCustomPreset_BuiltInPreset_ReturnsFalse()
    {
        File.WriteAllText(Path.Combine(_testDir, "preset_builtin.ini"), "Key=Value");

        var result = _presetService.IsCustomPreset(_testDir, "builtin");

        Assert.False(result);
    }

    /// <summary>
    /// IsCustomPreset returns false for non-existent preset.
    /// </summary>
    [Fact]
    public void IsCustomPreset_NonExistent_ReturnsFalse()
    {
        var result = _presetService.IsCustomPreset(_testDir, "nonexistent");

        Assert.False(result);
    }
}
