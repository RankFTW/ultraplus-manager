using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.ComponentModel;
using System.IO;
using System.Linq;
using System.Runtime.CompilerServices;
using System.Threading.Tasks;
using System.Windows.Input;
using Microsoft.UI.Xaml;
using UltraPlusModManager.Models;
using UltraPlusModManager.Services;
using UltraPlusModManager.Data;
using Microsoft.UI.Dispatching;

namespace UltraPlusModManager.ViewModels
{
    public class MainViewModel : INotifyPropertyChanged
    {
        private readonly GameDetectionService _gameDetectionService;
        private readonly EmbeddedModService _modService;
        private readonly ConfigService _configService;
        private readonly ThemeService _themeService;

        private readonly DataPersistenceService _dataService;
        private readonly GuidanceService _guidanceService;
        private readonly UpdateService _updateService;
        private readonly ThumbnailSyncService _thumbnailSyncService;
        private readonly DispatcherTimer _statusTimer;
        private Game _selectedGame;
        private bool _isLoading;
        private bool _showDefaults;
        private bool _showCategories;
        private bool _isAdvancedCollapsed = true;
        private bool _isAddonsCollapsed = true;
        private string _searchText = string.Empty;
        private ObservableCollection<Game> _allGames = new();
        
        public bool ShowCategories
        {
            get => _showCategories;
            set
            {
                _showCategories = value;
                OnPropertyChanged();
            }
        }
        public ObservableCollection<Game> Games { get; } = new();
        
        public string SearchText
        {
            get => _searchText;
            set
            {
                _searchText = value;
                OnPropertyChanged();
                FilterGames();
            }
        }
        public ObservableCollection<string> NotDetectedGames { get; } = new();
        public ObservableCollection<ConfigSetting> ConfigSettings { get; } = new();
        public ObservableCollection<ConfigSetting> StandardSettings { get; } = new();
        public ObservableCollection<ConfigSetting> AdvancedSettings { get; } = new();
        public ObservableCollection<GameAddon> Addons { get; } = new();
        public ObservableCollection<string> AvailablePresets { get; } = new();

        
        public Game SelectedGame
        {
            get => _selectedGame;
            set
            {
                _selectedGame = value;
                OnPropertyChanged();
                OnPropertyChanged(nameof(IsGameSelected));
                OnPropertyChanged(nameof(CanInstall));
                OnPropertyChanged(nameof(CanUpdate));
                OnPropertyChanged(nameof(ShowConfig));
                ForceLoadConfig();
                LoadAddons();
            }
        }

        public bool IsGameSelected => SelectedGame != null;
        public Visibility CanInstall => SelectedGame != null && !SelectedGame.HasUltraPlus ? Visibility.Visible : Visibility.Collapsed;
        public Visibility CanUpdate => SelectedGame != null && SelectedGame.HasUltraPlus ? Visibility.Visible : Visibility.Collapsed;
        public Visibility ShowConfig => SelectedGame?.HasUltraPlus == true ? Visibility.Visible : Visibility.Collapsed;
        
        public bool IsLoading
        {
            get => _isLoading;
            set
            {
                _isLoading = value;
                OnPropertyChanged();
            }
        }





        public bool ShowDefaults
        {
            get => _showDefaults;
            set
            {
                _showDefaults = value;
                OnPropertyChanged();
                
                // Update all settings
                foreach (var setting in ConfigSettings)
                {
                    setting.ShowDefaults = value;
                }
                
                // Save preference
                var preferences = _dataService.LoadData<UserPreferences>("preferences.json");
                preferences.ShowDefaults = value;
                _dataService.SaveData("preferences.json", preferences);
            }
        }
        
        public bool IsAdvancedCollapsed
        {
            get => _isAdvancedCollapsed;
            set
            {
                _isAdvancedCollapsed = value;
                OnPropertyChanged();
            }
        }
        
        public bool IsAddonsCollapsed
        {
            get => _isAddonsCollapsed;
            set
            {
                _isAddonsCollapsed = value;
                OnPropertyChanged();
            }
        }

        public ICommand RefreshGamesCommand { get; }
        public ICommand InstallModCommand { get; }
        public ICommand UpdateModCommand { get; }
        public ICommand UninstallModCommand { get; }
        public ICommand OpenConfigCommand { get; }
        public ICommand RestoreDefaultsCommand { get; }
        public ICommand OpenSettingsCommand { get; }
        public ICommand InstallAddonCommand { get; }
        public ICommand UninstallAddonCommand { get; }
        public ICommand DownloadAddonCommand { get; }
        public ICommand AddManualGameCommand { get; }
        public ICommand SelectGameExeCommand { get; }
        public ICommand CaptureConfigScreenshotCommand { get; }
        public ICommand ToggleAddonsCommand { get; }

        public ICommand LaunchGameCommand { get; }

        public ICommand RefreshConfigCommand { get; }
        public ICommand ForceRefreshConfigCommand { get; }
        public ICommand CheckGameDataUpdateCommand { get; }

        public MainViewModel()
        {
            _gameDetectionService = new GameDetectionService();
            _modService = new EmbeddedModService();
            _configService = new ConfigService();
            _dataService = new DataPersistenceService();
            _themeService = new ThemeService(_dataService);

            _guidanceService = new GuidanceService(_dataService);
            _updateService = new UpdateService();
            _thumbnailSyncService = new ThumbnailSyncService();
            _thumbnailSyncService.ThumbnailsUpdated += OnThumbnailsUpdated;
            
            // Setup status update timer
            _statusTimer = new DispatcherTimer();
            _statusTimer.Interval = TimeSpan.FromSeconds(2);
            _statusTimer.Tick += (s, e) => UpdateGameStatuses();
            _statusTimer.Start();
            

            
            // Load saved preferences
            var preferences = _dataService.LoadData<UserPreferences>("preferences.json");
            _showDefaults = preferences.ShowDefaults;
            _showCategories = preferences.ShowCategories;


            RefreshGamesCommand = new RelayCommand(() => RefreshGames());
            InstallModCommand = new RelayCommand(async () => await InstallMod());
            UpdateModCommand = new RelayCommand(async () => await UpdateMod());
            UninstallModCommand = new RelayCommand(async () => await UninstallMod());
            OpenConfigCommand = new RelayCommand(() => OpenConfig());
            RestoreDefaultsCommand = new RelayCommand(() => RestoreDefaults());
            OpenSettingsCommand = new RelayCommand(() => OpenSettings());
            InstallAddonCommand = new RelayCommand<GameAddon>(async (addon) => await InstallAddon(addon));
            UninstallAddonCommand = new RelayCommand<GameAddon>(async (addon) => await UninstallAddon(addon));
            DownloadAddonCommand = new RelayCommand<GameAddon>(async (addon) => await DownloadAddon(addon));
            AddManualGameCommand = new RelayCommand(async () => await AddManualGame());
            SelectGameExeCommand = new RelayCommand<string>(async (gameName) => await SelectGameExe(gameName));
            CaptureConfigScreenshotCommand = new RelayCommand<FrameworkElement>(async (element) => await CaptureConfigScreenshot(element));

            LaunchGameCommand = new RelayCommand(() => LaunchGame());
            RefreshConfigCommand = new RelayCommand(() => LoadConfig());
            ForceRefreshConfigCommand = new RelayCommand(() => ForceLoadConfig());
            CheckGameDataUpdateCommand = new RelayCommand(async () => await CheckGameDataUpdate());
            ToggleAddonsCommand = new RelayCommand(() => IsAddonsCollapsed = !IsAddonsCollapsed);

            RefreshGames();
        }
        
