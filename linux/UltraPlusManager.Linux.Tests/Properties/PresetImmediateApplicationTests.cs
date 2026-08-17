using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using FsCheck;
using FsCheck.Xunit;
using UltraPlusManager.Linux.Models;
using UltraPlusManager.Linux.Services;
using Xunit;

namespace UltraPlusManager.Linux.Tests.Properties;

/// <summary>
/// Property-based tests for preset immediate application.
/// Feature: avalonia-linux-port
/// Property 23: Preset Immediate Application
/// **Validates: Requirements 12.3**
/// </summary>
public class PresetImmediateApplicationTests : IDisposable
{
    private readonly string _testDir;
    private readonly PresetService _presetService;

    public PresetImmediateApplicationTests()
    {
        _testDir = Path.Combine(Path.GetTempPath(), $"PresetImmediateTests_{Guid.NewGuid()}");
        Directory.CreateDirectory(_testDir);
        _presetService = new PresetService();
    }

    public void Dispose()
    {
        if (Directory.Exists(_testDir))
        {
            Directory.Delete(_testDir, true);
        }
    }

    #region Property 23: Preset Immediate Application

    /// <summary>
    /// Property 23: Preset Immediate Application
    /// For any preset selection, all matching config settings should be updated immediately
    /// without requiring a separate apply action.
    /// **Validates: Requirements 12.3**
    /// 
    /// This property test validates that:
    /// 1. When a preset is applied, all matching settings are updated immediately
    /// 2. The settings reflect the preset values without any additional action
    /// </summary>
    [Property(MaxTest = 50)]
    public bool PresetApplication_UpdatesAllMatchingSettings_Immediately(PositiveInt settingCount)
    {
        // Limit to reasonable number
        var count = Math.Min(settingCount.Get, 10);
        if (count < 1) count = 1;

        // Create test directory for this run
        var testSubDir = Path.Combine(_testDir, $"test_{Guid.NewGuid()}");
        Directory.CreateDirectory(testSubDir);

        try
        {
            // Create preset file with N settings
            var presetLines = new List<string>();
            var expectedValues = new Dictionary<string, string>();
            
            for (int i = 0; i < count; i++)
            {
                var key = $"Setting{i}";
                var value = $"PresetValue{i}";
                presetLines.Add($"{key}={value}");
                expectedValues[key] = value;
            }

            var presetPath = Path.Combine(testSubDir, "preset_test.ini");
            File.WriteAllLines(presetPath, presetLines);

            // Create config settings with different initial values
            var settings = new List<ConfigSetting>();
            for (int i = 0; i < count; i++)
            {
                settings.Add(new ConfigSetting
                {
                    Key = $"Setting{i}",
                    Value = $"InitialValue{i}"
                });
            }

            // Apply preset - this should update settings immediately
            var result = _presetService.ApplyPreset(testSubDir, "test", settings);

            // Property: All settings should be updated immediately
            if (!result) return false;

            // Verify all settings were updated to preset values
            foreach (var setting in settings)
            {
                if (expectedValues.TryGetValue(setting.Key, out var expectedValue))
                {
                    if (setting.Value != expectedValue)
                        return false;
                }
            }

            return true;
        }
        finally
        {
            if (Directory.Exists(testSubDir))
                Directory.Delete(testSubDir, true);
        }
    }

    /// <summary>
    /// Property 23: Preset Immediate Application - Settings update triggers PropertyChanged
    /// For any preset application, each updated setting should raise PropertyChanged event.
    /// **Validates: Requirements 12.3**
    /// </summary>
    [Property(MaxTest = 50)]
    public bool PresetApplication_TriggersPropertyChanged_ForEachUpdatedSetting(PositiveInt settingCount)
    {
        // Limit to reasonable number
        var count = Math.Min(settingCount.Get, 10);
        if (count < 1) count = 1;

        var testSubDir = Path.Combine(_testDir, $"test_{Guid.NewGuid()}");
        Directory.CreateDirectory(testSubDir);

        try
        {
            // Create preset file
            var presetLines = new List<string>();
            for (int i = 0; i < count; i++)
            {
                presetLines.Add($"Setting{i}=NewValue{i}");
            }

            var presetPath = Path.Combine(testSubDir, "preset_test.ini");
            File.WriteAllLines(presetPath, presetLines);

            // Create settings and track PropertyChanged events
            var settings = new List<ConfigSetting>();
            var changedProperties = new List<string>();

            for (int i = 0; i < count; i++)
            {
                var setting = new ConfigSetting
                {
                    Key = $"Setting{i}",
                    Value = $"OldValue{i}"
                };
                
                setting.PropertyChanged += (sender, args) =>
                {
                    if (args.PropertyName == nameof(ConfigSetting.Value))
                    {
                        var s = sender as ConfigSetting;
                        if (s != null)
                            changedProperties.Add(s.Key);
                    }
                };
                
                settings.Add(setting);
            }

            // Apply preset
            _presetService.ApplyPreset(testSubDir, "test", settings);

            // Property: PropertyChanged should be raised for each setting that was updated
            return changedProperties.Count == count;
        }
        finally
        {
            if (Directory.Exists(testSubDir))
                Directory.Delete(testSubDir, true);
        }
    }

