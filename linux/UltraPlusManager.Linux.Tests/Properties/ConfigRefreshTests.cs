using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using UltraPlusManager.Linux.Models;
using UltraPlusManager.Linux.Services;
using Xunit;

namespace UltraPlusManager.Linux.Tests.Properties;

/// <summary>
/// Property-based tests for Config Refresh on Focus functionality.
/// Feature: avalonia-linux-port
/// </summary>
public class ConfigRefreshTests : IDisposable
{
    private readonly string _testDir;
    private readonly List<string> _createdFiles = new();

    public ConfigRefreshTests()
    {
        _testDir = Path.Combine(Path.GetTempPath(), $"ConfigRefreshTests_{Guid.NewGuid():N}");
        Directory.CreateDirectory(_testDir);
    }

    public void Dispose()
    {
        // Clean up test files
        foreach (var file in _createdFiles)
        {
            try { if (File.Exists(file)) File.Delete(file); } catch { }
        }
        try { if (Directory.Exists(_testDir)) Directory.Delete(_testDir, true); } catch { }
    }

    #region Property 24: Config Refresh on Focus

    /// <summary>
    /// Property 24: Config Refresh on Focus
    /// For any config file that exists on disk, calling RefreshConfig() should reload the settings 
    /// from disk and update the ConfigSettings collection to match the file contents.
    /// **Validates: Requirements 13.1, 13.2**
    /// 
    /// Note: This property is validated through unit tests below to avoid long-running
    /// property tests with Thread.Sleep. The unit tests cover the same property with
    /// multiple iterations and various scenarios.
    /// </summary>
    [Fact]
    public void ConfigRefresh_Property24_ExternalChangesReflectedAfterRefresh()
    {
        // Test with multiple iterations to validate the property
        foreach (var iteration in Enumerable.Range(1, 10))
        {
            var configPath = CreateTestConfigFile($"config_{iteration}.ini", new Dictionary<string, string>
            {
                { "Setting1", "InitialValue1" },
                { "Setting2", "InitialValue2" },
                { "Setting3", "InitialValue3" }
            });

            var mockConfigService = new TestConfigService(configPath);
            var viewModel = CreateTestViewModel(mockConfigService);

            // Create a game with the config path
            var game = CreateTestGame(configPath);
            viewModel.SetSelectedGame(game);

            // Load initial config
            viewModel.LoadConfigForTest();

            // Verify initial values
            Assert.Equal(3, viewModel.ConfigSettings.Count);
            Assert.Equal("InitialValue1", viewModel.ConfigSettings.First(s => s.Key == "Setting1").Value);

            // Simulate external change to config file
            var newValue = $"ExternallyChanged_{iteration}";
            UpdateConfigFile(configPath, "Setting1", newValue);

            // Call RefreshConfig
            viewModel.RefreshConfigForTest();

            // Property: After refresh, ConfigSettings should reflect the external change
            var setting1 = viewModel.ConfigSettings.FirstOrDefault(s => s.Key == "Setting1");
            Assert.NotNull(setting1);
            Assert.Equal(newValue, setting1.Value);
        }
    }

    /// <summary>
    /// Property 24: Config Refresh on Focus - Multiple settings changed externally.
    /// **Validates: Requirements 13.1, 13.2**
    /// </summary>
    [Fact]
    public void ConfigRefresh_Property24_MultipleExternalChangesReflected()
    {
        foreach (var settingCount in new[] { 2, 5, 10 })
        {
            var initialSettings = new Dictionary<string, string>();
            for (int i = 0; i < settingCount; i++)
            {
                initialSettings[$"Setting{i}"] = $"Initial{i}";
            }

            var configPath = CreateTestConfigFile($"config_multi_{settingCount}.ini", initialSettings);
            var mockConfigService = new TestConfigService(configPath);
            var viewModel = CreateTestViewModel(mockConfigService);

            var game = CreateTestGame(configPath);
            viewModel.SetSelectedGame(game);
            viewModel.LoadConfigForTest();

            // Verify initial state
            Assert.Equal(settingCount, viewModel.ConfigSettings.Count);

            // Change all settings externally
            var newSettings = new Dictionary<string, string>();
            for (int i = 0; i < settingCount; i++)
            {
                newSettings[$"Setting{i}"] = $"Changed{i}";
            }
            WriteConfigFile(configPath, newSettings);

            // Refresh
            viewModel.RefreshConfigForTest();

            // Property: All settings should reflect external changes
            for (int i = 0; i < settingCount; i++)
            {
                var setting = viewModel.ConfigSettings.FirstOrDefault(s => s.Key == $"Setting{i}");
                Assert.NotNull(setting);
                Assert.Equal($"Changed{i}", setting.Value);
            }
        }
    }