        private void UpdateGameStatuses()
        {
            if (SelectedGame?.HasUltraPlus == true)
            {
                SelectedGame.UpdateStatus();
            }
        }
        
        public void StartStatusTimer()
        {
            _statusTimer?.Start();
        }
        
        public void StopStatusTimer()
        {
            _statusTimer?.Stop();
        }

        private void RefreshGames()
        {
            IsLoading = true;
            try
            {
                // Reload game data before detection
                GameDatabase.ReloadGameData();
                
                // Check for game data updates silently
                _ = Task.Run(async () => 
                {
                    try { await CheckGameDataUpdateSilently(); }
                    catch (Exception ex) { System.Diagnostics.Debug.WriteLine($"Silent update error: {ex.Message}"); }
                });
                
                var detectionResult = _gameDetectionService.DetectGamesWithNotFound();
                _allGames.Clear();
                NotDetectedGames.Clear();
                
                foreach (var game in detectionResult.DetectedGames.OrderBy(g => g.DisplayName))
                {
                    _allGames.Add(game);
                }
                
                // Load manual games and check for UltraPlus components
                try
                {
                    var manualGames = _dataService.LoadData<Dictionary<string, string>>("manual_games.json");
                    foreach (var manualGame in manualGames)
                    {
                        try
                        {
                            if (GameDatabase.SupportedGames.TryGetValue(manualGame.Key, out var config))
                            {
                                // Verify the path still exists
                                if (!Directory.Exists(manualGame.Value))
                                {
                                    System.Diagnostics.Debug.WriteLine($"Manual game path no longer exists: {manualGame.Value}");
                                    continue;
                                }
                                
                                // Detect platform based on path or GameLaunchHelper.exe
                                var platform = "Manual";
                                if (manualGame.Value.Contains("WindowsApps", StringComparison.OrdinalIgnoreCase) ||
                                    manualGame.Value.Contains("XboxGames", StringComparison.OrdinalIgnoreCase) ||
                                    File.Exists(Path.Combine(manualGame.Value, "GameLaunchHelper.exe")))
                                {
                                    platform = "GamePass";
                                }
                                
                                var (hasPak, hasUE4SS, winFolder) = _gameDetectionService.CheckUltraPlusComponents(manualGame.Value, config, platform);
                                
                                var game = new Game
                                {
                                    Name = manualGame.Key,
                                    DisplayName = !string.IsNullOrEmpty(config.full_name) ? config.full_name : config.game_name,
                                    Path = manualGame.Value,
                                    Platform = platform,
                                    IsInstalled = true,
                                    HasUltraPlus = hasPak || hasUE4SS,
                                    HasUltraPlusPak = hasPak,
                                    HasUltraPlusUE4SS = hasUE4SS,
                                    Config = config,
                                    ThumbnailPath = $"ms-appx:///Assets/Thumbnails/{manualGame.Key}.jpg",
                                    CachedUE4SSPath = winFolder != null ? System.IO.Path.Combine(winFolder, "ue4ss") : null
                                };
                                _allGames.Add(game);
                            }
                        }
                        catch (Exception ex)
                        {
                            System.Diagnostics.Debug.WriteLine($"Error loading manual game {manualGame.Key}: {ex.Message}");
                        }
                    }
                }
                catch (Exception ex)
                {
                    System.Diagnostics.Debug.WriteLine($"Error loading manual games: {ex.Message}");
                }
                
                FilterGames();
                
                var detectedGameKeys = _allGames.Select(g => g.Name).ToHashSet();
                foreach (var gameName in detectionResult.NotDetectedGames)
                {
                    if (!detectedGameKeys.Contains(gameName))
                        NotDetectedGames.Add(gameName);
                }
                
                // Select default game if set
                try
                {
                    var preferences = _dataService.LoadData<Models.UserPreferences>("preferences.json");
                    if (!string.IsNullOrEmpty(preferences.DefaultGameKey))
                    {
                        var defaultGame = _allGames.FirstOrDefault(g => g.Name.Equals(preferences.DefaultGameKey, StringComparison.OrdinalIgnoreCase) ||
                                                                    g.DisplayName.Equals(preferences.DefaultGameKey, StringComparison.OrdinalIgnoreCase));
                        if (defaultGame != null)
                        {
                            SelectedGame = defaultGame;
                        }
                    }
                    else if (_allGames.Any())
                    {
                        SelectedGame = _allGames.FirstOrDefault(g => g.HasUltraPlus) ?? _allGames.First();
                    }
                }
                catch (Exception ex)
                {
                    System.Diagnostics.Debug.WriteLine($"Error setting default game: {ex.Message}");
                    // Fallback to first game if available
                    if (_allGames.Any())
                    {
                        SelectedGame = _allGames.First();
                    }
                }
                
                // Sync missing thumbnails after games are loaded
                _ = Task.Run(async () => 
                {
                    try { await _thumbnailSyncService.SyncMissingThumbnails(_allGames); }
                    catch (Exception ex) { System.Diagnostics.Debug.WriteLine($"Thumbnail sync error: {ex.Message}"); }
                });
            }
            catch (Exception ex)
            {
                System.Diagnostics.Debug.WriteLine($"Error during game refresh: {ex.Message}");
                // Show error to user for critical failures
                var _ = Task.Run(async () =>
                {
                    var dialog = new Microsoft.UI.Xaml.Controls.ContentDialog()
                    {
                        Title = "Game Detection Error",
                        Content = $"An error occurred while detecting games: {ex.Message}",
                        CloseButtonText = "OK",
                        XamlRoot = App.MainWindow.Content.XamlRoot
                    };
                    await dialog.ShowAsync();
                });
            }
            finally
            {
                IsLoading = false;
            }
        }