    /// <summary>
    /// Property 23: Preset Immediate Application - Auto-save triggered after preset
    /// For any preset application, auto-save should be triggered for the updated settings.
    /// **Validates: Requirements 12.3**
    /// </summary>
    [Fact]
    public void PresetApplication_TriggersAutoSave_AfterSettingsUpdate()
    {
        var testSubDir = Path.Combine(_testDir, $"test_{Guid.NewGuid()}");
        Directory.CreateDirectory(testSubDir);

        try
        {
            // Create preset file
            File.WriteAllLines(Path.Combine(testSubDir, "preset_test.ini"), new[]
            {
                "Quality=Ultra",
                "RenderScale=2.0"
            });

            // Track auto-save calls
            var saveScheduled = false;
            var savedPath = string.Empty;
            var savedSettings = new List<ConfigSetting>();

            var mockConfigService = new MockConfigService((path, settings) =>
            {
                saveScheduled = true;
                savedPath = path;
                savedSettings = settings.ToList();
            });

            using var autoSaveService = new AutoSaveService(mockConfigService);

            // Create settings
            var settings = new List<ConfigSetting>
            {
                new ConfigSetting { Key = "Quality", Value = "Low" },
                new ConfigSetting { Key = "RenderScale", Value = "1.0" }
            };

            // Subscribe to PropertyChanged to trigger auto-save (simulating ViewModel behavior)
            var configPath = Path.Combine(testSubDir, "config.ini");
            foreach (var setting in settings)
            {
                setting.PropertyChanged += (sender, args) =>
                {
                    if (args.PropertyName == nameof(ConfigSetting.Value))
                    {
                        autoSaveService.ScheduleSave(configPath, settings);
                    }
                };
            }

            // Apply preset - this should trigger PropertyChanged which triggers auto-save
            _presetService.ApplyPreset(testSubDir, "test", settings);

            // Wait for debounce
            Thread.Sleep(AutoSaveService.DebounceDelayMs + 200);

            // Property: Auto-save should have been triggered
            Assert.True(saveScheduled, "Auto-save should be triggered after preset application");
            Assert.Equal(configPath, savedPath);
            Assert.Equal(2, savedSettings.Count);
            Assert.Equal("Ultra", savedSettings.First(s => s.Key == "Quality").Value);
            Assert.Equal("2.0", savedSettings.First(s => s.Key == "RenderScale").Value);
        }
        finally
        {
            if (Directory.Exists(testSubDir))
                Directory.Delete(testSubDir, true);
        }
    }

    /// <summary>
    /// Property 23: Preset Immediate Application - No separate apply action required
    /// Verifies that preset values are applied directly without needing a separate action.
    /// **Validates: Requirements 12.3**
    /// </summary>
    [Fact]
    public void PresetApplication_NoSeparateApplyAction_Required()
    {
        var testSubDir = Path.Combine(_testDir, $"test_{Guid.NewGuid()}");
        Directory.CreateDirectory(testSubDir);

        try
        {
            // Create preset file
            File.WriteAllLines(Path.Combine(testSubDir, "preset_test.ini"), new[]
            {
                "Setting1=PresetValue1",
                "Setting2=PresetValue2",
                "Setting3=PresetValue3"
            });

            var settings = new List<ConfigSetting>
            {
                new ConfigSetting { Key = "Setting1", Value = "Initial1" },
                new ConfigSetting { Key = "Setting2", Value = "Initial2" },
                new ConfigSetting { Key = "Setting3", Value = "Initial3" }
            };

            // Single call to ApplyPreset should update all settings
            var result = _presetService.ApplyPreset(testSubDir, "test", settings);

            // Property: All settings should be updated immediately with single call
            Assert.True(result);
            Assert.Equal("PresetValue1", settings[0].Value);
            Assert.Equal("PresetValue2", settings[1].Value);
            Assert.Equal("PresetValue3", settings[2].Value);
        }
        finally
        {
            if (Directory.Exists(testSubDir))
                Directory.Delete(testSubDir, true);
        }
    }

