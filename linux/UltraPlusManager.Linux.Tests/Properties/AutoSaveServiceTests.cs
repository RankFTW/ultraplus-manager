using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using FsCheck;
using FsCheck.Xunit;
using UltraPlusManager.Linux.Models;
using UltraPlusManager.Linux.Services;
using Xunit;

namespace UltraPlusManager.Linux.Tests.Properties;

/// <summary>
/// Property-based tests for AutoSaveService debounce functionality.
/// Feature: avalonia-linux-port
/// </summary>
public class AutoSaveServiceTests : IDisposable
{
    private readonly List<string> _savedPaths = new();
    private readonly List<List<ConfigSetting>> _savedSettings = new();

    public void Dispose()
    {
        _savedPaths.Clear();
        _savedSettings.Clear();
    }

    /// <summary>
    /// Mock ConfigService that tracks save operations.
    /// </summary>
    private class MockConfigService : IConfigService
    {
        private readonly Action<string, List<ConfigSetting>> _onSave;
        private readonly int _saveDelayMs;

        public MockConfigService(Action<string, List<ConfigSetting>> onSave, int saveDelayMs = 0)
        {
            _onSave = onSave;
            _saveDelayMs = saveDelayMs;
        }

        public List<ConfigSetting> LoadConfig(string configPath) => new();

        public async Task SaveConfigAsync(string configPath, List<ConfigSetting> settings)
        {
            if (_saveDelayMs > 0)
            {
                await Task.Delay(_saveDelayMs);
            }
            _onSave(configPath, settings);
        }

        public bool UpdateSettingValue(List<ConfigSetting> settings, string key, string value) => true;

        public string? GetConfigPath(Game game) => null;
    }

    #region Property 22: Auto-Save Debounce

    /// <summary>
    /// Property 22: Auto-Save Debounce
    /// For any sequence of N config setting changes within the debounce period (500ms), 
    /// exactly one save operation should be triggered after the debounce delay.
    /// **Validates: Requirements 12.1**
    /// 
    /// Note: This property is validated through unit tests below to avoid long-running
    /// property tests with Thread.Sleep. The unit tests cover the same property with
    /// specific examples.
    /// </summary>
    [Fact]
    public void AutoSave_Property22_MultipleRapidChanges_ResultsInSingleSave()
    {
        // Test with various change counts to validate the property
        foreach (var count in new[] { 2, 5, 10 })
        {
            var saveCount = 0;
            var mockConfigService = new MockConfigService((path, settings) =>
            {
                Interlocked.Increment(ref saveCount);
            });

            using var autoSaveService = new AutoSaveService(mockConfigService);
            var configPath = "/test/config.ini";
            var settings = new List<ConfigSetting>
            {
                new ConfigSetting { Key = "TestKey", Value = "TestValue" }
            };

            // Schedule multiple saves rapidly (within debounce period)
            for (int i = 0; i < count; i++)
            {
                settings[0].Value = $"Value{i}";
                autoSaveService.ScheduleSave(configPath, settings);
            }

            // Wait for debounce period plus some buffer
            Thread.Sleep(AutoSaveService.DebounceDelayMs + 150);

            // Property: Exactly one save should have occurred
            Assert.Equal(1, saveCount);
        }
    }

    /// <summary>
    /// Property 22: Auto-Save Debounce - Save occurs after debounce delay.
    /// **Validates: Requirements 12.1**
    /// </summary>
    [Fact]
    public void AutoSave_Property22_SaveOccursAfterDebounceDelay()
    {
        var saveCompleted = false;
        var saveTime = DateTime.MinValue;

        var mockConfigService = new MockConfigService((path, settings) =>
        {
            saveTime = DateTime.UtcNow;
            saveCompleted = true;
        });

        using var autoSaveService = new AutoSaveService(mockConfigService);
        var settings = new List<ConfigSetting>
        {
            new ConfigSetting { Key = "TestKey", Value = "TestValue" }
        };

        var scheduleTime = DateTime.UtcNow;
        autoSaveService.ScheduleSave("/test/config.ini", settings);

        // Wait for save to complete
        Thread.Sleep(AutoSaveService.DebounceDelayMs + 150);

        Assert.True(saveCompleted, "Save should have completed");

        // Property: Save should occur at least DebounceDelayMs after scheduling
        var elapsedMs = (saveTime - scheduleTime).TotalMilliseconds;
        Assert.True(elapsedMs >= AutoSaveService.DebounceDelayMs - 50, 
            $"Save occurred too early: {elapsedMs}ms (expected >= {AutoSaveService.DebounceDelayMs - 50}ms)");
    }