        private async Task InstallMod()
        {
            if (SelectedGame == null) return;
            
            await _guidanceService.ShowInstallModGuidanceAsync();
            
            IsLoading = true;
            try
            {
                try
                {
                    var success = await _modService.InstallMod(SelectedGame);
                    if (success)
                    {
                        // Re-detect UltraPlus components
                        var (hasPak, hasUE4SS, _) = _gameDetectionService.CheckUltraPlusComponents(SelectedGame.Path, SelectedGame.Config, SelectedGame.Platform);
                        SelectedGame.UpdateUltraPlusStatus(hasPak, hasUE4SS);
                        
                        OnPropertyChanged(nameof(SelectedGame));
                        OnPropertyChanged(nameof(CanInstall));
                        OnPropertyChanged(nameof(CanUpdate));
                        OnPropertyChanged(nameof(ShowConfig));
                        LoadConfig();
                    }
                }
                catch (Exception ex)
                {
                    var dialog = new Microsoft.UI.Xaml.Controls.ContentDialog()
                    {
                        Title = "Installation Failed",
                        Content = ex.Message,
                        CloseButtonText = "OK",
                        XamlRoot = App.MainWindow.Content.XamlRoot
                    };
                    await dialog.ShowAsync();
                }
            }
            finally
            {
                IsLoading = false;
            }
        }

        private async Task UpdateMod()
        {
            if (SelectedGame == null) return;
            
            IsLoading = true;
            try
            {
                var success = await _modService.UpdateMod(SelectedGame, true);
                if (success)
                {
                    // Re-detect UltraPlus components
                    var (hasPak, hasUE4SS, _) = _gameDetectionService.CheckUltraPlusComponents(SelectedGame.Path, SelectedGame.Config, SelectedGame.Platform);
                    SelectedGame.UpdateUltraPlusStatus(hasPak, hasUE4SS);
                    
                    // Refresh UI properties
                    OnPropertyChanged(nameof(SelectedGame));
                    OnPropertyChanged(nameof(CanInstall));
                    OnPropertyChanged(nameof(CanUpdate));
                    OnPropertyChanged(nameof(ShowConfig));
                    
                    // Reload configuration
                    LoadConfig();
                }
                else
                {
                    var dialog = new Microsoft.UI.Xaml.Controls.ContentDialog()
                    {
                        Title = "Update Failed",
                        Content = "Mod update failed. Please ensure the ZIP file is valid and contains the correct game files.",
                        CloseButtonText = "OK",
                        XamlRoot = App.MainWindow.Content.XamlRoot
                    };
                    await dialog.ShowAsync();
                }
            }
            catch (Exception ex)
            {
                System.Diagnostics.Debug.WriteLine($"UpdateMod error: {ex.Message}");
            }
            finally
            {
                IsLoading = false;
            }
        }

        private async Task UninstallMod()
        {
            if (SelectedGame == null) return;
            
            IsLoading = true;
            try
            {
                var success = await _modService.UninstallMod(SelectedGame);
                if (success)
                {
                    // Re-detect UltraPlus components
                    var (hasPak, hasUE4SS, _) = _gameDetectionService.CheckUltraPlusComponents(SelectedGame.Path, SelectedGame.Config, SelectedGame.Platform);
                    SelectedGame.UpdateUltraPlusStatus(hasPak, hasUE4SS);
                    
                    OnPropertyChanged(nameof(SelectedGame));
                    OnPropertyChanged(nameof(CanInstall));
                    OnPropertyChanged(nameof(CanUpdate));
                    OnPropertyChanged(nameof(ShowConfig));
                    ConfigSettings.Clear();
                }
                else
                {
                    var dialog = new Microsoft.UI.Xaml.Controls.ContentDialog()
                    {
                        Title = "Uninstall Failed",
                        Content = "Failed to uninstall the mod. Some files may not have been removed.",
                        CloseButtonText = "OK",
                        XamlRoot = App.MainWindow.Content.XamlRoot
                    };
                    await dialog.ShowAsync();
                }
            }
            catch (Exception ex)
            {
                var dialog = new Microsoft.UI.Xaml.Controls.ContentDialog()
                {
                    Title = "Uninstall Error",
                    Content = $"An error occurred during mod uninstallation: {ex.Message}",
                    CloseButtonText = "OK",
                    XamlRoot = App.MainWindow.Content.XamlRoot
                };
                await dialog.ShowAsync();
            }
            finally
            {
                IsLoading = false;
            }
        }

        private void OpenConfig()
        {
            if (SelectedGame == null) return;
            
            var configPath = SelectedGame.GetConfigPath();
            if (configPath == null)
            {
                // Fallback to default path
                var winFolder = SelectedGame.FindWinFolder();
                if (winFolder != null)
                {
                    configPath = Path.Combine(winFolder, "ue4ss", "Mods", "UltraPlusExtensions", "scripts", "config", "UltraPlusConfig.ini");
                }
            }
            
            if (configPath != null)
            {
                var mainWindow = (Views.MainWindow)App.MainWindow;
                var mainPage = (Views.MainPage)mainWindow.Content;
                mainPage.NavigateToConfig(configPath);
            }
        }
        