    /// <summary>
    /// Property 23: Preset Immediate Application - Partial match updates only matching settings
    /// When preset contains subset of settings, only matching settings are updated.
    /// **Validates: Requirements 12.3**
    /// </summary>
    [Property(MaxTest = 50)]
    public bool PresetApplication_PartialMatch_UpdatesOnlyMatchingSettings(PositiveInt totalCount, PositiveInt presetCount)
    {
        var total = Math.Min(totalCount.Get, 10);
        var preset = Math.Min(presetCount.Get, total);
        if (total < 1) total = 1;
        if (preset < 1) preset = 1;

        var testSubDir = Path.Combine(_testDir, $"test_{Guid.NewGuid()}");
        Directory.CreateDirectory(testSubDir);

        try
        {
            // Create preset with only some settings
            var presetLines = new List<string>();
            for (int i = 0; i < preset; i++)
            {
                presetLines.Add($"Setting{i}=PresetValue{i}");
            }

            File.WriteAllLines(Path.Combine(testSubDir, "preset_test.ini"), presetLines);

            // Create all settings
            var settings = new List<ConfigSetting>();
            for (int i = 0; i < total; i++)
            {
                settings.Add(new ConfigSetting
                {
                    Key = $"Setting{i}",
                    Value = $"Initial{i}"
                });
            }

            // Apply preset
            _presetService.ApplyPreset(testSubDir, "test", settings);

            // Property: Only matching settings should be updated
            for (int i = 0; i < total; i++)
            {
                if (i < preset)
                {
                    // Should be updated to preset value
                    if (settings[i].Value != $"PresetValue{i}")
                        return false;
                }
                else
                {
                    // Should remain unchanged
                    if (settings[i].Value != $"Initial{i}")
                        return false;
                }
            }

            return true;
        }
        finally
        {
            if (Directory.Exists(testSubDir))
                Directory.Delete(testSubDir, true);
        }
    }

    #endregion

    #region Unit Tests for Preset Immediate Application

    /// <summary>
    /// Preset application updates settings synchronously (no async wait needed).
    /// </summary>
    [Fact]
    public void PresetApplication_IsSynchronous_NoAsyncWaitNeeded()
    {
        var testSubDir = Path.Combine(_testDir, $"test_{Guid.NewGuid()}");
        Directory.CreateDirectory(testSubDir);

        try
        {
            File.WriteAllLines(Path.Combine(testSubDir, "preset_test.ini"), new[]
            {
                "Quality=High"
            });

            var settings = new List<ConfigSetting>
            {
                new ConfigSetting { Key = "Quality", Value = "Low" }
            };

            // Apply preset
            _presetService.ApplyPreset(testSubDir, "test", settings);

            // Value should be updated immediately (synchronously)
            Assert.Equal("High", settings[0].Value);
        }
        finally
        {
            if (Directory.Exists(testSubDir))
                Directory.Delete(testSubDir, true);
        }
    }