    /// <summary>
    /// Property 22: Auto-Save Debounce - CancelPendingSave prevents save.
    /// **Validates: Requirements 12.1**
    /// </summary>
    [Fact]
    public void AutoSave_Property22_CancelPendingSave_PreventsSave()
    {
        var saveCount = 0;
        var mockConfigService = new MockConfigService((path, settings) =>
        {
            Interlocked.Increment(ref saveCount);
        });

        using var autoSaveService = new AutoSaveService(mockConfigService);
        var settings = new List<ConfigSetting>
        {
            new ConfigSetting { Key = "TestKey", Value = "TestValue" }
        };

        // Schedule a save
        autoSaveService.ScheduleSave("/test/config.ini", settings);

        // Cancel immediately before debounce period elapses
        autoSaveService.CancelPendingSave();

        // Wait for what would have been the save time
        Thread.Sleep(AutoSaveService.DebounceDelayMs + 150);

        // Property: No save should have occurred
        Assert.Equal(0, saveCount);
    }

    /// <summary>
    /// Property 22: Auto-Save Debounce - Last settings are saved.
    /// **Validates: Requirements 12.1**
    /// </summary>
    [Fact]
    public void AutoSave_Property22_MultipleChanges_SavesLastSettings()
    {
        foreach (var count in new[] { 2, 5, 10 })
        {
            List<ConfigSetting>? savedSettings = null;
            var mockConfigService = new MockConfigService((path, settings) =>
            {
                // Create a copy of the settings at save time
                savedSettings = settings.Select(s => new ConfigSetting 
                { 
                    Key = s.Key, 
                    Value = s.Value 
                }).ToList();
            });

            using var autoSaveService = new AutoSaveService(mockConfigService);
            var configPath = "/test/config.ini";
            var settings = new List<ConfigSetting>
            {
                new ConfigSetting { Key = "TestKey", Value = "Initial" }
            };

            // Schedule multiple saves with different values (no delay between)
            for (int i = 0; i < count; i++)
            {
                settings[0].Value = $"Value{i}";
                autoSaveService.ScheduleSave(configPath, settings);
            }

            // Wait for save to complete
            Thread.Sleep(AutoSaveService.DebounceDelayMs + 150);

            // Property: The saved settings should have the last value
            Assert.NotNull(savedSettings);
            Assert.NotEmpty(savedSettings);

            var expectedLastValue = $"Value{count - 1}";
            Assert.Equal(expectedLastValue, savedSettings[0].Value);
        }
    }

    #endregion

    #region Unit Tests for Auto-Save Debounce

    /// <summary>
    /// Single ScheduleSave triggers exactly one save after debounce delay.
    /// </summary>
    [Fact]
    public void AutoSave_SingleSchedule_TriggersOneSave()
    {
        var saveCount = 0;
        var mockConfigService = new MockConfigService((path, settings) =>
        {
            Interlocked.Increment(ref saveCount);
        });

        using var autoSaveService = new AutoSaveService(mockConfigService);
        var settings = new List<ConfigSetting>
        {
            new ConfigSetting { Key = "TestKey", Value = "TestValue" }
        };

        autoSaveService.ScheduleSave("/test/config.ini", settings);

        // Wait for debounce
        Thread.Sleep(AutoSaveService.DebounceDelayMs + 200);

        Assert.Equal(1, saveCount);
    }

    /// <summary>
    /// Multiple rapid ScheduleSave calls result in single save.
    /// </summary>
    [Fact]
    public void AutoSave_MultipleRapidSchedules_TriggersOneSave()
    {
        var saveCount = 0;
        var mockConfigService = new MockConfigService((path, settings) =>
        {
            Interlocked.Increment(ref saveCount);
        });

        using var autoSaveService = new AutoSaveService(mockConfigService);
        var settings = new List<ConfigSetting>
        {
            new ConfigSetting { Key = "TestKey", Value = "TestValue" }
        };

        // Schedule 10 saves rapidly
        for (int i = 0; i < 10; i++)
        {
            settings[0].Value = $"Value{i}";
            autoSaveService.ScheduleSave("/test/config.ini", settings);
            Thread.Sleep(20);
        }

        // Wait for debounce
        Thread.Sleep(AutoSaveService.DebounceDelayMs + 200);

        Assert.Equal(1, saveCount);
    }

    /// <summary>
    /// CancelPendingSave prevents the save from occurring.
    /// </summary>
    [Fact]
    public void AutoSave_CancelPendingSave_NoSaveOccurs()
    {
        var saveCount = 0;
        var mockConfigService = new MockConfigService((path, settings) =>
        {
            Interlocked.Increment(ref saveCount);
        });

        using var autoSaveService = new AutoSaveService(mockConfigService);
        var settings = new List<ConfigSetting>
        {
            new ConfigSetting { Key = "TestKey", Value = "TestValue" }
        };

        autoSaveService.ScheduleSave("/test/config.ini", settings);
        Thread.Sleep(100); // Wait a bit
        autoSaveService.CancelPendingSave();

        // Wait for what would have been the save time
        Thread.Sleep(AutoSaveService.DebounceDelayMs + 200);

        Assert.Equal(0, saveCount);
    }