        private void LoadConfig()
        {
            try
            {
                if (SelectedGame?.HasUltraPlus == true)
                {
                    var configPath = SelectedGame.GetConfigPath();
                    
                    if (configPath != null && File.Exists(configPath))
                    {
                        // If we already have settings, try to update them instead of recreating
                        if (ConfigSettings.Any())
                        {
                            if (_configService.UpdateExistingSettings(ConfigSettings.ToList(), configPath))
                            {
                                LoadPresets(configPath);
                                return;
                            }
                            // New settings detected, fall through to full reload
                        }
                        
                        // Full load for first time or when no settings exist
                        ConfigSettings.Clear();
                        StandardSettings.Clear();
                        AdvancedSettings.Clear();
                        AvailablePresets.Clear();
                        Converters.IsAdvancedToVisibilityConverter.Reset();
                        
                        var settings = _configService.LoadConfig(configPath);
                        
                        var preferences = _dataService.LoadData<UserPreferences>("preferences.json");
                        
                        string lastStandardCategory = null;
                        string lastAdvancedCategory = null;
                        
                        foreach (var setting in settings)
                        {
                            setting.PropertyChanged += Setting_PropertyChanged;
                            setting.ShowDefaults = _showDefaults;
                            ConfigSettings.Add(setting);
                            
                            if (preferences.ShowAdvancedSeparately && setting.IsAdvanced)
                            {
                                setting.ShowCategoryHeader = preferences.ShowCategories && setting.Category != lastAdvancedCategory;
                                if (setting.ShowCategoryHeader) lastAdvancedCategory = setting.Category;
                                AdvancedSettings.Add(setting);
                            }
                            else
                            {
                                setting.ShowCategoryHeader = preferences.ShowCategories && setting.Category != lastStandardCategory;
                                if (setting.ShowCategoryHeader) lastStandardCategory = setting.Category;
                                StandardSettings.Add(setting);
                            }
                        }
                        
                        LoadPresets(configPath);
                    }
                }
                else
                {
                    // Clear settings when no game selected or no UltraPlus
                    ConfigSettings.Clear();
                    StandardSettings.Clear();
                    AdvancedSettings.Clear();
                    AvailablePresets.Clear();
                }
            }
            catch (Exception ex)
            {
                System.Diagnostics.Debug.WriteLine($"Config load error: {ex.Message}");
            }
        }

        private List<ConfigSetting> GetAllSettings()
        {
            return ConfigSettings.ToList();
        }
        
        private void ForceLoadConfig()
        {
            try
            {
                ConfigSettings.Clear();
                StandardSettings.Clear();
                AdvancedSettings.Clear();
                LoadConfig();
            }
            catch (Exception ex)
            {
                System.Diagnostics.Debug.WriteLine($"Force config load error: {ex.Message}");
            }
        }
        
        private void LoadPresets(string configPath)
        {
            AvailablePresets.Clear();
            var presets = _configService.GetAvailablePresets(configPath);
            foreach (var preset in presets)
            {
                AvailablePresets.Add(preset);
            }
        }
        
        public async void ApplyPreset(string presetName)
        {
            if (SelectedGame?.HasUltraPlus == true && !string.IsNullOrEmpty(presetName))
            {
                var configPath = SelectedGame.GetConfigPath();
                if (configPath != null)
                {
                    try
                    {
                        var success = _configService.ApplyPreset(configPath, presetName, ConfigSettings.ToList());
                        
                        if (success)
                        {
                            LoadConfig();
                        }
                        else
                        {
                            var dialog = new Microsoft.UI.Xaml.Controls.ContentDialog()
                            {
                                Title = "Preset Error",
                                Content = $"Failed to apply preset '{presetName}'. The preset file may be missing or inaccessible.",
                                CloseButtonText = "OK",
                                XamlRoot = App.MainWindow.Content.XamlRoot
                            };
                            await dialog.ShowAsync();
                        }
                    }
                    catch (IOException ex)
                    {
                        System.Diagnostics.Debug.WriteLine($"IOException during preset application: {ex.Message}");
                    }
                }
            }
        }
        
        private async void Setting_PropertyChanged(object sender, PropertyChangedEventArgs e)
        {
            if (e.PropertyName == nameof(ConfigSetting.Value))
            {
                await _guidanceService.ShowConfigChangeGuidanceAsync();
                var configPath = SelectedGame?.GetConfigPath();
                if (configPath != null)
                {
                    await _configService.SaveConfig(configPath, ConfigSettings.ToList());
                }
            }
        }
        
        private async void RestoreDefaults()
        {
            if (SelectedGame?.HasUltraPlus == true)
            {
                try
                {
                    var success = await _modService.RestoreDefaults(SelectedGame);
                    if (success)
                    {
                        LoadConfig();
                    }
                }
                catch (Exception ex)
                {
                    System.Diagnostics.Debug.WriteLine($"RestoreDefaults error: {ex.Message}");
                }
            }
        }
        

        
        private void OpenSettings()
        {
            var mainWindow = (Views.MainWindow)App.MainWindow;
            var mainPage = (Views.MainPage)mainWindow.Content;
            mainPage.NavigateToSettings();
        }
        
        private async Task UninstallAddon(GameAddon addon)
        {
            if (addon == null || SelectedGame == null) return;
            
            var dialog = new Microsoft.UI.Xaml.Controls.ContentDialog()
            {
                Title = "Uninstall Add-on",
                Content = $"Are you sure you want to uninstall '{addon.Name}'?",
                PrimaryButtonText = "Uninstall",
                CloseButtonText = "Cancel",
                XamlRoot = App.MainWindow.Content.XamlRoot
            };
            
            var result = await dialog.ShowAsync();
            if (result != Microsoft.UI.Xaml.Controls.ContentDialogResult.Primary)
                return;
            
            IsLoading = true;
            try
            {
                var success = await _modService.UninstallAddon(SelectedGame, addon);
                if (success)
                {
                    LoadAddons(); // Refresh addon status
                }
                else
                {
                    var errorDialog = new Microsoft.UI.Xaml.Controls.ContentDialog()
                    {
                        Title = "Uninstall Failed",
                        Content = "Failed to uninstall the add-on. Some files may not have been removed.",
                        CloseButtonText = "OK",
                        XamlRoot = App.MainWindow.Content.XamlRoot
                    };
                    await errorDialog.ShowAsync();
                }
            }
            catch (Exception ex)
            {
                var errorDialog = new Microsoft.UI.Xaml.Controls.ContentDialog()
                {
                    Title = "Uninstall Error",
                    Content = $"An error occurred during add-on uninstallation: {ex.Message}",
                    CloseButtonText = "OK",
                    XamlRoot = App.MainWindow.Content.XamlRoot
                };
                await errorDialog.ShowAsync();
            }
            finally
            {
                IsLoading = false;
            }
        }
        