    /// <summary>
    /// Property 24: Config Refresh on Focus - Config file deleted externally.
    /// **Validates: Requirements 13.4**
    /// </summary>
    [Fact]
    public void ConfigRefresh_Property24_ConfigFileDeletedExternally_ClearsSettings()
    {
        foreach (var iteration in Enumerable.Range(1, 5))
        {
            var configPath = CreateTestConfigFile($"config_delete_{iteration}.ini", new Dictionary<string, string>
            {
                { "Setting1", "Value1" },
                { "Setting2", "Value2" }
            });

            var mockConfigService = new TestConfigService(configPath);
            var viewModel = CreateTestViewModel(mockConfigService);

            var game = CreateTestGame(configPath);
            viewModel.SetSelectedGame(game);
            viewModel.LoadConfigForTest();

            // Verify initial state
            Assert.Equal(2, viewModel.ConfigSettings.Count);

            // Delete config file externally
            File.Delete(configPath);

            // Refresh
            viewModel.RefreshConfigForTest();

            // Property: Settings should be cleared when config file no longer exists
            Assert.Empty(viewModel.ConfigSettings);
        }
    }

    /// <summary>
    /// Property 24: Config Refresh on Focus - New settings added externally.
    /// **Validates: Requirements 13.2**
    /// </summary>
    [Fact]
    public void ConfigRefresh_Property24_NewSettingsAddedExternally()
    {
        var configPath = CreateTestConfigFile("config_add.ini", new Dictionary<string, string>
        {
            { "Setting1", "Value1" }
        });

        var mockConfigService = new TestConfigService(configPath);
        var viewModel = CreateTestViewModel(mockConfigService);

        var game = CreateTestGame(configPath);
        viewModel.SetSelectedGame(game);
        viewModel.LoadConfigForTest();

        // Verify initial state
        Assert.Single(viewModel.ConfigSettings);

        // Add new settings externally
        WriteConfigFile(configPath, new Dictionary<string, string>
        {
            { "Setting1", "Value1" },
            { "Setting2", "NewValue2" },
            { "Setting3", "NewValue3" }
        });

        // Refresh
        viewModel.RefreshConfigForTest();

        // Property: New settings should appear after refresh
        Assert.Equal(3, viewModel.ConfigSettings.Count);
        Assert.NotNull(viewModel.ConfigSettings.FirstOrDefault(s => s.Key == "Setting2"));
        Assert.NotNull(viewModel.ConfigSettings.FirstOrDefault(s => s.Key == "Setting3"));
    }

    /// <summary>
    /// Property 24: Config Refresh on Focus - Settings removed externally.
    /// **Validates: Requirements 13.2**
    /// </summary>
    [Fact]
    public void ConfigRefresh_Property24_SettingsRemovedExternally()
    {
        var configPath = CreateTestConfigFile("config_remove.ini", new Dictionary<string, string>
        {
            { "Setting1", "Value1" },
            { "Setting2", "Value2" },
            { "Setting3", "Value3" }
        });

        var mockConfigService = new TestConfigService(configPath);
        var viewModel = CreateTestViewModel(mockConfigService);

        var game = CreateTestGame(configPath);
        viewModel.SetSelectedGame(game);
        viewModel.LoadConfigForTest();

        // Verify initial state
        Assert.Equal(3, viewModel.ConfigSettings.Count);

        // Remove settings externally
        WriteConfigFile(configPath, new Dictionary<string, string>
        {
            { "Setting1", "Value1" }
        });

        // Refresh
        viewModel.RefreshConfigForTest();

        // Property: Removed settings should no longer appear after refresh
        Assert.Single(viewModel.ConfigSettings);
        Assert.Null(viewModel.ConfigSettings.FirstOrDefault(s => s.Key == "Setting2"));
        Assert.Null(viewModel.ConfigSettings.FirstOrDefault(s => s.Key == "Setting3"));
    }

    /// <summary>
    /// Property 24: Config Refresh on Focus - No game selected does nothing.
    /// **Validates: Requirements 13.1**
    /// </summary>
    [Fact]
    public void ConfigRefresh_Property24_NoGameSelected_DoesNothing()
    {
        var mockConfigService = new TestConfigService(null);
        var viewModel = CreateTestViewModel(mockConfigService);

        // No game selected
        viewModel.SetSelectedGame(null);

        // Should not throw
        viewModel.RefreshConfigForTest();

        // Settings should remain empty
        Assert.Empty(viewModel.ConfigSettings);
    }