    /// <summary>
    /// SaveCompleted event is raised on successful save.
    /// </summary>
    [Fact]
    public void AutoSave_SuccessfulSave_RaisesSaveCompletedEvent()
    {
        var eventRaised = false;
        string? eventPath = null;
        var mockConfigService = new MockConfigService((path, settings) => { });

        using var autoSaveService = new AutoSaveService(mockConfigService);
        autoSaveService.SaveCompleted += (sender, args) =>
        {
            eventRaised = true;
            eventPath = args.ConfigPath;
        };

        var settings = new List<ConfigSetting>
        {
            new ConfigSetting { Key = "TestKey", Value = "TestValue" }
        };

        autoSaveService.ScheduleSave("/test/config.ini", settings);

        // Wait for save
        Thread.Sleep(AutoSaveService.DebounceDelayMs + 200);

        Assert.True(eventRaised);
        Assert.Equal("/test/config.ini", eventPath);
    }

    /// <summary>
    /// SaveFailed event is raised when save throws exception.
    /// </summary>
    [Fact]
    public void AutoSave_FailedSave_RaisesSaveFailedEvent()
    {
        var eventRaised = false;
        Exception? eventError = null;
        var mockConfigService = new FailingConfigService();

        using var autoSaveService = new AutoSaveService(mockConfigService);
        autoSaveService.SaveFailed += (sender, args) =>
        {
            eventRaised = true;
            eventError = args.Error;
        };

        var settings = new List<ConfigSetting>
        {
            new ConfigSetting { Key = "TestKey", Value = "TestValue" }
        };

        autoSaveService.ScheduleSave("/test/config.ini", settings);

        // Wait for save attempt
        Thread.Sleep(AutoSaveService.DebounceDelayMs + 200);

        Assert.True(eventRaised);
        Assert.NotNull(eventError);
        Assert.IsType<InvalidOperationException>(eventError);
    }

    /// <summary>
    /// Dispose cancels pending save.
    /// </summary>
    [Fact]
    public void AutoSave_Dispose_CancelsPendingSave()
    {
        var saveCount = 0;
        var mockConfigService = new MockConfigService((path, settings) =>
        {
            Interlocked.Increment(ref saveCount);
        });

        var autoSaveService = new AutoSaveService(mockConfigService);
        var settings = new List<ConfigSetting>
        {
            new ConfigSetting { Key = "TestKey", Value = "TestValue" }
        };

        autoSaveService.ScheduleSave("/test/config.ini", settings);
        Thread.Sleep(100); // Wait a bit
        autoSaveService.Dispose();

        // Wait for what would have been the save time
        Thread.Sleep(AutoSaveService.DebounceDelayMs + 200);

        Assert.Equal(0, saveCount);
    }

    /// <summary>
    /// ScheduleSave with empty path throws ArgumentException.
    /// </summary>
    [Fact]
    public void AutoSave_EmptyPath_ThrowsArgumentException()
    {
        var mockConfigService = new MockConfigService((path, settings) => { });
        using var autoSaveService = new AutoSaveService(mockConfigService);
        var settings = new List<ConfigSetting>();

        Assert.Throws<ArgumentException>(() => autoSaveService.ScheduleSave("", settings));
    }

    /// <summary>
    /// ScheduleSave with null settings throws ArgumentNullException.
    /// </summary>
    [Fact]
    public void AutoSave_NullSettings_ThrowsArgumentNullException()
    {
        var mockConfigService = new MockConfigService((path, settings) => { });
        using var autoSaveService = new AutoSaveService(mockConfigService);

        Assert.Throws<ArgumentNullException>(() => autoSaveService.ScheduleSave("/test/config.ini", null!));
    }

    /// <summary>
    /// Debounce delay constant is 500ms as per requirements.
    /// </summary>
    [Fact]
    public void AutoSave_DebounceDelay_Is500Ms()
    {
        Assert.Equal(500, AutoSaveService.DebounceDelayMs);
    }

    #endregion

    #region Helper Methods

    private static string SanitizeConfigPath(string path)
    {
        // Remove control characters and ensure valid path format
        var sanitized = new string(path.Where(c => !char.IsControl(c) && c != '\0').ToArray());
        if (string.IsNullOrWhiteSpace(sanitized))
        {
            return string.Empty;
        }
        // Ensure it looks like a path
        if (!sanitized.Contains('/') && !sanitized.Contains('\\'))
        {
            sanitized = "/" + sanitized;
        }
        return sanitized;
    }

    #endregion

    #region Mock Classes

    /// <summary>
    /// ConfigService that throws on save.
    /// </summary>
    private class FailingConfigService : IConfigService
    {
        public List<ConfigSetting> LoadConfig(string configPath) => new();

        public Task SaveConfigAsync(string configPath, List<ConfigSetting> settings)
        {
            throw new InvalidOperationException("Simulated save failure");
        }

        public bool UpdateSettingValue(List<ConfigSetting> settings, string key, string value) => true;

        public string? GetConfigPath(Game game) => null;
    }

    #endregion
}