        private void LoadAddons()
        {
            try
            {
                Addons.Clear();
                
                if (SelectedGame?.Config?.addons != null)
                {
                    System.Diagnostics.Debug.WriteLine($"Found {SelectedGame.Config.addons.Count} addons for {SelectedGame.Name}");
                    
                    foreach (var addon in SelectedGame.Config.addons)
                    {
                        System.Diagnostics.Debug.WriteLine($"Processing addon: {addon?.Name}");
                        if (addon != null)
                        {
                            var newAddon = new GameAddon
                            {
                                Name = addon.Name,
                                FileName = addon.FileName,
                                Description = addon.Description,
                                IsInstalled = false
                            };
                            
                            // Check if installed via registry
                            try
                            {
                                var dataService = new DataPersistenceService();
                                var registry = dataService.LoadData<Dictionary<string, List<InstallMetadata>>>("addon_registry.json");
                                if (registry.ContainsKey(SelectedGame.Name))
                                {
                                    var installedAddon = registry[SelectedGame.Name].FirstOrDefault(a => 
                                        a.Version != null && 
                                        !string.IsNullOrEmpty(addon.FileName) && 
                                        a.Version.Contains(addon.FileName, StringComparison.OrdinalIgnoreCase));
                                    
                                    if (installedAddon != null)
                                    {
                                        newAddon.IsInstalled = true;
                                        var versionMatch = System.Text.RegularExpressions.Regex.Match(installedAddon.Version, @"v([\d\.]+(?:-[\w\d]+)?)");
                                        newAddon.InstalledVersion = versionMatch.Success ? versionMatch.Groups[1].Value : "Unknown";
                                    }
                                }
                            }
                            catch (Exception ex) { System.Diagnostics.Debug.WriteLine($"Addon registry error: {ex.Message}"); }
                            
                            Addons.Add(newAddon);
                        }
                    }
                }
            }
            catch (System.Exception ex)
            {
                System.Diagnostics.Debug.WriteLine($"LoadAddons error: {ex.Message}");
            }
        }
        
        private async Task SelectGameExe(string gameName)
        {
            await _guidanceService.ShowManualGameGuidanceAsync();
            
            try
            {
                var picker = new Windows.Storage.Pickers.FolderPicker();
                picker.SuggestedStartLocation = Windows.Storage.Pickers.PickerLocationId.ComputerFolder;
                
                var hwnd = WinRT.Interop.WindowNative.GetWindowHandle(App.MainWindow);
                WinRT.Interop.InitializeWithWindow.Initialize(picker, hwnd);

                var folder = await picker.PickSingleFolderAsync().AsTask();
                if (folder == null) return;
                
                var gameDir = folder.Path;
                
                // Find the game config by the clicked game name
                var matchedGame = GameDatabase.SupportedGames.FirstOrDefault(g => g.Value.game_name == gameName);
                    
                if (matchedGame.Key != null)
                {
                    var platform = "Manual";
                    
                    // Detect if this is a GamePass game
                    if (gameDir.Contains("WindowsApps", StringComparison.OrdinalIgnoreCase) ||
                        gameDir.Contains("XboxGames", StringComparison.OrdinalIgnoreCase) ||
                        File.Exists(Path.Combine(gameDir, "Content", "GameLaunchHelper.exe")))
                    {
                        platform = "GamePass";
                    }
                    
                    // Find executable using GamePathService
                    var tempGame = new Game { Path = gameDir, Config = matchedGame.Value, Platform = platform };
                    var exePath = GamePathService.GetExecutablePath(tempGame);
                        
                    System.Diagnostics.Debug.WriteLine($"Selected game root: {gameDir}");
                    System.Diagnostics.Debug.WriteLine($"Found exe: {exePath}");
                    System.Diagnostics.Debug.WriteLine($"Detected platform: {platform}");
                        
                    if (gameDir != null)
                    {
                        // Check if game already exists
                        if (_allGames.Any(g => g.Path.Equals(gameDir, StringComparison.OrdinalIgnoreCase)))
                        {
                            var dialog = new Microsoft.UI.Xaml.Controls.ContentDialog()
                            {
                                Title = "Game Already Added",
                                Content = $"The game '{gameName}' is already in your games list.",
                                CloseButtonText = "OK",
                                XamlRoot = App.MainWindow.Content.XamlRoot
                            };
                            await dialog.ShowAsync();
                            return;
                        }
                            
                        var game = new Game
                        {
                            Name = matchedGame.Key,
                            DisplayName = !string.IsNullOrEmpty(matchedGame.Value.full_name) ? matchedGame.Value.full_name : gameName,
                            Path = gameDir,
                            Platform = platform,
                            IsInstalled = true,
                            HasUltraPlus = false,
                            Config = matchedGame.Value,
                            ThumbnailPath = $"ms-appx:///Assets/Thumbnails/{matchedGame.Key}.jpg",
                            CachedExecutablePath = exePath
                        };
                            
                        // Don't add here, let RefreshGames handle it
                        NotDetectedGames.Remove(gameName);
                            
                        // Save manual game to persistence
                        var dataService = new DataPersistenceService();
                        var manualGames = dataService.LoadData<Dictionary<string, string>>("manual_games.json");
                        manualGames[matchedGame.Key] = gameDir;
                        dataService.SaveData("manual_games.json", manualGames);
                            
                        // Refresh games to load the manual game with proper config
                        RefreshGames();
                            
                        // Select the newly added game
                        SelectedGame = _allGames.FirstOrDefault(g => g.Name == matchedGame.Key);
                            
                        var successDialog = new Microsoft.UI.Xaml.Controls.ContentDialog()
                        {
                            Title = "Game Added Successfully",
                            Content = $"'{gameName}' has been added to your games list.",
                            CloseButtonText = "OK",
                            XamlRoot = App.MainWindow.Content.XamlRoot
                        };
                        await successDialog.ShowAsync();
                    }
                }
                else
                {
                    var dialog = new Microsoft.UI.Xaml.Controls.ContentDialog()
                    {
                        Title = "Game Configuration Error",
                        Content = $"Could not find configuration for '{gameName}'. This game may not be supported.",
                        CloseButtonText = "OK",
                        XamlRoot = App.MainWindow.Content.XamlRoot
                    };
                    await dialog.ShowAsync();
                }
            }
            catch (Exception ex)
            {
                var dialog = new Microsoft.UI.Xaml.Controls.ContentDialog()
                {
                    Title = "Error Adding Game",
                    Content = $"An error occurred while adding the game: {ex.Message}",
                    CloseButtonText = "OK",
                    XamlRoot = App.MainWindow.Content.XamlRoot
                };
                await dialog.ShowAsync();
            }
        }
        