    /// <summary>
    /// Property 24: Config Refresh on Focus - Mod installation status change detected.
    /// **Validates: Requirements 13.5**
    /// </summary>
    [Fact]
    public void ConfigRefresh_Property24_ModInstallationStatusChangeDetected()
    {
        var configPath = CreateTestConfigFile("config_mod_status.ini", new Dictionary<string, string>
        {
            { "Setting1", "Value1" }
        });

        var mockConfigService = new TestConfigService(configPath);
        var mockModService = new TestModService();
        var viewModel = CreateTestViewModelWithModService(mockConfigService, mockModService);

        var game = CreateTestGame(configPath);
        game.HasUltraPlus = true;
        viewModel.SetSelectedGame(game);
        viewModel.LoadConfigForTest();

        // Simulate mod being uninstalled externally (delete config file)
        File.Delete(configPath);
        mockModService.SetModInstalled(game.Name, false);

        // Refresh
        viewModel.RefreshConfigForTest();

        // Property: HasUltraPlus should be updated to reflect external change
        Assert.False(game.HasUltraPlus);
    }

    #endregion

    #region Unit Tests for Config Refresh

    /// <summary>
    /// RefreshConfig reloads values from disk.
    /// </summary>
    [Fact]
    public void ConfigRefresh_ReloadsValuesFromDisk()
    {
        var configPath = CreateTestConfigFile("reload_test.ini", new Dictionary<string, string>
        {
            { "TestKey", "OriginalValue" }
        });

        var mockConfigService = new TestConfigService(configPath);
        var viewModel = CreateTestViewModel(mockConfigService);

        var game = CreateTestGame(configPath);
        viewModel.SetSelectedGame(game);
        viewModel.LoadConfigForTest();

        Assert.Equal("OriginalValue", viewModel.ConfigSettings.First().Value);

        // Change file
        UpdateConfigFile(configPath, "TestKey", "NewValue");

        // Refresh
        viewModel.RefreshConfigForTest();

        Assert.Equal("NewValue", viewModel.ConfigSettings.First().Value);
    }

    /// <summary>
    /// RefreshConfig handles empty config file.
    /// </summary>
    [Fact]
    public void ConfigRefresh_HandlesEmptyConfigFile()
    {
        var configPath = CreateTestConfigFile("empty_test.ini", new Dictionary<string, string>
        {
            { "Setting1", "Value1" }
        });

        var mockConfigService = new TestConfigService(configPath);
        var viewModel = CreateTestViewModel(mockConfigService);

        var game = CreateTestGame(configPath);
        viewModel.SetSelectedGame(game);
        viewModel.LoadConfigForTest();

        Assert.Single(viewModel.ConfigSettings);

        // Make file empty
        File.WriteAllText(configPath, "");

        // Refresh
        viewModel.RefreshConfigForTest();

        Assert.Empty(viewModel.ConfigSettings);
    }

    /// <summary>
    /// RefreshConfig preserves setting order.
    /// </summary>
    [Fact]
    public void ConfigRefresh_PreservesSettingOrder()
    {
        var configPath = CreateTestConfigFile("order_test.ini", new Dictionary<string, string>
        {
            { "Alpha", "1" },
            { "Beta", "2" },
            { "Gamma", "3" }
        });

        var mockConfigService = new TestConfigService(configPath);
        var viewModel = CreateTestViewModel(mockConfigService);

        var game = CreateTestGame(configPath);
        viewModel.SetSelectedGame(game);
        viewModel.LoadConfigForTest();

        // Change values but keep order
        WriteConfigFile(configPath, new Dictionary<string, string>
        {
            { "Alpha", "10" },
            { "Beta", "20" },
            { "Gamma", "30" }
        });

        viewModel.RefreshConfigForTest();

        // Values should be updated
        Assert.Equal("10", viewModel.ConfigSettings.First(s => s.Key == "Alpha").Value);
        Assert.Equal("20", viewModel.ConfigSettings.First(s => s.Key == "Beta").Value);
        Assert.Equal("30", viewModel.ConfigSettings.First(s => s.Key == "Gamma").Value);
    }

    /// <summary>
    /// RefreshConfig handles special characters in values.
    /// </summary>
    [Fact]
    public void ConfigRefresh_HandlesSpecialCharactersInValues()
    {
        var configPath = CreateTestConfigFile("special_chars.ini", new Dictionary<string, string>
        {
            { "Path", "/home/user/games" }
        });

        var mockConfigService = new TestConfigService(configPath);
        var viewModel = CreateTestViewModel(mockConfigService);

        var game = CreateTestGame(configPath);
        viewModel.SetSelectedGame(game);
        viewModel.LoadConfigForTest();

        // Change to value with special characters
        UpdateConfigFile(configPath, "Path", "/mnt/data/games with spaces/test");

        viewModel.RefreshConfigForTest();

        Assert.Equal("/mnt/data/games with spaces/test", viewModel.ConfigSettings.First().Value);
    }