    /// <summary>
    /// Preset application respects option constraints.
    /// </summary>
    [Fact]
    public void PresetApplication_RespectsOptionConstraints_DoesNotApplyInvalidValues()
    {
        var testSubDir = Path.Combine(_testDir, $"test_{Guid.NewGuid()}");
        Directory.CreateDirectory(testSubDir);

        try
        {
            // Preset with invalid option value
            File.WriteAllLines(Path.Combine(testSubDir, "preset_test.ini"), new[]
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

            _presetService.ApplyPreset(testSubDir, "test", settings);

            // Invalid value should not be applied
            Assert.Equal("Low", settings[0].Value);
        }
        finally
        {
            if (Directory.Exists(testSubDir))
                Directory.Delete(testSubDir, true);
        }
    }

    /// <summary>
    /// Preset application with empty options array allows any value.
    /// </summary>
    [Fact]
    public void PresetApplication_EmptyOptionsArray_AllowsAnyValue()
    {
        var testSubDir = Path.Combine(_testDir, $"test_{Guid.NewGuid()}");
        Directory.CreateDirectory(testSubDir);

        try
        {
            File.WriteAllLines(Path.Combine(testSubDir, "preset_test.ini"), new[]
            {
                "CustomValue=AnyValue123"
            });

            var settings = new List<ConfigSetting>
            {
                new ConfigSetting 
                { 
                    Key = "CustomValue", 
                    Value = "Original",
                    Options = Array.Empty<string>()
                }
            };

            _presetService.ApplyPreset(testSubDir, "test", settings);

            // Any value should be allowed when options is empty
            Assert.Equal("AnyValue123", settings[0].Value);
        }
        finally
        {
            if (Directory.Exists(testSubDir))
                Directory.Delete(testSubDir, true);
        }
    }

    /// <summary>
    /// Multiple preset applications in sequence update settings correctly.
    /// </summary>
    [Fact]
    public void PresetApplication_MultipleSequentialApplications_UpdatesCorrectly()
    {
        var testSubDir = Path.Combine(_testDir, $"test_{Guid.NewGuid()}");
        Directory.CreateDirectory(testSubDir);

        try
        {
            // Create two presets
            File.WriteAllLines(Path.Combine(testSubDir, "preset_low.ini"), new[]
            {
                "Quality=Low",
                "RenderScale=0.5"
            });

            File.WriteAllLines(Path.Combine(testSubDir, "preset_high.ini"), new[]
            {
                "Quality=High",
                "RenderScale=2.0"
            });

            var settings = new List<ConfigSetting>
            {
                new ConfigSetting { Key = "Quality", Value = "Medium" },
                new ConfigSetting { Key = "RenderScale", Value = "1.0" }
            };

            // Apply first preset
            _presetService.ApplyPreset(testSubDir, "low", settings);
            Assert.Equal("Low", settings[0].Value);
            Assert.Equal("0.5", settings[1].Value);

            // Apply second preset immediately
            _presetService.ApplyPreset(testSubDir, "high", settings);
            Assert.Equal("High", settings[0].Value);
            Assert.Equal("2.0", settings[1].Value);
        }
        finally
        {
            if (Directory.Exists(testSubDir))
                Directory.Delete(testSubDir, true);
        }
    }

    /// <summary>
    /// Preset application with auto-save integration triggers single save after debounce.
    /// </summary>
    [Fact]
    public void PresetApplication_WithAutoSave_TriggersSingleSaveAfterDebounce()
    {
        var testSubDir = Path.Combine(_testDir, $"test_{Guid.NewGuid()}");
        Directory.CreateDirectory(testSubDir);

        try
        {
            File.WriteAllLines(Path.Combine(testSubDir, "preset_test.ini"), new[]
            {
                "Setting1=Value1",
                "Setting2=Value2",
                "Setting3=Value3"
            });

            var saveCount = 0;
            var mockConfigService = new MockConfigService((path, settings) =>
            {
                Interlocked.Increment(ref saveCount);
            });

            using var autoSaveService = new AutoSaveService(mockConfigService);

            var settings = new List<ConfigSetting>
            {
                new ConfigSetting { Key = "Setting1", Value = "Old1" },
                new ConfigSetting { Key = "Setting2", Value = "Old2" },
                new ConfigSetting { Key = "Setting3", Value = "Old3" }
            };

            var configPath = Path.Combine(testSubDir, "config.ini");
            
            // Subscribe to PropertyChanged to trigger auto-save
            foreach (var setting in settings)
            {
                setting.PropertyChanged += (sender, args) =>
                {
                    if (args.PropertyName == nameof(ConfigSetting.Value))
                    {
                        autoSaveService.ScheduleSave(configPath, settings);
                    }
                };
            }

            // Apply preset - triggers 3 PropertyChanged events
            _presetService.ApplyPreset(testSubDir, "test", settings);

            // Wait for debounce
            Thread.Sleep(AutoSaveService.DebounceDelayMs + 200);

            // Property: Only one save should occur due to debounce
            Assert.Equal(1, saveCount);
        }
        finally
        {
            if (Directory.Exists(testSubDir))
                Directory.Delete(testSubDir, true);
        }
    }

    #endregion

    #region Mock Classes

    /// <summary>
    /// Mock ConfigService for testing auto-save integration.
    /// </summary>
    private class MockConfigService : IConfigService
    {
        private readonly Action<string, List<ConfigSetting>> _onSave;

        public MockConfigService(Action<string, List<ConfigSetting>> onSave)
        {
            _onSave = onSave;
        }

        public List<ConfigSetting> LoadConfig(string configPath) => new();

        public async Task SaveConfigAsync(string configPath, List<ConfigSetting> settings)
        {
            await Task.CompletedTask;
            _onSave(configPath, settings);
        }

        public bool UpdateSettingValue(List<ConfigSetting> settings, string key, string value) => true;

        public string? GetConfigPath(Game game) => null;
    }

    #endregion
}