        private async Task AddManualGame()
        {
            await _guidanceService.ShowManualGameGuidanceAsync();
            
            try
            {
                var picker = new Windows.Storage.Pickers.FileOpenPicker();
                picker.FileTypeFilter.Add(".exe");
                picker.SuggestedStartLocation = Windows.Storage.Pickers.PickerLocationId.ComputerFolder;
                
                var hwnd = WinRT.Interop.WindowNative.GetWindowHandle(App.MainWindow);
                WinRT.Interop.InitializeWithWindow.Initialize(picker, hwnd);

                var file = await picker.PickSingleFileAsync().AsTask();
                if (file == null) return;
                
                var exePath = file.Path;
                var gameDir = System.IO.Path.GetDirectoryName(System.IO.Path.GetDirectoryName(System.IO.Path.GetDirectoryName(exePath)));
                var gameName = System.IO.Path.GetFileName(gameDir);
                var platform = "Manual";
                
                // Detect if this is a GamePass game
                if (exePath.Contains("WindowsApps", StringComparison.OrdinalIgnoreCase) ||
                    exePath.Contains("XboxGames", StringComparison.OrdinalIgnoreCase) ||
                    File.Exists(Path.Combine(Path.GetDirectoryName(exePath), "GameLaunchHelper.exe")))
                {
                    platform = "GamePass";
                }
                    
                if (string.IsNullOrEmpty(gameDir) || string.IsNullOrEmpty(gameName))
                {
                    var dialog = new Microsoft.UI.Xaml.Controls.ContentDialog()
                    {
                        Title = "Invalid Game Path",
                        Content = "Could not determine the game directory from the selected executable. Please ensure you select the main game executable.",
                        CloseButtonText = "OK",
                        XamlRoot = App.MainWindow.Content.XamlRoot
                    };
                    await dialog.ShowAsync();
                    return;
                }
                    
                // Try to match with supported games
                var matchedGame = _gameDetectionService.FindMatchingGameByName(gameName);
                if (matchedGame != null)
                {
                    // Check if game already exists
                    if (_allGames.Any(g => g.Path.Equals(gameDir, StringComparison.OrdinalIgnoreCase)))
                    {
                        var dialog = new Microsoft.UI.Xaml.Controls.ContentDialog()
                        {
                            Title = "Game Already Added",
                            Content = $"The game '{matchedGame.Value.Value.game_name}' is already in your games list.",
                            CloseButtonText = "OK",
                            XamlRoot = App.MainWindow.Content.XamlRoot
                        };
                        await dialog.ShowAsync();
                        return;
                    }
                        
                    var game = new Game
                    {
                        Name = matchedGame.Value.Key,
                        DisplayName = !string.IsNullOrEmpty(matchedGame.Value.Value.full_name) ? matchedGame.Value.Value.full_name : (matchedGame.Value.Value.game_name ?? gameName),
                        Path = gameDir,
                        Platform = platform,
                        IsInstalled = true,
                        HasUltraPlus = false,
                        Config = matchedGame.Value.Value,
                        ThumbnailPath = $"ms-appx:///Assets/Thumbnails/{matchedGame.Value.Key}.jpg",
                        CachedExecutablePath = exePath
                    };
                        
                    // Save manual game to persistence
                    var dataService = new DataPersistenceService();
                    var manualGames = dataService.LoadData<Dictionary<string, string>>("manual_games.json");
                    manualGames[matchedGame.Value.Key] = gameDir;
                    dataService.SaveData("manual_games.json", manualGames);
                        
                    _allGames.Add(game);
                    FilterGames();
                    SelectedGame = game;
                        
                    var successDialog = new Microsoft.UI.Xaml.Controls.ContentDialog()
                    {
                        Title = "Game Added Successfully",
                        Content = $"'{game.DisplayName}' has been added to your games list.",
                        CloseButtonText = "OK",
                        XamlRoot = App.MainWindow.Content.XamlRoot
                    };
                    await successDialog.ShowAsync();
                }
                else
                {
                    var dialog = new Microsoft.UI.Xaml.Controls.ContentDialog()
                    {
                        Title = "Game Not Supported",
                        Content = $"The selected game '{gameName}' is not in the supported games list. Please check that you selected the correct executable for a supported game.",
                        CloseButtonText = "OK",
                        XamlRoot = App.MainWindow.Content.XamlRoot
                    };
                    await dialog.ShowAsync();
                }
            }
            catch (UnauthorizedAccessException)
            {
                var dialog = new Microsoft.UI.Xaml.Controls.ContentDialog()
                {
                    Title = "Permission Denied",
                    Content = "Cannot access the selected executable. For GamePass games, try running UltraPlus Mod Manager as administrator, or select a different executable.",
                    CloseButtonText = "OK",
                    XamlRoot = App.MainWindow.Content.XamlRoot
                };
                await dialog.ShowAsync();
            }
            catch (Exception ex)
            {
                var dialog = new Microsoft.UI.Xaml.Controls.ContentDialog()
                {
                    Title = "Error Adding Game",
                    Content = $"An error occurred while adding the game: {ex.Message}",
                    CloseButtonText = "OK",
                    XamlRoot = App.MainWindow.Content.XamlRoot
                };
                await dialog.ShowAsync();
            }
        }
        
        private async Task DownloadAddon(GameAddon addon)
        {
            if (SelectedGame == null || addon == null) return;
            
            IsLoading = true;
            try
            {
                var success = await _modService.InstallAddonFromS3(SelectedGame, addon.Name);
                if (success)
                {
                    LoadAddons();
                }
            }
            catch (Exception ex)
            {
                var dialog = new Microsoft.UI.Xaml.Controls.ContentDialog()
                {
                    Title = "Add-on Download Error",
                    Content = $"An error occurred during add-on download: {ex.Message}",
                    CloseButtonText = "OK",
                    XamlRoot = App.MainWindow.Content.XamlRoot
                };
                await dialog.ShowAsync();
            }
            finally
            {
                IsLoading = false;
            }
        }
        