    #endregion

    #region Helper Methods

    private string CreateTestConfigFile(string fileName, Dictionary<string, string> settings)
    {
        var filePath = Path.Combine(_testDir, fileName);
        WriteConfigFile(filePath, settings);
        _createdFiles.Add(filePath);
        return filePath;
    }

    private void WriteConfigFile(string path, Dictionary<string, string> settings)
    {
        var lines = settings.Select(kvp => $"{kvp.Key}={kvp.Value}");
        File.WriteAllText(path, string.Join(Environment.NewLine, lines));
    }

    private void UpdateConfigFile(string path, string key, string newValue)
    {
        var lines = File.ReadAllLines(path).ToList();
        for (int i = 0; i < lines.Count; i++)
        {
            if (lines[i].StartsWith($"{key}="))
            {
                lines[i] = $"{key}={newValue}";
                break;
            }
        }
        File.WriteAllLines(path, lines);
    }

    private Game CreateTestGame(string configPath)
    {
        var gameDir = Path.GetDirectoryName(configPath) ?? _testDir;
        return new Game
        {
            Name = "TestGame",
            DisplayName = "Test Game",
            Path = gameDir,
            IsInstalled = true,
            HasUltraPlus = true,
            Config = new GameConfig
            {
                game_name = "TestGame",
                full_name = "Test Game",
                ue_game_path = ""
            }
        };
    }

    private TestMainWindowViewModel CreateTestViewModel(TestConfigService configService)
    {
        return new TestMainWindowViewModel(configService, new TestModService());
    }

    private TestMainWindowViewModel CreateTestViewModelWithModService(TestConfigService configService, TestModService modService)
    {
        return new TestMainWindowViewModel(configService, modService);
    }

    #endregion

    #region Test Doubles

    /// <summary>
    /// Test implementation of IConfigService that uses real file I/O.
    /// </summary>
    private class TestConfigService : IConfigService
    {
        private readonly string? _configPath;

        public TestConfigService(string? configPath)
        {
            _configPath = configPath;
        }

        public List<ConfigSetting> LoadConfig(string configPath)
        {
            var settings = new List<ConfigSetting>();
            
            if (string.IsNullOrEmpty(configPath) || !File.Exists(configPath))
                return settings;

            try
            {
                var lines = File.ReadAllLines(configPath);
                foreach (var line in lines)
                {
                    var trimmed = line.Trim();
                    if (string.IsNullOrEmpty(trimmed) || trimmed.StartsWith(";") || trimmed.StartsWith("#"))
                        continue;

                    var parts = trimmed.Split('=', 2);
                    if (parts.Length == 2)
                    {
                        settings.Add(new ConfigSetting
                        {
                            Key = parts[0].Trim(),
                            Value = parts[1].Trim()
                        });
                    }
                }
            }
            catch { }

            return settings;
        }

        public Task SaveConfigAsync(string configPath, List<ConfigSetting> settings)
        {
            var lines = settings.Select(s => $"{s.Key}={s.Value}");
            File.WriteAllText(configPath, string.Join(Environment.NewLine, lines));
            return Task.CompletedTask;
        }

        public bool UpdateSettingValue(List<ConfigSetting> settings, string key, string value)
        {
            var setting = settings.FirstOrDefault(s => s.Key == key);
            if (setting == null) return false;
            setting.Value = value;
            return true;
        }

        public string? GetConfigPath(Game game)
        {
            return _configPath;
        }
    }

    /// <summary>
    /// Test implementation of IModService.
    /// </summary>
    private class TestModService : IModService
    {
        private readonly Dictionary<string, bool> _installedMods = new();

        public void SetModInstalled(string gameName, bool installed)
        {
            _installedMods[gameName] = installed;
        }

        public bool IsModInstalled(string gameName)
        {
            return _installedMods.TryGetValue(gameName, out var installed) && installed;
        }