        private async Task InstallAddon(GameAddon addon)
        {
            if (addon == null || SelectedGame == null) return;
            
            await _guidanceService.ShowAddonInstallGuidanceAsync();
            
            var picker = new Windows.Storage.Pickers.FileOpenPicker();
            picker.FileTypeFilter.Add(".zip");
            picker.SuggestedStartLocation = Windows.Storage.Pickers.PickerLocationId.Downloads;
            
            var hwnd = WinRT.Interop.WindowNative.GetWindowHandle(App.MainWindow);
            WinRT.Interop.InitializeWithWindow.Initialize(picker, hwnd);

            var file = await picker.PickSingleFileAsync().AsTask();
            if (file == null) return;
            
            // Validate file name contains game key and addon name
            if (!file.Name.Contains(SelectedGame.Name, StringComparison.OrdinalIgnoreCase) ||
                !file.Name.Contains(addon.FileName, StringComparison.OrdinalIgnoreCase) ||
                !file.Name.Contains(addon.Name, StringComparison.OrdinalIgnoreCase))
            {
                var dialog = new Microsoft.UI.Xaml.Controls.ContentDialog()
                {
                    Title = "Invalid Add-on File",
                    Content = $"Selected file must contain '{SelectedGame.Name}', '{addon.FileName}', and '{addon.Name}' in the filename.",
                    CloseButtonText = "OK",
                    XamlRoot = App.MainWindow.Content.XamlRoot
                };
                await dialog.ShowAsync();
                return;
            }
                
            IsLoading = true;
            try
            {
                var success = await _modService.InstallAddon(SelectedGame, file);
                if (success)
                {
                    LoadAddons(); // Refresh addon status
                }
                else
                {
                    var dialog = new Microsoft.UI.Xaml.Controls.ContentDialog()
                    {
                        Title = "Add-on Installation Failed",
                        Content = "Failed to install the add-on. Please ensure the ZIP file is valid and contains the correct PAK files.",
                        CloseButtonText = "OK",
                        XamlRoot = App.MainWindow.Content.XamlRoot
                    };
                    await dialog.ShowAsync();
                }
            }
            catch (Exception ex)
            {
                var dialog = new Microsoft.UI.Xaml.Controls.ContentDialog()
                {
                    Title = "Add-on Installation Error",
                    Content = $"An error occurred during add-on installation: {ex.Message}",
                    CloseButtonText = "OK",
                    XamlRoot = App.MainWindow.Content.XamlRoot
                };
                await dialog.ShowAsync();
            }
            finally
            {
                IsLoading = false;
            }
        }
        
        private async Task CaptureConfigScreenshot(FrameworkElement configElement)
        {
            if (configElement == null) return;
            
            try
            {
                var screenshotService = new Services.ScreenshotService();
                var dataService = new DataPersistenceService();
                var preferences = dataService.LoadData<Models.UserPreferences>("preferences.json");
                
                if (preferences.CompactScreenshots)
                {
                    await screenshotService.CaptureCompactConfigToClipboard(ConfigSettings, SelectedGame.DisplayName);
                }
                else
                {
                    await screenshotService.CaptureElementToClipboard(configElement);
                }
                
                var dialog = new Microsoft.UI.Xaml.Controls.ContentDialog()
                {
                    Title = "Screenshot Captured",
                    Content = $"{(preferences.CompactScreenshots ? "Compact" : "Standard")} configuration screenshot has been copied to clipboard.",
                    CloseButtonText = "OK",
                    XamlRoot = App.MainWindow.Content.XamlRoot
                };
                await dialog.ShowAsync();
            }
            catch (System.Exception ex)
            {
                var dialog = new Microsoft.UI.Xaml.Controls.ContentDialog()
                {
                    Title = "Screenshot Failed",
                    Content = $"Failed to capture screenshot: {ex.Message}",
                    CloseButtonText = "OK",
                    XamlRoot = App.MainWindow.Content.XamlRoot
                };
                await dialog.ShowAsync();
            }
        }
        

        
        private async void LaunchGame()
        {
            if (SelectedGame == null) return;
            
            await _guidanceService.ShowLaunchGameGuidanceAsync();
            
            try
            {
                var startInfo = new System.Diagnostics.ProcessStartInfo();
                
                switch (SelectedGame.Platform)
                {
                    case "Steam":
                        startInfo.FileName = $"steam://rungameid/{GetSteamAppId()}";
                        startInfo.UseShellExecute = true;
                        break;
                    case "Epic":
                        startInfo.FileName = $"com.epicgames.launcher://apps/{GetEpicAppId()}?action=launch&silent=true";
                        startInfo.UseShellExecute = true;
                        break;
                    default:
                        var exePath = GamePathService.GetLaunchPath(SelectedGame);
                        if (!string.IsNullOrEmpty(exePath) && File.Exists(exePath))
                        {
                            startInfo.FileName = exePath;
                            startInfo.WorkingDirectory = Path.GetDirectoryName(exePath);
                        }
                        break;
                }
                
                if (!string.IsNullOrEmpty(startInfo.FileName))
                {
                    System.Diagnostics.Process.Start(startInfo);
                }
            }
            catch (Exception ex)
            {
                var dialog = new Microsoft.UI.Xaml.Controls.ContentDialog()
                {
                    Title = "Game Launch Failed",
                    Content = $"Unable to launch game: {ex.Message}",
                    CloseButtonText = "OK",
                    XamlRoot = App.MainWindow.Content.XamlRoot
                };
                await dialog.ShowAsync();
            }
        }
        
        private string GetSteamAppId()
        {
            return SelectedGame?.SteamAppId ?? "";
        }
        
        private string GetEpicAppId()
        {
            // This would need to be implemented based on your game database
            return "";
        }
        
        private async Task CheckGameDataUpdate()
        {
            IsLoading = true;
            try
            {
                System.Diagnostics.Debug.WriteLine("Starting manual update check...");
                var hasUpdate = await _updateService.CheckForGameDataUpdate();
                System.Diagnostics.Debug.WriteLine($"Manual update check result: {hasUpdate}");
                if (hasUpdate)
                {
                    var dialog = new Microsoft.UI.Xaml.Controls.ContentDialog()
                    {
                        Title = "Game Data Update Available",
                        Content = "A new version of game data is available. Would you like to update?",
                        PrimaryButtonText = "Update",
                        CloseButtonText = "Cancel",
                        XamlRoot = App.MainWindow.Content.XamlRoot
                    };
                    
                    var result = await dialog.ShowAsync();
                    if (result == Microsoft.UI.Xaml.Controls.ContentDialogResult.Primary)
                    {
                        System.Diagnostics.Debug.WriteLine("User confirmed update, calling UpdateGameData...");
                        var success = await _updateService.UpdateGameData();
                        System.Diagnostics.Debug.WriteLine($"UpdateGameData result: {success}");
                        if (success)
                        {
                            RefreshGames();
                            var successDialog = new Microsoft.UI.Xaml.Controls.ContentDialog()
                            {
                                Title = "Update Complete",
                                Content = "Game data has been updated successfully.",
                                CloseButtonText = "OK",
                                XamlRoot = App.MainWindow.Content.XamlRoot
                            };
                            await successDialog.ShowAsync();
                        }
                    }
                }
                else
                {
                    var dialog = new Microsoft.UI.Xaml.Controls.ContentDialog()
                    {
                        Title = "No Updates",
                        Content = "Game data is up to date.",
                        CloseButtonText = "OK",
                        XamlRoot = App.MainWindow.Content.XamlRoot
                    };
                    await dialog.ShowAsync();
                }
            }
            catch
            {
                var dialog = new Microsoft.UI.Xaml.Controls.ContentDialog()
                {
                    Title = "Update Check Failed",
                    Content = "Unable to check for updates. Please try again later.",
                    CloseButtonText = "OK",
                    XamlRoot = App.MainWindow.Content.XamlRoot
                };
                await dialog.ShowAsync();
            }
            finally
            {
                IsLoading = false;
            }
        }
        
        private async Task CheckGameDataUpdateSilently()
        {
            try
            {
                var hasUpdate = await _updateService.CheckForGameDataUpdate();
                if (hasUpdate)
                {
                    System.Diagnostics.Debug.WriteLine("Game data update available, downloading automatically...");
                    var success = await _updateService.UpdateGameData();
                    if (success)
                    {
                        System.Diagnostics.Debug.WriteLine("Game data updated successfully, refreshing games list...");
                        GameDatabase.ReloadGameData();
                        
                        // Refresh games list on UI thread
                        App.MainWindow.DispatcherQueue.TryEnqueue(() => {
                            RefreshGames();
                        });
                    }
                }
            }
            catch (Exception ex) { System.Diagnostics.Debug.WriteLine($"Silent update check error: {ex.Message}"); }
        }

        private void OnThumbnailsUpdated()
        {
            App.MainWindow.DispatcherQueue.TryEnqueue(Microsoft.UI.Dispatching.DispatcherQueuePriority.Low, () => {
                var appDataThumbnailsPath = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "UltraPlusModManager", "Thumbnails");
                if (Directory.Exists(appDataThumbnailsPath))
                {
                    var updatedFiles = Directory.GetFiles(appDataThumbnailsPath, "*.jpg").Select(f => Path.GetFileNameWithoutExtension(f)).ToHashSet();
                    var gamesToUpdate = Games.Where(g => updatedFiles.Contains(g.Name)).ToList();
                    
                    if (gamesToUpdate.Count > 0)
                    {
                        foreach (var game in gamesToUpdate)
                        {
                            game.PropertyChanged -= OnGamePropertyChanged;
                            game.ThumbnailPath = Path.Combine(appDataThumbnailsPath, $"{game.Name}.jpg");
                            game.PropertyChanged += OnGamePropertyChanged;
                        }
                        OnPropertyChanged(nameof(Games));
                    }
                }
            });
        }
        
        private void OnGamePropertyChanged(object sender, PropertyChangedEventArgs e) { }
        
        private void FilterGames()
        {
            Games.Clear();
            
            if (string.IsNullOrWhiteSpace(_searchText))
            {
                foreach (var game in _allGames)
                {
                    Games.Add(game);
                }
            }
            else
            {
                var searchLower = _searchText.ToLower();
                foreach (var game in _allGames.Where(g => 
                    g.DisplayName.Contains(searchLower, StringComparison.OrdinalIgnoreCase) ||
                    g.Name.Contains(searchLower, StringComparison.OrdinalIgnoreCase)))
                {
                    Games.Add(game);
                }
            }
        }



        public event PropertyChangedEventHandler PropertyChanged;
        
        protected virtual void OnPropertyChanged([CallerMemberName] string propertyName = null)
        {
            PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(propertyName));
        }
    }

    public class RelayCommand : ICommand
    {
        private readonly System.Func<Task> _executeAsync;
        private readonly System.Action _execute;

        public RelayCommand(System.Func<Task> executeAsync)
        {
            _executeAsync = executeAsync;
        }

        public RelayCommand(System.Action execute)
        {
            _execute = execute;
        }

        public bool CanExecute(object parameter) => true;

        public async void Execute(object parameter)
        {
            try
            {
                if (_executeAsync != null)
                    await _executeAsync();
                else
                    _execute?.Invoke();
            }
            catch (Exception ex)
            {
                System.Diagnostics.Debug.WriteLine($"Command execution error: {ex.Message}");
            }
        }

        public event System.EventHandler CanExecuteChanged { add { } remove { } }
    }
    
    public class RelayCommand<T> : ICommand
    {
        private readonly System.Func<T, Task> _executeAsync;
        private readonly System.Action<T> _execute;

        public RelayCommand(System.Func<T, Task> executeAsync)
        {
            _executeAsync = executeAsync;
        }

        public RelayCommand(System.Action<T> execute)
        {
            _execute = execute;
        }

        public bool CanExecute(object parameter) => true;

        public async void Execute(object parameter)
        {
            try
            {
                if (_executeAsync != null)
                    await _executeAsync((T)parameter);
                else
                    _execute?.Invoke((T)parameter);
            }
            catch (Exception ex)
            {
                System.Diagnostics.Debug.WriteLine($"Command execution error: {ex.Message}");
            }
        }

        public event System.EventHandler CanExecuteChanged { add { } remove { } }
    }
}