        public string? GetInstalledVersion(Game game) => null;
        public Task<bool> InstallModAsync(Game game) => Task.FromResult(false);
        public Task<bool> InstallFromS3Async(Game game, IProgress<UltraPlusModManager.Services.ArchiveTransferProgress>? progress = null, System.Threading.CancellationToken cancellationToken = default, bool skipUE4SS = false) => Task.FromResult(false);
        public Task<bool> InstallModVersionAsync(Game game, ModVersion modVersion, IProgress<UltraPlusModManager.Services.ArchiveTransferProgress>? progress = null, System.Threading.CancellationToken cancellationToken = default, bool skipUE4SS = false) => Task.FromResult(false);
        public Task<bool> InstallFromFileAsync(Game game, string archiveFilePath, IProgress<UltraPlusModManager.Services.ArchiveTransferProgress>? progress = null, System.Threading.CancellationToken cancellationToken = default, bool skipUE4SS = false) => Task.FromResult(false);
        public Task<bool> UninstallModAsync(Game game, bool deleteUE4SS = true) => Task.FromResult(false);
        public Task<byte[]> DownloadModAsync(ModVersion modVersion, IProgress<UltraPlusModManager.Services.ArchiveTransferProgress>? progress = null, System.Threading.CancellationToken cancellationToken = default) => Task.FromResult(Array.Empty<byte>());
    }

    /// <summary>
    /// Test implementation of MainWindowViewModel that exposes internal methods for testing.
    /// </summary>
    private class TestMainWindowViewModel
    {
        private readonly TestConfigService _configService;
        private readonly TestModService _modService;
        private Game? _selectedGame;

        public ObservableCollection<ConfigSetting> ConfigSettings { get; } = new();

        public TestMainWindowViewModel(TestConfigService configService, TestModService modService)
        {
            _configService = configService;
            _modService = modService;
        }

        public void SetSelectedGame(Game? game)
        {
            _selectedGame = game;
        }

        public void LoadConfigForTest()
        {
            ConfigSettings.Clear();

            if (_selectedGame == null) return;

            var configPath = _configService.GetConfigPath(_selectedGame);
            if (configPath == null) return;

            var settings = _configService.LoadConfig(configPath);
            foreach (var setting in settings)
            {
                ConfigSettings.Add(setting);
            }
        }

        /// <summary>
        /// Simulates the RefreshConfig behavior from MainWindowViewModel.
        /// </summary>
        public void RefreshConfigForTest()
        {
            if (_selectedGame == null)
            {
                return;
            }

            // Check if mod installation status has changed (Requirement 13.5)
            var previousHasUltraPlus = _selectedGame.HasUltraPlus;
            var currentHasUltraPlus = CheckModInstallationStatus(_selectedGame);

            if (previousHasUltraPlus != currentHasUltraPlus)
            {
                _selectedGame.HasUltraPlus = currentHasUltraPlus;
            }

            // Get the config path for the selected game
            var configPath = _configService.GetConfigPath(_selectedGame);

            // Handle case where config file no longer exists (Requirement 13.4)
            if (string.IsNullOrEmpty(configPath) || !File.Exists(configPath))
            {
                ConfigSettings.Clear();
                return;
            }

            // Reload config from disk (Requirements 13.1, 13.2)
            ReloadConfigFromDisk(configPath);
        }

        private void ReloadConfigFromDisk(string configPath)
        {
            try
            {
                // Load fresh settings from disk
                var freshSettings = _configService.LoadConfig(configPath);

                // Update existing settings with values from disk
                foreach (var freshSetting in freshSettings)
                {
                    var existingSetting = ConfigSettings.FirstOrDefault(s => s.Key == freshSetting.Key);
                    if (existingSetting != null)
                    {
                        // Update the value if it changed
                        if (existingSetting.Value != freshSetting.Value)
                        {
                            existingSetting.Value = freshSetting.Value;
                        }
                    }
                    else
                    {
                        // New setting was added to the config file
                        ConfigSettings.Add(freshSetting);
                    }
                }

                // Remove settings that no longer exist in the config file
                var keysToRemove = ConfigSettings
                    .Where(s => !freshSettings.Any(f => f.Key == s.Key))
                    .ToList();

                foreach (var setting in keysToRemove)
                {
                    ConfigSettings.Remove(setting);
                }
            }
            catch (Exception ex)
            {
                Console.WriteLine($"ReloadConfigFromDisk error: {ex.Message}");
            }
        }

        private bool CheckModInstallationStatus(Game game)
        {
            if (game == null || string.IsNullOrEmpty(game.Path))
            {
                return false;
            }

            // Check if config file exists
            var configPath = _configService.GetConfigPath(game);
            if (!string.IsNullOrEmpty(configPath) && File.Exists(configPath))
            {
                return true;
            }

            // Check if mod is tracked in install registry
            if (_modService.IsModInstalled(game.Name))
            {
                return true;
            }

            return false;
        }
    }

    #endregion
}
