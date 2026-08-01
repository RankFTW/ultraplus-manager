using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Runtime.CompilerServices;
using System.Threading.Tasks;
using System.Windows.Input;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using UltraPlusModManager.Models;
using UltraPlusModManager.Services;
using UltraPlusModManager.Data;
using Microsoft.UI.Dispatching;
using System.Management;

namespace UltraPlusModManager.ViewModels
{
    public class MainViewModel : INotifyPropertyChanged
    {
        private readonly GameDetectionService _gameDetectionService;
        private readonly EmbeddedModService _modService;
        private readonly ConfigService _configService;
        private readonly ThemeService _themeService;
        private readonly PresetSharingService _sharingService;

        private readonly DataPersistenceService _dataService;
        private readonly GuidanceService _guidanceService;
        private readonly UpdateService _updateService;
        private readonly ThumbnailSyncService _thumbnailSyncService;
        private readonly UE4SSUpdateService _ue4ssUpdateService;
        private readonly DispatcherTimer _statusTimer;
        private FileSystemWatcher _configWatcher;
        private Game _selectedGame;
        private bool _isLoading;
        private bool _showDefaults;
        private bool _showPerformanceCost;
        private bool _showCategories;
        private bool _hideDescriptions;
        private bool _stickyConfigHeaderEnabled = true;
        private bool _isGameSidebarVisible = true;
        private bool _isCompactConfigLayout;
        private bool _responsiveCompactLayoutSuggested;
        private string _configViewMode = "Compact";
        private bool _isAddonsCollapsed = true;
        private string _searchText = string.Empty;
        private string _configSearchText = string.Empty;
        private string _configSearchSummary = string.Empty;
        private bool _hasNoConfigSearchResults;
        private readonly HashSet<string> _collapsedConfigCategories = new(StringComparer.OrdinalIgnoreCase);
        private ObservableCollection<Game> _allGames = new();
        private bool? _hasNvidiaGpu;
        private int _addonLoadVersion;

        public ConfigService ConfigService => _configService;
        
        public bool ShowCategories
        {
            get => _showCategories;
            set
            {
                _showCategories = value;
                OnPropertyChanged();
                ForceLoadConfig();
                
                var preferences = _dataService.LoadData<UserPreferences>("preferences.json");
                preferences.ShowCategories = value;
                _dataService.SaveData("preferences.json", preferences);
            }
        }
        
        public bool HideDescriptions
        {
            get => _hideDescriptions;
            set
            {
                _hideDescriptions = value;
                OnPropertyChanged();
                OnPropertyChanged(nameof(HideConfigDescriptions));
                OnPropertyChanged(nameof(ShowConfigDescriptionTooltips));
            }
        }

        public bool StickyConfigHeaderEnabled
        {
            get => _stickyConfigHeaderEnabled;
            set
            {
                if (_stickyConfigHeaderEnabled == value) return;

                _stickyConfigHeaderEnabled = value;
                OnPropertyChanged();

                var preferences = _dataService.LoadData<UserPreferences>("preferences.json");
                preferences.StickyConfigHeaderEnabled = value;
                _dataService.SaveData("preferences.json", preferences);
            }
        }

        public bool IsGameSidebarVisible
        {
            get => _isGameSidebarVisible;
            set
            {
                if (_isGameSidebarVisible == value) return;

                _isGameSidebarVisible = value;
                OnPropertyChanged();

                try
                {
                    var preferences = _dataService.LoadData<UserPreferences>("preferences.json");
                    preferences.GameSidebarVisible = value;
                    _dataService.SaveData("preferences.json", preferences);
                }
                catch (Exception ex)
                {
                    Debug.WriteLine($"Unable to save game sidebar preference: {ex.Message}");
                }
            }
        }

        /// <summary>
        /// Uses denser configuration rows when the effective window height is constrained by a
        /// smaller display or Windows scaling. This does not overwrite the saved display preferences.
        /// </summary>
        public bool IsCompactConfigLayout
        {
            get => _isCompactConfigLayout;
            private set
            {
                if (_isCompactConfigLayout == value) return;
                _isCompactConfigLayout = value;
                OnPropertyChanged();
                OnPropertyChanged(nameof(HideConfigDescriptions));
                OnPropertyChanged(nameof(ShowConfigDescriptionTooltips));
                OnPropertyChanged(nameof(ConfigDescriptionMaxLines));
                OnPropertyChanged(nameof(ConfigDescriptionTextTrimming));
                OnPropertyChanged(nameof(ConfigSectionPadding));
                OnPropertyChanged(nameof(ConfigToolbarMargin));
                OnPropertyChanged(nameof(ConfigCategoryMargin));
                OnPropertyChanged(nameof(ConfigSettingMargin));
                OnPropertyChanged(nameof(ConfigSettingPadding));
                OnPropertyChanged(nameof(ConfigControlMinHeight));
            }
        }

        public bool HideConfigDescriptions => HideDescriptions;
        public bool ShowConfigDescriptionTooltips => HideDescriptions || IsCompactConfigLayout;
        public int ConfigDescriptionMaxLines => IsCompactConfigLayout ? 1 : 0;
        public TextTrimming ConfigDescriptionTextTrimming => IsCompactConfigLayout ? TextTrimming.CharacterEllipsis : TextTrimming.None;
        public Thickness ConfigSectionPadding => IsCompactConfigLayout ? new Thickness(12) : new Thickness(16);
        public Thickness ConfigToolbarMargin => IsCompactConfigLayout ? new Thickness(0, 0, 0, 8) : new Thickness(0, 0, 0, 15);
        public Thickness ConfigCategoryMargin => IsCompactConfigLayout ? new Thickness(0, 8, 0, 4) : new Thickness(0, 15, 0, 8);
        public Thickness ConfigSettingMargin => IsCompactConfigLayout ? new Thickness(0, 0, 0, 3) : new Thickness(0, 0, 0, 6);
        public Thickness ConfigSettingPadding => IsCompactConfigLayout ? new Thickness(8, 5, 8, 5) : new Thickness(10);
        public double ConfigControlMinHeight => IsCompactConfigLayout ? 28 : 32;

        public bool IsAutoConfigView => _configViewMode == "Auto";
        public bool IsFullConfigView => _configViewMode == "Full";
        public bool IsCompactConfigView => _configViewMode == "Compact";

        public void SetConfigViewMode(string mode)
        {
            var normalizedMode = mode is "Full" or "Compact" ? mode : "Auto";
            if (_configViewMode == normalizedMode) return;

            _configViewMode = normalizedMode;
            OnPropertyChanged(nameof(IsAutoConfigView));
            OnPropertyChanged(nameof(IsFullConfigView));
            OnPropertyChanged(nameof(IsCompactConfigView));

            var preferences = _dataService.LoadData<UserPreferences>("preferences.json");
            preferences.ConfigViewMode = normalizedMode;
            _dataService.SaveData("preferences.json", preferences);
            ApplyConfigViewMode();
        }

        public void UpdateResponsiveConfigLayout(bool compactSuggested)
        {
            _responsiveCompactLayoutSuggested = compactSuggested;
            ApplyConfigViewMode();
        }

        private void ApplyConfigViewMode()
        {
            IsCompactConfigLayout = _configViewMode switch
            {
                "Compact" => true,
                "Full" => false,
                _ => _responsiveCompactLayoutSuggested
            };
        }
        
        public double AppFontSize { get; set; } = 14;
        public bool IsFontSize10 => AppFontSize == 10;
        public bool IsFontSize12 => AppFontSize == 12;
        public bool IsFontSize14 => AppFontSize == 14;
        public bool IsFontSize16 => AppFontSize == 16;
        public bool IsFontSize18 => AppFontSize == 18;
        public bool IsFontSize20 => AppFontSize == 20;

        public void SetAppFontSize(double fontSize)
        {
            fontSize = Math.Clamp(fontSize, 10, 20);
            if (Math.Abs(AppFontSize - fontSize) < 0.01) return;

            AppFontSize = fontSize;
            NotifyFontSizeChanged();

            var preferences = _dataService.LoadData<UserPreferences>("preferences.json");
            preferences.FontSize = fontSize;
            _dataService.SaveData("preferences.json", preferences);
        }

        private void NotifyFontSizeChanged()
        {
            OnPropertyChanged(nameof(AppFontSize));
            OnPropertyChanged(nameof(IsFontSize10));
            OnPropertyChanged(nameof(IsFontSize12));
            OnPropertyChanged(nameof(IsFontSize14));
            OnPropertyChanged(nameof(IsFontSize16));
            OnPropertyChanged(nameof(IsFontSize18));
            OnPropertyChanged(nameof(IsFontSize20));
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
        public string ConfigSearchText
        {
            get => _configSearchText;
            set
            {
                if (_configSearchText == value) return;
                _configSearchText = value ?? string.Empty;
                OnPropertyChanged();
                RebuildConfigCategoryGroups();
            }
        }

        public string ConfigSearchSummary
        {
            get => _configSearchSummary;
            private set
            {
                if (_configSearchSummary == value) return;
                _configSearchSummary = value;
                OnPropertyChanged();
            }
        }

        public bool HasNoConfigSearchResults
        {
            get => _hasNoConfigSearchResults;
            private set
            {
                if (_hasNoConfigSearchResults == value) return;
                _hasNoConfigSearchResults = value;
                OnPropertyChanged();
            }
        }
        
        // Path resolution issues from game detection
        private bool _hasPathIssues;
        private string _pathIssuesSummary;
        
        /// <summary>
        /// Whether any path resolution issues were encountered during game detection.
        /// </summary>
        public bool HasPathIssues
        {
            get => _hasPathIssues;
            private set
            {
                _hasPathIssues = value;
                OnPropertyChanged();
            }
        }
        
        /// <summary>
        /// Summary of path resolution issues for display to the user.
        /// </summary>
        public string PathIssuesSummary
        {
            get => _pathIssuesSummary;
            private set
            {
                _pathIssuesSummary = value;
                OnPropertyChanged();
            }
        }
        
        /// <summary>
        /// Gets the path resolution log from the game detection service.
        /// </summary>
        public PathResolutionLog PathLog => _gameDetectionService.PathLog;
        
        /// <summary>
        /// Raised after a preset is applied, with the first changed setting that is currently visible.
        /// The View handles bringing that setting into view.
        /// </summary>
        public event Action<ConfigSetting> ScrollToSettingRequested;

        public ObservableCollection<ConfigSetting> ConfigSettings { get; } = new();
        public ObservableCollection<ConfigSetting> StandardSettings { get; } = new();
        public ObservableCollection<ConfigCategoryGroup> StandardConfigCategories { get; } = new();
        public ObservableCollection<string> AvailableConfigCategories { get; } = new();
        public ObservableCollection<GameAddon> Addons { get; } = new();
        public ObservableCollection<string> AvailablePresets { get; } = new();

        
        public Game SelectedGame
        {
            get => _selectedGame;
            set
            {
                var selectedGameChanged = !string.Equals(
                    _selectedGame?.Name,
                    value?.Name,
                    StringComparison.OrdinalIgnoreCase);

                StopConfigWatcher();
                _selectedGame = value;
                OnPropertyChanged();
                OnPropertyChanged(nameof(IsGameSelected));
                OnPropertyChanged(nameof(CanInstall));
                OnPropertyChanged(nameof(CanUpdate));
                OnPropertyChanged(nameof(ShowConfig));
                OnPropertyChanged(nameof(ShowKeybindsButton));
                OnPropertyChanged(nameof(ShowRayReconstructionButton));
                ForceLoadConfig();
                _ = LoadAddonsAsync();
                _ = LoadAvailableVersions();

                if (selectedGameChanged && value != null)
                {
                    TrySaveLastSelectedGame(value.Name);
                }
            }
        }

        private void TrySaveLastSelectedGame(string gameKey)
        {
            try
            {
                var preferences = _dataService.LoadData<UserPreferences>("preferences.json");
                preferences.LastSelectedGameKey = gameKey;
                preferences.DefaultGameKey = null;
                _dataService.SaveData("preferences.json", preferences);
            }
            catch (Exception ex)
            {
                Debug.WriteLine($"Unable to save last selected game: {ex.Message}");
            }
        }

        public bool IsGameSelected => SelectedGame != null;
        public Visibility CanInstall => SelectedGame != null && !SelectedGame.HasUltraPlus ? Visibility.Visible : Visibility.Collapsed;
        public Visibility CanUpdate => SelectedGame != null && SelectedGame.HasUltraPlus ? Visibility.Visible : Visibility.Collapsed;
        public Visibility ShowConfig
        {
            get => SelectedGame?.HasUltraPlus == true
                ? Visibility.Visible
                : Visibility.Collapsed;
        }
        public Visibility ShowKeybindsButton
        {
            get
            {
                if (SelectedGame?.HasUltraPlus != true) return Visibility.Collapsed;
                var configPath = SelectedGame.GetConfigPath();
                if (configPath == null) return Visibility.Collapsed;
                var keybindsPath = Path.Combine(Path.GetDirectoryName(configPath), "keybinds.ini");
                return File.Exists(keybindsPath) ? Visibility.Visible : Visibility.Collapsed;
            }
        }
        
        public Visibility ShowRayReconstructionButton
        {
            get
            {
                if (SelectedGame == null) return Visibility.Collapsed;
                if (!HasNvidiaGpu()) return Visibility.Collapsed;
                if (!ConfigSettings.Any(s => s.Key.Contains("Denoiser", StringComparison.OrdinalIgnoreCase) || 
                                             s.Key.Contains("RayReconstruction", StringComparison.OrdinalIgnoreCase))) 
                    return Visibility.Collapsed;
                
                try
                {
                    var dllDir = GamePathService.FindDlssDllDirectory(SelectedGame);
                    if (dllDir == null) return Visibility.Collapsed;
                    
                    var targetPath = Path.Combine(dllDir, "nvngx_dlssd.dll");
                    return !File.Exists(targetPath) ? Visibility.Visible : Visibility.Collapsed;
                }
                catch
                {
                    return Visibility.Collapsed;
                }
            }
        }
        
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
        
        public bool ShowPerformanceCost
        {
            get => _showPerformanceCost;
            set
            {
                _showPerformanceCost = value;
                OnPropertyChanged();
                
                // Update all settings
                foreach (var setting in ConfigSettings)
                {
                    setting.ShowPerformanceCost = value;
                }
                
                // Save preference
                var preferences = _dataService.LoadData<UserPreferences>("preferences.json");
                preferences.ShowPerformanceCost = value;
                _dataService.SaveData("preferences.json", preferences);
            }
        }
        
        public bool IsAddonsCollapsed
        {
            get => _isAddonsCollapsed;
            set
            {
                if (_isAddonsCollapsed == value) return;
                _isAddonsCollapsed = value;
                OnPropertyChanged();
                OnPropertyChanged(nameof(AddonsChevronGlyph));

                // Persist the expanded/collapsed state across sessions
                var preferences = _dataService.LoadData<UserPreferences>("preferences.json");
                preferences.AddonsExpanded = !value;
                _dataService.SaveData("preferences.json", preferences);
            }
        }

        public string AddonsChevronGlyph => IsAddonsCollapsed ? "\uE76C" : "\uE70D";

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
        public ICommand OverrideGamePathCommand { get; }
        public ICommand RemoveManualOverrideCommand { get; }
        public ICommand CaptureFullConfigScreenshotCommand { get; }
        public ICommand CaptureCompactConfigScreenshotCommand { get; }
        public ICommand ExportConfigTableCommand { get; }
        public ICommand ToggleAddonsCommand { get; }
        public ICommand InstallRayReconstructionCommand { get; }
        public ICommand UpdateUE4SSCommand { get; }
        public ICommand SavePresetCommand { get; }
        public ICommand DeletePresetCommand { get; }
        public ICommand ToggleConfigCategoryCommand { get; }
        public ICommand CollapseAllConfigCategoriesCommand { get; }
        public ICommand ExpandAllConfigCategoriesCommand { get; }

        public ICommand LaunchGameCommand { get; }

        public ICommand RefreshConfigCommand { get; }
        public ICommand ForceRefreshConfigCommand { get; }
        public ICommand CheckGameDataUpdateCommand { get; }
        public ICommand CheckAppUpdateCommand { get; }
        public ICommand ViewChangelogCommand { get; }
        public ICommand ShowOverlayCommand { get; }

        public void SelectRunningGame()
        {
            try
            {
                var runningProcesses = Process.GetProcesses().Select(p => p.ProcessName).ToHashSet(StringComparer.OrdinalIgnoreCase);
                var runningGame = _allGames.FirstOrDefault(g => 
                {
                    var exePath = g.GetExecutablePath();
                    return !string.IsNullOrEmpty(exePath) && runningProcesses.Contains(Path.GetFileNameWithoutExtension(exePath));
                });
                
                if (runningGame != null)
                {
                    SelectedGame = runningGame;
                }
            }
            catch (Exception ex)
            {
                System.Diagnostics.Debug.WriteLine($"Error detecting running game: {ex.Message}");
            }
        }

        public async Task OpenKeybindsDialog(Microsoft.UI.Xaml.XamlRoot xamlRoot)
        {
            if (SelectedGame?.HasUltraPlus != true) return;
            
            var configPath = SelectedGame.GetConfigPath();
            if (configPath == null) return;
            
            var keybinds = _configService.LoadKeybinds(configPath);
            var stackPanel = new StackPanel { Spacing = 12 };
            
            var modifiers = new[] { "None", "ALT", "CTRL", "SHIFT" };
            var keys = new[] { "F1", "F2", "F3", "F4", "F5", "F6", "F7", "F8", "F9", "F10", "F11", "F12",
                "A", "B", "C", "D", "E", "F", "G", "H", "I", "J", "K", "L", "M", "N", "O", "P", "Q", "R", "S", "T", "U", "V", "W", "X", "Y", "Z",
                "ZERO", "ONE", "TWO", "THREE", "FOUR", "FIVE", "SIX", "SEVEN", "EIGHT", "NINE",
                "SPACE", "RETURN", "BACKSPACE", "TAB", "ESCAPE", "DELETE", "INSERT" };
            
            foreach (var keybind in keybinds)
            {
                var parts = keybind.Key.Split('+');
                var modifier = parts.Length == 2 ? parts[0] : "None";
                var key = parts.Length == 2 ? parts[1] : parts[0];
                
                var grid = new Grid { ColumnSpacing = 8 };
                grid.ColumnDefinitions.Add(new Microsoft.UI.Xaml.Controls.ColumnDefinition { Width = new Microsoft.UI.Xaml.GridLength(1, Microsoft.UI.Xaml.GridUnitType.Star) });
                grid.ColumnDefinitions.Add(new Microsoft.UI.Xaml.Controls.ColumnDefinition { Width = new Microsoft.UI.Xaml.GridLength(100) });
                grid.ColumnDefinitions.Add(new Microsoft.UI.Xaml.Controls.ColumnDefinition { Width = new Microsoft.UI.Xaml.GridLength(100) });
                
                var textBlock = new TextBlock { Text = keybind.Description, VerticalAlignment = Microsoft.UI.Xaml.VerticalAlignment.Center };
                var modifierCombo = new ComboBox { ItemsSource = modifiers, SelectedItem = modifier, Tag = keybind, HorizontalAlignment = Microsoft.UI.Xaml.HorizontalAlignment.Stretch };
                var keyCombo = new ComboBox { ItemsSource = keys, SelectedItem = key, Tag = keybind, HorizontalAlignment = Microsoft.UI.Xaml.HorizontalAlignment.Stretch };
                
                Grid.SetColumn(textBlock, 0);
                Grid.SetColumn(modifierCombo, 1);
                Grid.SetColumn(keyCombo, 2);
                grid.Children.Add(textBlock);
                grid.Children.Add(modifierCombo);
                grid.Children.Add(keyCombo);
                stackPanel.Children.Add(grid);
            }
            
            var dialog = new ContentDialog
            {
                Title = "Configure Keybinds",
                Content = new ScrollViewer { Content = stackPanel, MaxHeight = 400 },
                PrimaryButtonText = "Save",
                CloseButtonText = "Cancel",
                XamlRoot = xamlRoot
            };
            
            var result = await dialog.ShowAsync();
            if (result == ContentDialogResult.Primary)
            {
                foreach (var child in stackPanel.Children)
                {
                    if (child is Grid grid)
                    {
                        var modifierCombo = grid.Children.OfType<ComboBox>().FirstOrDefault();
                        var keyCombo = grid.Children.OfType<ComboBox>().LastOrDefault();
                        if (modifierCombo?.Tag is Keybind kb && keyCombo != null)
                        {
                            var mod = modifierCombo.SelectedItem?.ToString();
                            var key = keyCombo.SelectedItem?.ToString();
                            kb.Key = mod == "None" ? key : $"{mod}+{key}";
                        }
                    }
                }
                await _configService.SaveKeybinds(configPath, keybinds);
            }
        }

        public MainViewModel()
        {
            _gameDetectionService = new GameDetectionService();
            _modService = new EmbeddedModService();
            _configService = new ConfigService();
            _dataService = new DataPersistenceService();
            _themeService = new ThemeService(_dataService);
            _sharingService = new PresetSharingService();

            _guidanceService = new GuidanceService(_dataService);
            _updateService = new UpdateService();
            _thumbnailSyncService = new ThumbnailSyncService();
            _ue4ssUpdateService = new UE4SSUpdateService();
            _thumbnailSyncService.ThumbnailsUpdated += OnThumbnailsUpdated;
            _updateService.ManifestUpdated += OnManifestUpdated;
            
            // Setup status update timer
            _statusTimer = new DispatcherTimer();
            _statusTimer.Interval = TimeSpan.FromSeconds(2);
            _statusTimer.Tick += (s, e) => UpdateGameStatuses();
            _statusTimer.Start();
            

            
            // Load saved preferences
            var preferences = _dataService.LoadData<UserPreferences>("preferences.json");
            if (string.IsNullOrWhiteSpace(preferences.LastSelectedGameKey)
                && !string.IsNullOrWhiteSpace(preferences.DefaultGameKey))
            {
                preferences.LastSelectedGameKey = preferences.DefaultGameKey;
                preferences.DefaultGameKey = null;
                try
                {
                    _dataService.SaveData("preferences.json", preferences);
                }
                catch (Exception ex)
                {
                    Debug.WriteLine($"Unable to migrate last selected game preference: {ex.Message}");
                }
            }
            _showDefaults = preferences.ShowDefaults;
            _showPerformanceCost = preferences.ShowPerformanceCost;
            _showCategories = preferences.ShowCategories;
            _isAddonsCollapsed = !preferences.AddonsExpanded;
            _hideDescriptions = preferences.HideDescriptions;
            _stickyConfigHeaderEnabled = preferences.StickyConfigHeaderEnabled;
            _isGameSidebarVisible = preferences.GameSidebarVisible;
            _configViewMode = preferences.ConfigViewMode switch
            {
                "Comfortable" => "Full",
                "Auto" or "Full" or "Compact" => preferences.ConfigViewMode,
                _ => "Compact"
            };
            AppFontSize = preferences.FontSize > 0 ? preferences.FontSize : 14;
            
            SettingsViewModel.UpdateAppFontSize = (fontSize) => {
                AppFontSize = fontSize;
                NotifyFontSizeChanged();
            };


            RefreshGamesCommand = new RelayCommand(() => RefreshGames());
            InstallModCommand = new RelayCommand(() => InstallMod());
            UpdateModCommand = new RelayCommand(async () => await UpdateMod());
            UninstallModCommand = new RelayCommand(async () => await UninstallMod());
            OpenConfigCommand = new RelayCommand(() => OpenConfig());
            RestoreDefaultsCommand = new RelayCommand(async () => await RestoreDefaults());
            OpenSettingsCommand = new RelayCommand(() => OpenSettings());
            InstallAddonCommand = new RelayCommand<GameAddon>(async (addon) => await InstallAddon(addon));
            UninstallAddonCommand = new RelayCommand<GameAddon>(async (addon) => await UninstallAddon(addon));
            DownloadAddonCommand = new RelayCommand<GameAddon>(async (addon) => await DownloadAddon(addon));
            AddManualGameCommand = new RelayCommand(async () => await AddManualGame());
            SelectGameExeCommand = new RelayCommand<string>(async (gameName) => await SelectGameExe(gameName));
            OverrideGamePathCommand = new RelayCommand<Game>(async (game) => await OverrideGamePath(game));
            RemoveManualOverrideCommand = new RelayCommand<Game>(async (game) => await RemoveManualOverride(game));
            CaptureFullConfigScreenshotCommand = new RelayCommand<FrameworkElement>(async (element) => await CaptureConfigScreenshot(element, false));
            CaptureCompactConfigScreenshotCommand = new RelayCommand(async () => await CaptureConfigScreenshot(null, true));
            ExportConfigTableCommand = new RelayCommand(async () => await ExportConfigTable());
            SavePresetCommand = new RelayCommand(async () => await SavePreset());
            DeletePresetCommand = new RelayCommand<string>(async (presetName) => await DeletePreset(presetName));
            ToggleConfigCategoryCommand = new RelayCommand<ConfigCategoryGroup>(ToggleConfigCategory);
            CollapseAllConfigCategoriesCommand = new RelayCommand(() => SetAllConfigCategoriesCollapsed(true));
            ExpandAllConfigCategoriesCommand = new RelayCommand(() => SetAllConfigCategoriesCollapsed(false));

            LaunchGameCommand = new RelayCommand(() => LaunchGame());
            RefreshConfigCommand = new RelayCommand(() => LoadConfig());
            ForceRefreshConfigCommand = new RelayCommand(() => ForceLoadConfig());
            CheckGameDataUpdateCommand = new RelayCommand(async () => await CheckGameDataUpdate());
            CheckAppUpdateCommand = new RelayCommand(async () => await CheckAppUpdate());
            ToggleAddonsCommand = new RelayCommand(() => IsAddonsCollapsed = !IsAddonsCollapsed);
            ViewChangelogCommand = new RelayCommand(async () => await ViewChangelog());
            InstallRayReconstructionCommand = new RelayCommand(async () => await InstallRayReconstruction());
            UpdateUE4SSCommand = new RelayCommand(async () => await UpdateUE4SS());
            ShowOverlayCommand = new RelayCommand(() => ShowOverlay());

            // Note: Fire-and-forget patterns removed - initialization is now handled by AppInitializer
            // The following operations are performed during app startup:
            // - UpdateService.UpdateManifests() - handled in Network phase
            // - CheckAppUpdateSilently() - can be triggered manually via command
            // - CheckGameDataUpdateSilently() - can be triggered manually via command

            RefreshGames();
        }
        
        /// <summary>
        /// Gets whether the ViewModel has been initialized.
        /// </summary>
        public bool IsInitialized { get; private set; }
        
        /// <summary>
        /// Initializes the ViewModel asynchronously.
        /// This method should be called after construction to perform async initialization.
        /// </summary>
        public async Task InitializeAsync()
        {
            if (IsInitialized)
                return;
                
            try
            {
                // Perform any async initialization that was previously fire-and-forget
                // These are now optional background operations that don't block startup
                await Task.Run(async () =>
                {
                    try { await CheckAppUpdateSilently(); }
                    catch (Exception ex) { System.Diagnostics.Debug.WriteLine($"App update check error: {ex.Message}"); }
                });
                
                await Task.Run(async () =>
                {
                    try { await CheckGameDataUpdateSilently(); }
                    catch (Exception ex) { System.Diagnostics.Debug.WriteLine($"Game data update check error: {ex.Message}"); }
                });
                
                // Check for description overrides update (Requirements 1.2, 1.3)
                await Task.Run(async () =>
                {
                    try { await CheckDescriptionOverridesUpdateSilently(); }
                    catch (Exception ex) { System.Diagnostics.Debug.WriteLine($"Description overrides update check error: {ex.Message}"); }
                });
                
                // Check for UI categories update (Requirements 1.2, 1.3)
                await Task.Run(async () =>
                {
                    try { await CheckForUiCategoriesUpdateAsync(); }
                    catch (Exception ex) { System.Diagnostics.Debug.WriteLine($"UI categories update check error: {ex.Message}"); }
                });
                
                // Check for FAQ update
                await Task.Run(async () =>
                {
                    try { await CheckForFaqUpdateSilently(); }
                    catch (Exception ex) { System.Diagnostics.Debug.WriteLine($"FAQ update check error: {ex.Message}"); }
                });
                
                // Check all games for available mod/addon updates so green dots appear in the game list
                await Task.Run(async () =>
                {
                    try
                    {
                        App.MainWindow?.DispatcherQueue?.TryEnqueue(Microsoft.UI.Dispatching.DispatcherQueuePriority.Low, () =>
                        {
                            _ = CheckAllGameVersionsAsync();
                        });
                    }
                    catch (Exception ex) { System.Diagnostics.Debug.WriteLine($"All game version check error: {ex.Message}"); }
                });
            }
            finally
            {
                IsInitialized = true;
            }
        }
        
        private void UpdateGameStatuses()
        {
            if (SelectedGame != null)
            {
                SelectedGame.UpdateStatus();
            }
        }
        
        /// <summary>
        /// Syncs thumbnails in the background without blocking the UI.
        /// Exceptions are logged but do not propagate.
        /// </summary>
        private async void SyncThumbnailsInBackground()
        {
            try
            {
                await _thumbnailSyncService.SyncMissingThumbnailsAsync(_allGames);
            }
            catch (Exception ex)
            {
                System.Diagnostics.Debug.WriteLine($"Thumbnail sync error: {ex.Message}");
            }
        }
        
        /// <summary>
        /// Shows a game detection error dialog without blocking the calling code.
        /// </summary>
        private async void ShowGameDetectionErrorDialog(string errorMessage)
        {
            try
            {
                if (App.MainWindow?.Content?.XamlRoot == null)
                    return;
                    
                var dialog = new Microsoft.UI.Xaml.Controls.ContentDialog()
                {
                    Title = "Game Detection Error",
                    Content = $"An error occurred while detecting games: {errorMessage}",
                    CloseButtonText = "OK",
                    XamlRoot = App.MainWindow.Content.XamlRoot
                };
                await dialog.ShowAsync();
            }
            catch (Exception ex)
            {
                System.Diagnostics.Debug.WriteLine($"Error showing dialog: {ex.Message}");
            }
        }
        
        /// <summary>
        /// Updates the path issue status properties based on the game detection service's path log.
        /// </summary>
        private void UpdatePathIssueStatus()
        {
            var pathLog = _gameDetectionService.PathLog;
            HasPathIssues = pathLog.HasIssues;
            PathIssuesSummary = pathLog.GetUserMessage();
            
            // Log path issues for debugging
            if (HasPathIssues)
            {
                System.Diagnostics.Debug.WriteLine($"Path resolution issues detected: {pathLog.Count}");
                System.Diagnostics.Debug.WriteLine(pathLog.GetSummary());
            }
        }
        
        /// <summary>
        /// Shows a dialog with path resolution issues to the user.
        /// </summary>
        public async Task ShowPathIssuesDialogAsync()
        {
            if (!HasPathIssues || App.MainWindow?.Content?.XamlRoot == null)
                return;
                
            try
            {
                var dialog = new ContentDialog()
                {
                    Title = "Path Detection Issues",
                    Content = PathIssuesSummary + "\n\nThese games may not appear in the list or may not work correctly. " +
                              "This can happen when game folders use symlinks or junctions that point to invalid locations.",
                    CloseButtonText = "OK",
                    XamlRoot = App.MainWindow.Content.XamlRoot
                };
                await dialog.ShowAsync();
            }
            catch (Exception ex)
            {
                System.Diagnostics.Debug.WriteLine($"Error showing path issues dialog: {ex.Message}");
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

        private void StartConfigWatcher()
        {
            StopConfigWatcher();

            if (SelectedGame?.HasUltraPlus != true) return;

            var configPath = SelectedGame.GetConfigPath();
            if (configPath == null || !File.Exists(configPath)) return;

            var enableKeybinds = ConfigSettings.FirstOrDefault(s => s.Key == "EnableKeybinds");
            if (enableKeybinds?.Value?.ToLower() != "on") return;

            try
            {
                _configWatcher = new FileSystemWatcher
                {
                    Path = Path.GetDirectoryName(configPath),
                    Filter = Path.GetFileName(configPath),
                    NotifyFilter = NotifyFilters.LastWrite
                };

                _configWatcher.Changed += async (s, e) =>
                {
                    await Task.Delay(100);
                    App.MainWindow.DispatcherQueue.TryEnqueue(() => LoadConfig());
                };

                _configWatcher.EnableRaisingEvents = true;
            }
            catch (Exception ex)
            {
                System.Diagnostics.Debug.WriteLine($"Config watcher error: {ex.Message}");
            }
        }

        private void StopConfigWatcher()
        {
            if (_configWatcher != null)
            {
                _configWatcher.EnableRaisingEvents = false;
                _configWatcher.Dispose();
                _configWatcher = null;
            }
        }

        private void RefreshGames()
        {
            IsLoading = true;
            
            // Store current selection for preservation
            var previouslySelectedGameName = SelectedGame?.Name;
            
            try
            {
                GameDatabase.ReloadGameData();
                
                var detectionResult = _gameDetectionService.DetectGamesWithNotFound();
                _allGames.Clear();
                NotDetectedGames.Clear();
                
                foreach (var game in detectionResult.DetectedGames.OrderBy(g => g.DisplayName))
                {
                    _allGames.Add(game);
                }
                
                FilterGames();
                
                var detectedGameKeys = _allGames.Select(g => g.Name).ToHashSet();
                foreach (var gameName in detectionResult.NotDetectedGames)
                {
                    if (!detectedGameKeys.Contains(gameName))
                        NotDetectedGames.Add(gameName);
                }
                
                // Try to restore previous selection first
                bool selectionRestored = false;
                if (!string.IsNullOrEmpty(previouslySelectedGameName))
                {
                    var previousGame = _allGames.FirstOrDefault(g => g.Name.Equals(previouslySelectedGameName, StringComparison.OrdinalIgnoreCase));
                    if (previousGame != null)
                    {
                        SelectedGame = previousGame;
                        selectionRestored = true;
                    }
                }
                
                // Fall back to the last game selected in the previous app session.
                if (!selectionRestored)
                {
                    try
                    {
                        var preferences = _dataService.LoadData<Models.UserPreferences>("preferences.json");
                        Game lastSelectedGame = null;
                        if (!string.IsNullOrEmpty(preferences.LastSelectedGameKey))
                        {
                            lastSelectedGame = _allGames.FirstOrDefault(g =>
                                g.Name.Equals(preferences.LastSelectedGameKey, StringComparison.OrdinalIgnoreCase)
                                || g.DisplayName.Equals(preferences.LastSelectedGameKey, StringComparison.OrdinalIgnoreCase));
                            if (lastSelectedGame != null)
                            {
                                SelectedGame = lastSelectedGame;
                            }
                        }

                        if (lastSelectedGame == null && _allGames.Any())
                        {
                            SelectedGame = _allGames.FirstOrDefault(g => g.HasUltraPlus) ?? _allGames.First();
                        }
                    }
                    catch (Exception ex)
                {
                    System.Diagnostics.Debug.WriteLine($"Error restoring last selected game: {ex.Message}");
                    // Fallback to first game if available
                    if (_allGames.Any())
                    {
                        SelectedGame = _allGames.First();
                    }
                }
                } // End of if (!selectionRestored)
                
                // Sync missing thumbnails after games are loaded (non-blocking background operation)
                // Note: Initial thumbnail sync is handled by AppInitializer during startup
                // This handles any new games detected after initial load
                SyncThumbnailsInBackground();
                
                // Check for path resolution issues and update UI
                UpdatePathIssueStatus();
                
                // Check all games for available updates in the background
                _ = CheckAllGameVersionsAsync();
            }
            catch (Exception ex)
            {
                System.Diagnostics.Debug.WriteLine($"Error during game refresh: {ex.Message}");
                // Show error to user for critical failures
                ShowGameDetectionErrorDialog(ex.Message);
            }
            finally
            {
                IsLoading = false;
            }
        }

        private async void InstallMod()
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
                        var (hasPak, hasUE4SS, _) = _gameDetectionService.CheckUltraPlusComponents(SelectedGame.Path, SelectedGame.Config, SelectedGame.Platform, SelectedGame.Name);
                        SelectedGame.UpdateUltraPlusStatus(hasPak, hasUE4SS);
                        
                        OnPropertyChanged(nameof(SelectedGame));
                        OnPropertyChanged(nameof(CanInstall));
                        OnPropertyChanged(nameof(CanUpdate));
                        OnPropertyChanged(nameof(ShowConfig));
                        OnPropertyChanged(nameof(ShowKeybindsButton));
                        LoadConfig();
                        await LoadAvailableVersions();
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
                    var (hasPak, hasUE4SS, _) = _gameDetectionService.CheckUltraPlusComponents(SelectedGame.Path, SelectedGame.Config, SelectedGame.Platform, SelectedGame.Name);
                    SelectedGame.UpdateUltraPlusStatus(hasPak, hasUE4SS);
                    
                    // Refresh UI properties
                    OnPropertyChanged(nameof(SelectedGame));
                    OnPropertyChanged(nameof(CanInstall));
                    OnPropertyChanged(nameof(CanUpdate));
                    OnPropertyChanged(nameof(ShowConfig));
                    
                    // Reload configuration
                    LoadConfig();
                    await LoadAvailableVersions();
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
                    var (hasPak, hasUE4SS, _) = _gameDetectionService.CheckUltraPlusComponents(SelectedGame.Path, SelectedGame.Config, SelectedGame.Platform, SelectedGame.Name);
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
                            if (_configService.UpdateExistingSettings(ConfigSettings.ToList(), configPath, SelectedGame))
                            {
                                LoadPresets(configPath);
                                RebuildConfigCategoryGroups();
                                return;
                            }
                            // New settings detected, fall through to full reload
                        }
                        
                        // Full load for first time or when no settings exist
                        ConfigSettings.Clear();
                        StandardSettings.Clear();
                        AvailablePresets.Clear();
                        
                        var settings = _configService.LoadConfig(configPath, SelectedGame);
                        var categories = _configService.CategorizeSettings(settings);
                        var categoryOrder = categories.Select((c, i) => new { c.Name, Index = i })
                            .GroupBy(x => x.Name)
                            .ToDictionary(g => g.Key, g => g.First().Index);
                        
                        string lastCategory = null;
                        
                        // All settings share one category-driven view.
                        if (_showCategories)
                        {
                            settings = settings.OrderBy(s => categoryOrder.GetValueOrDefault(s.Category, int.MaxValue)).ToList();
                        }
                        else
                        {
                            settings = settings.OrderBy(s => s.Key).ToList();
                        }

                        var enableKeybindsValue = settings
                            .FirstOrDefault(setting => setting.Key == "EnableKeybinds")?.Value;
                        
                        foreach (var setting in settings)
                        {
                            setting.PropertyChanged += Setting_PropertyChanged;
                            setting.ShowDefaults = _showDefaults;
                            setting.ShowPerformanceCost = _showPerformanceCost;
                            setting.ShowKeybindIndicator = KeybindIndicatorPolicy.ShouldShow(
                                enableKeybindsValue,
                                setting.Keybind);
                            ConfigSettings.Add(setting);

                            setting.ShowCategoryHeader = _showCategories && setting.Category != lastCategory;
                            if (setting.ShowCategoryHeader) lastCategory = setting.Category;
                            StandardSettings.Add(setting);
                        }
                        RebuildConfigCategoryGroups();
                        
                        LoadPresets(configPath);
                        OnPropertyChanged(nameof(ShowRayReconstructionButton));
                        StartConfigWatcher();
                    }
                }
                else
                {
                    // Clear settings when no game selected or no UltraPlus
                    ConfigSettings.Clear();
                    StandardSettings.Clear();
                    RebuildConfigCategoryGroups();
                    AvailablePresets.Clear();
                    OnPropertyChanged(nameof(ShowRayReconstructionButton));
                    StopConfigWatcher();
                }
            }
            catch (Exception ex)
            {
                System.Diagnostics.Debug.WriteLine($"Config load error: {ex.Message}");
            }
        }

        private void RebuildConfigCategoryGroups()
        {
            StandardConfigCategories.Clear();
            AvailableConfigCategories.Clear();

            var query = ConfigSearchText.Trim();
            var hasQuery = query.Length > 0;
            bool Matches(ConfigSetting setting) => !hasQuery
                || ContainsSearchText(setting.Key, query)
                || ContainsSearchText(setting.Description, query)
                || ContainsSearchText(setting.Category, query)
                || ContainsSearchText(setting.Value, query);

            AddCategoryGroups(StandardSettings.Where(Matches), StandardConfigCategories, hasQuery);

            foreach (var category in StandardSettings
                         .Select(setting => GetConfigCategoryName(setting.Category))
                         .Distinct(StringComparer.OrdinalIgnoreCase))
            {
                AvailableConfigCategories.Add(category);
            }

            var matchCount = StandardConfigCategories.Sum(group => group.Count);
            ConfigSearchSummary = hasQuery ? $"{matchCount} of {ConfigSettings.Count}" : string.Empty;
            HasNoConfigSearchResults = hasQuery && matchCount == 0;
        }

        private void AddCategoryGroups(
            IEnumerable<ConfigSetting> settings,
            ObservableCollection<ConfigCategoryGroup> target,
            bool searchActive)
        {
            var groupedSettings = _showCategories
                ? settings.GroupBy(setting => GetConfigCategoryName(setting.Category), StringComparer.OrdinalIgnoreCase)
                : settings.GroupBy(_ => string.Empty);

            foreach (var settingGroup in groupedSettings)
            {
                var category = new ConfigCategoryGroup
                {
                    Name = settingGroup.Key,
                    ShowHeader = _showCategories,
                    IsCollapsed = !searchActive && _collapsedConfigCategories.Contains(settingGroup.Key)
                };

                foreach (var setting in settingGroup)
                    category.Settings.Add(setting);

                target.Add(category);
            }
        }

        private static string GetConfigCategoryName(string category) =>
            string.IsNullOrWhiteSpace(category) ? "General" : category;

        private static bool ContainsSearchText(string value, string query) =>
            value?.IndexOf(query, StringComparison.OrdinalIgnoreCase) >= 0;

        private void ToggleConfigCategory(ConfigCategoryGroup category)
        {
            if (category == null || !category.ShowHeader) return;
            SetConfigCategoryCollapsed(category.Name, !category.IsCollapsed);
        }

        private void SetConfigCategoryCollapsed(string categoryName, bool collapsed)
        {
            if (collapsed)
                _collapsedConfigCategories.Add(categoryName);
            else
                _collapsedConfigCategories.Remove(categoryName);

            foreach (var category in StandardConfigCategories
                         .Where(group => string.Equals(group.Name, categoryName, StringComparison.OrdinalIgnoreCase)))
            {
                category.IsCollapsed = collapsed;
            }
        }

        private void SetAllConfigCategoriesCollapsed(bool collapsed)
        {
            foreach (var category in StandardConfigCategories.Where(group => group.ShowHeader))
            {
                if (collapsed)
                    _collapsedConfigCategories.Add(category.Name);
                else
                    _collapsedConfigCategories.Remove(category.Name);

                category.IsCollapsed = collapsed;
            }
        }

        public void NavigateToConfigCategory(string categoryName)
        {
            if (string.IsNullOrWhiteSpace(categoryName)) return;

            ConfigSearchText = string.Empty;
            SetConfigCategoryCollapsed(categoryName, false);

            var category = StandardConfigCategories.FirstOrDefault(group =>
                string.Equals(group.Name, categoryName, StringComparison.OrdinalIgnoreCase));
            var firstSetting = category?.Settings.FirstOrDefault();
            if (firstSetting != null)
                ScrollToSettingRequested?.Invoke(firstSetting);
        }

        private List<ConfigSetting> GetAllSettings()
        {
            return ConfigSettings.ToList();
        }
        
        private void ForceLoadConfig()
        {
            try
            {
                StopConfigWatcher();
                ConfigSettings.Clear();
                StandardSettings.Clear();
                OnPropertyChanged(nameof(ShowRayReconstructionButton));
                LoadConfig();
            }
            catch (Exception ex)
            {
                System.Diagnostics.Debug.WriteLine($"Force config load error: {ex.Message}");
            }
        }
        
        // Display/apply order for the built-in quality presets. Shared by the preset list and the wizard.
        private static readonly string[] QualityPresetOrder =
        {
            "low", "low_raytracing", "medium", "medium_raytracing", "high", "high_raytracing",
            "veryhigh", "veryhigh_raytracing", "epic", "epic_raytracing"
        };

        private void LoadPresets(string configPath)
        {
            AvailablePresets.Clear();
            AvailablePresets.Add("💾 Save Preset...");
            AvailablePresets.Add("📥 Import Code...");
            var presets = _configService.GetAvailablePresets(configPath, SelectedGame);
            foreach (var preset in presets.OrderBy(p => p.StartsWith("uplus_", StringComparison.OrdinalIgnoreCase) ? -1 : Array.IndexOf(QualityPresetOrder, p.ToLower())))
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
                        foreach (var setting in ConfigSettings)
                            setting.PropertyChanged -= Setting_PropertyChanged;
                        
                        var oldValues = ConfigSettings.ToDictionary(s => s.Key, s => s.Value);
                        var success = _configService.ApplyPreset(configPath, presetName, ConfigSettings.ToList(), SelectedGame);
                        
                        if (success)
                        {
                            await _configService.SaveConfig(configPath, ConfigSettings.ToList());
                            HighlightAndScrollChanges(oldValues);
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
                    catch (Exception ex)
                    {
                        System.Diagnostics.Debug.WriteLine($"Exception during preset application: {ex.Message}");
                    }
                    finally
                    {
                        foreach (var setting in ConfigSettings)
                            setting.PropertyChanged += Setting_PropertyChanged;
                    }
                }
            }
        }

        /// <summary>
        /// Returns the first setting whose value changed in the current display order.
        /// Returns null when no visible setting changed.
        /// </summary>
        private ConfigSetting GetFirstVisibleChangedSetting(IDictionary<string, string> oldValues)
        {
            bool HasChanged(ConfigSetting setting) =>
                oldValues.TryGetValue(setting.Key, out var oldValue) && oldValue != setting.Value;

            return StandardSettings.FirstOrDefault(HasChanged);
        }

        /// <summary>
        /// Highlights every setting whose value differs from the supplied baseline, scrolls to the
        /// first visible change, and clears the highlight after a short delay. Shared by single-preset
        /// and wizard (multi-preset) application so the post-apply feedback behaves identically.
        /// </summary>
        private void HighlightAndScrollChanges(IDictionary<string, string> oldValues)
        {
            foreach (var setting in ConfigSettings)
            {
                if (oldValues.TryGetValue(setting.Key, out var oldValue) && oldValue != setting.Value)
                {
                    setting.IsHighlighted = true;
                    _configService.UpdatePerformanceCost(setting);
                }
            }

            var firstChanged = GetFirstVisibleChangedSetting(oldValues);
            if (firstChanged != null)
            {
                SetConfigCategoryCollapsed(GetConfigCategoryName(firstChanged.Category), false);
                ScrollToSettingRequested?.Invoke(firstChanged);
            }

            var timer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(10) };
            timer.Tick += (s, e) =>
            {
                foreach (var setting in ConfigSettings)
                    setting.IsHighlighted = false;
                timer.Stop();
            };
            timer.Start();
        }

        /// <summary>
        /// Returns the presets the configuration wizard can offer for the selected game:
        /// whether a recommended baseline exists, the ordered list of built-in quality presets,
        /// and every remaining preset that can optionally be applied after quality.
        /// </summary>
        public (bool HasDefaults, List<string> QualityPresets, List<string> OtherPresets) GetWizardPresets()
        {
            var configPath = SelectedGame?.GetConfigPath();
            if (SelectedGame?.HasUltraPlus != true || configPath == null)
                return (false, new List<string>(), new List<string>());

            var presets = _configService.GetAvailablePresets(configPath, SelectedGame);
            var hasDefaults = presets.Any(p => p.Equals(PresetNameAlias.RecommendedDisplayName, StringComparison.OrdinalIgnoreCase));
            var qualityPresets = presets
                .Where(p => QualityPresetOrder.Contains(p.ToLower()))
                .OrderBy(p => Array.IndexOf(QualityPresetOrder, p.ToLower()))
                .ToList();
            var otherPresets = presets
                .Where(p => !p.Equals(PresetNameAlias.RecommendedDisplayName, StringComparison.OrdinalIgnoreCase)
                    && !QualityPresetOrder.Contains(p.ToLower()))
                .OrderBy(p => p, StringComparer.CurrentCultureIgnoreCase)
                .ToList();

            return (hasDefaults, qualityPresets, otherPresets);
        }

        /// <summary>
        /// Returns staged clones of the live settings in the given category (e.g. "U+ Custom" or
        /// "Postprocessing"), in display order. Editing the clones does not affect the live config
        /// until the changed values are applied via <see cref="ApplyWizardConfiguration"/>.
        /// </summary>
        public List<ConfigSetting> GetWizardCategorySettings(string category)
        {
            if (string.IsNullOrEmpty(category))
                return new List<ConfigSetting>();

            return ConfigSettings
                .Where(s => string.Equals(s.Category, category, StringComparison.OrdinalIgnoreCase))
                .Select(s => s.Clone())
                .ToList();
        }

        /// <summary>
        /// Returns true when the selected game's config exposes a setting with the given key,
        /// e.g. "HDR" or "Denoiser".
        /// </summary>
        public bool HasSetting(string key)
        {
            if (string.IsNullOrEmpty(key))
                return false;

            return ConfigSettings.Any(s => string.Equals(s.Key, key, StringComparison.OrdinalIgnoreCase));
        }

        /// <summary>
        /// Returns true when the selected game has a saved default config file that the wizard can
        /// restore, i.e. a full "reset all settings" is possible.
        /// </summary>
        public bool CanResetToDefaults()
        {
            var configPath = SelectedGame?.GetConfigPath();
            if (SelectedGame?.HasUltraPlus != true || configPath == null)
                return false;

            var defaultPath = configPath.Replace(".ini", ".default");
            return System.IO.File.Exists(defaultPath);
        }

        /// <summary>
        /// Applies the configuration wizard's selections. When requested, all settings are first reset
        /// to their saved defaults, then the chosen presets are applied (defaults, then an optional
        /// quality preset, then any selected additional presets), and finally any individual setting
        /// overrides the user changed in the wizard tabs. Saves once and shows the post-apply
        /// highlight/scroll feedback.
        /// </summary>
        public async void ApplyWizardConfiguration(bool resetFirst, IReadOnlyList<string> presetNames, IReadOnlyDictionary<string, string> overrides)
        {
            if (SelectedGame?.HasUltraPlus != true)
                return;

            var configPath = SelectedGame.GetConfigPath();
            if (configPath == null) return;

            var hasPresets = presetNames != null && presetNames.Count > 0;
            var hasOverrides = overrides != null && overrides.Count > 0;
            if (!resetFirst && !hasPresets && !hasOverrides) return;

            // Snapshot the pre-wizard values so the highlight reflects everything the wizard changed,
            // including the reset, regardless of how many steps run.
            var oldValues = ConfigSettings.ToDictionary(s => s.Key, s => s.Value);

            // Reset to defaults first. This rewrites the config file and reloads the settings, so it
            // runs before the subscribe/apply block below operates on the (reloaded) collection.
            var didReset = false;
            if (resetFirst)
            {
                try
                {
                    if (await _modService.RestoreDefaults(SelectedGame))
                    {
                        ForceLoadConfig();
                        didReset = true;
                    }
                }
                catch (Exception ex)
                {
                    System.Diagnostics.Debug.WriteLine($"Wizard: reset to defaults failed: {ex.Message}");
                }
            }

            try
            {
                foreach (var setting in ConfigSettings)
                    setting.PropertyChanged -= Setting_PropertyChanged;

                var changed = false;

                if (hasPresets)
                {
                    foreach (var presetName in presetNames)
                    {
                        if (string.IsNullOrEmpty(presetName)) continue;
                        if (_configService.ApplyPreset(configPath, presetName, ConfigSettings.ToList(), SelectedGame))
                            changed = true;
                        else
                            System.Diagnostics.Debug.WriteLine($"Wizard: failed to apply preset '{presetName}'");
                    }
                }

                // Overrides are applied after presets so the user's individual tweaks take precedence.
                if (hasOverrides && ApplyOverrideValues(overrides))
                    changed = true;

                // Presets/overrides change the in-memory settings and need a save. The reset already
                // wrote the file itself, but we still surface its changes via the highlight.
                if (changed)
                    await _configService.SaveConfig(configPath, ConfigSettings.ToList());

                if (changed || didReset)
                    HighlightAndScrollChanges(oldValues);
            }
            catch (Exception ex)
            {
                System.Diagnostics.Debug.WriteLine($"Exception during wizard configuration application: {ex.Message}");
            }
            finally
            {
                foreach (var setting in ConfigSettings)
                    setting.PropertyChanged += Setting_PropertyChanged;
            }
        }

        /// <summary>
        /// Applies a set of key/value overrides to the live settings, validating each value against
        /// the setting's options and numeric range. Returns true if at least one value was applied.
        /// </summary>
        private bool ApplyOverrideValues(IReadOnlyDictionary<string, string> overrides)
        {
            var anyApplied = false;

            foreach (var kvp in overrides)
            {
                var setting = ConfigSettings.FirstOrDefault(s => s.Key == kvp.Key);
                if (setting == null) continue;

                var value = kvp.Value;

                // Never apply an empty/blank override over a preset value.
                if (string.IsNullOrWhiteSpace(value)) continue;

                if (setting.Type == "numeric")
                {
                    value = ConfigSetting.NormalizeNumericString(value, setting.Step);

                    if (double.TryParse(value, System.Globalization.NumberStyles.Float,
                            System.Globalization.CultureInfo.InvariantCulture, out var numericValue))
                    {
                        if (setting.Min.HasValue && numericValue < setting.Min.Value) continue;
                        if (setting.Max.HasValue && numericValue > setting.Max.Value) continue;
                    }
                }

                if (setting.Options != null && setting.Options.Length > 0 && !setting.Options.Contains(value))
                    continue;

                setting.Value = value;
                anyApplied = true;
            }

            return anyApplied;
        }

        private async Task SavePreset()
        {
            if (SelectedGame?.HasUltraPlus != true) return;
            
            var configPath = SelectedGame.GetConfigPath();
            if (configPath == null) return;

            await _guidanceService.ShowSavePresetGuidanceAsync();

            var inputBox = new TextBox { PlaceholderText = "Enter preset name" };
            var dialog = new ContentDialog
            {
                Title = "Save Preset",
                Content = inputBox,
                PrimaryButtonText = "Save",
                CloseButtonText = "Cancel",
                XamlRoot = App.MainWindow.Content.XamlRoot
            };

            var result = await dialog.ShowAsync();
            if (result == ContentDialogResult.Primary && !string.IsNullOrWhiteSpace(inputBox.Text))
            {
                var presetName = inputBox.Text.Trim();
                if (_configService.SavePreset(configPath, presetName, SelectedGame))
                {
                    LoadPresets(configPath);
                }
                else
                {
                    var errorDialog = new ContentDialog
                    {
                        Title = "Save Failed",
                        Content = "Failed to save preset. Please try again.",
                        CloseButtonText = "OK",
                        XamlRoot = App.MainWindow.Content.XamlRoot
                    };
                    await errorDialog.ShowAsync();
                }
            }
        }

        private async Task DeletePreset(string presetName)
        {
            if (SelectedGame?.HasUltraPlus != true || string.IsNullOrEmpty(presetName)) return;
            
            var configPath = SelectedGame.GetConfigPath();
            if (configPath == null) return;

            if (!_configService.IsCustomPreset(configPath, presetName, SelectedGame))
            {
                var dialog = new ContentDialog
                {
                    Title = "Cannot Delete",
                    Content = "Only custom presets can be deleted. UltraPlus presets are protected.",
                    CloseButtonText = "OK",
                    XamlRoot = App.MainWindow.Content.XamlRoot
                };
                await dialog.ShowAsync();
                return;
            }

            var confirmDialog = new ContentDialog
            {
                Title = "Delete Preset",
                Content = $"Are you sure you want to delete preset '{presetName}'?",
                PrimaryButtonText = "Delete",
                CloseButtonText = "Cancel",
                XamlRoot = App.MainWindow.Content.XamlRoot
            };

            var result = await confirmDialog.ShowAsync();
            if (result == ContentDialogResult.Primary)
            {
                if (_configService.DeletePreset(configPath, presetName, SelectedGame))
                {
                    LoadPresets(configPath);
                }
            }
        }

        public async Task<string> SharePreset()
        {
            if (SelectedGame?.HasUltraPlus != true) return null;
            
            try
            {
                var gameName = SelectedGame.Name ?? "Unknown";
                return await _sharingService.SharePreset(ConfigSettings.ToList(), gameName);
            }
            catch (Exception ex)
            {
                System.Diagnostics.Debug.WriteLine($"Share error: {ex.Message}");
                return null;
            }
        }

        private void ShowOverlay()
        {
            if (SelectedGame?.HasUltraPlus != true) return;
            Views.OverlayWindow.ShowOrCreate(this);
        }

        public async Task<bool> ImportPreset(string code)
        {
            if (SelectedGame?.HasUltraPlus != true || string.IsNullOrWhiteSpace(code)) return false;
            
            try
            {
                var presetValues = await _sharingService.ImportPreset(code);
                
                foreach (var setting in ConfigSettings)
                    setting.PropertyChanged -= Setting_PropertyChanged;
                
                var oldValues = ConfigSettings.ToDictionary(s => s.Key, s => s.Value);
                
                foreach (var kvp in presetValues)
                {
                    var setting = ConfigSettings.FirstOrDefault(s => s.Key == kvp.Key);
                    if (setting == null) continue;
                    
                    if (setting.Options != null && setting.Options.Length > 0)
                    {
                        if (!setting.Options.Contains(kvp.Value)) continue;
                    }
                    
                    if (setting.Type == "numeric")
                    {
                        if (!double.TryParse(kvp.Value, System.Globalization.NumberStyles.Float, 
                            System.Globalization.CultureInfo.InvariantCulture, out var numValue))
                            continue;
                        
                        if (setting.Min.HasValue && numValue < setting.Min.Value) continue;
                        if (setting.Max.HasValue && numValue > setting.Max.Value) continue;
                    }
                    
                    setting.Value = kvp.Value;
                }
                
                var configPath = SelectedGame.GetConfigPath();
                if (configPath != null)
                {
                    await _configService.SaveConfig(configPath, ConfigSettings.ToList());
                }
                
                foreach (var setting in ConfigSettings)
                {
                    if (oldValues.TryGetValue(setting.Key, out var oldValue) && oldValue != setting.Value)
                        setting.IsHighlighted = true;
                }
                
                var timer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(10) };
                timer.Tick += (s, e) =>
                {
                    foreach (var setting in ConfigSettings)
                        setting.IsHighlighted = false;
                    timer.Stop();
                };
                timer.Start();
                
                foreach (var setting in ConfigSettings)
                    setting.PropertyChanged += Setting_PropertyChanged;
                
                return true;
            }
            catch (Exception ex)
            {
                System.Diagnostics.Debug.WriteLine($"Import error: {ex.Message}");
                foreach (var setting in ConfigSettings)
                    setting.PropertyChanged += Setting_PropertyChanged;
                return false;
            }
        }
        
        private async void Setting_PropertyChanged(object sender, PropertyChangedEventArgs e)
        {
            if (e.PropertyName == nameof(ConfigSetting.Value) && SelectedGame?.HasUltraPlus == true)
            {
                var setting = sender as ConfigSetting;

                if (!string.IsNullOrWhiteSpace(ConfigSearchText))
                    RebuildConfigCategoryGroups();
                
                // Update performance cost when value changes
                _configService.UpdatePerformanceCost(setting);
                
                if (setting?.Key == "EnableKeybinds")
                {
                    UpdateKeybindIndicators(setting.Value);

                    if (setting.Value?.ToLower() == "on")
                        StartConfigWatcher();
                    else
                        StopConfigWatcher();
                }

                var configPath = SelectedGame.GetConfigPath();
                if (configPath != null)
                {
                    await _configService.SaveConfig(configPath, ConfigSettings.ToList());
                }
            }
        }

        private void UpdateKeybindIndicators(string enableKeybindsValue)
        {
            foreach (var configSetting in ConfigSettings)
            {
                configSetting.ShowKeybindIndicator = KeybindIndicatorPolicy.ShouldShow(
                    enableKeybindsValue,
                    configSetting.Keybind);
            }
        }
        
        private async Task RestoreDefaults()
        {
            if (SelectedGame?.HasUltraPlus == true)
            {
                foreach (var setting in ConfigSettings)
                    setting.PropertyChanged -= Setting_PropertyChanged;
                
                var success = await _modService.RestoreDefaults(SelectedGame);
                if (success)
                {
                    ForceLoadConfig();
                }
                else
                {
                    foreach (var setting in ConfigSettings)
                        setting.PropertyChanged += Setting_PropertyChanged;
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
                    await LoadAddonsAsync();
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
        
        private async Task LoadAddonsAsync()
        {
            var currentVersion = ++_addonLoadVersion;
            try
            {
                Addons.Clear();
                
                // Reset addon update state on game selection change
                if (SelectedGame != null)
                {
                    SelectedGame.HasAddonUpdateAvailable = false;
                }
                
                if (SelectedGame?.Config?.addons != null)
                {
                    System.Diagnostics.Debug.WriteLine($"Found {SelectedGame.Config.addons.Count} addons for {SelectedGame.Name}");
                    
                    var versionService = new ModVersionService();
                    var allAvailableAddons = await versionService.GetAvailableAddonsAsync(SelectedGame.Name, null, 0);
                    
                    foreach (var addon in SelectedGame.Config.addons)
                    {
                        if (currentVersion != _addonLoadVersion) return;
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
                                    var installedAddon = registry[SelectedGame.Name]
                                        .Where(a => a.Version != null && 
                                                    !string.IsNullOrEmpty(addon.FileName) && 
                                                    ModVersionService.VersionMatchesAddon(a.Version, addon.FileName))
                                        .OrderByDescending(a => a.InstallDate)
                                        .FirstOrDefault();
                                    
                                    if (installedAddon != null)
                                    {
                                        newAddon.IsInstalled = true;
                                        var versionMatch = System.Text.RegularExpressions.Regex.Match(installedAddon.Version, @"v([\d\.]+(?:[-_][\w\d]+)?)");
                                        newAddon.InstalledVersion = versionMatch.Success ? "v" + versionMatch.Groups[1].Value.TrimEnd('.') : "Unknown";
                                    }
                                }
                            }
                            catch (Exception ex) { System.Diagnostics.Debug.WriteLine($"Addon registry error: {ex.Message}"); }
                            
                            // Check for manually installed addons by searching Paks directory
                            if (!newAddon.IsInstalled)
                            {
                                try
                                {
                                    var paksPath = GamePathService.GetPakModsPath(SelectedGame);
                                    if (Directory.Exists(paksPath))
                                    {
                                        var addonFiles = Directory.GetFiles(paksPath, "*.pak")
                                            .Where(f => Path.GetFileName(f).Contains(addon.FileName, StringComparison.OrdinalIgnoreCase))
                                            .ToList();
                                        
                                        if (addonFiles.Any())
                                        {
                                            newAddon.IsInstalled = true;
                                            newAddon.InstalledVersion = "Manual";
                                        }
                                    }
                                }
                                catch (Exception ex) { System.Diagnostics.Debug.WriteLine($"Manual addon detection error: {ex.Message}"); }
                            }
                            
                            // Match available version from batch fetch
                            var latestAddon = allAvailableAddons.FirstOrDefault(a => ModVersionService.MatchesAddonName(a.FileName, SelectedGame.Name, addon.FileName));
                            if (latestAddon != null)
                            {
                                newAddon.AvailableVersion = "v" + latestAddon.Version.TrimEnd('.');
                            }
                            
                            // Use description from manifest if available, otherwise from config
                            if (string.IsNullOrEmpty(newAddon.Description))
                            {
                                var manifestEntry = allAvailableAddons.FirstOrDefault(a => ModVersionService.MatchesAddonName(a.FileName, SelectedGame.Name, addon.FileName));
                                if (manifestEntry != null && !string.IsNullOrEmpty(manifestEntry.Description))
                                {
                                    newAddon.Description = manifestEntry.Description;
                                }
                            }
                            
                            if (currentVersion != _addonLoadVersion) return;
                            Addons.Add(newAddon);
                        }
                    }
                    
                    // Update addon update availability on the game model
                    if (SelectedGame != null)
                    {
                        SelectedGame.HasAddonUpdateAvailable = Addons.Any(a => a.HasVersionMismatch);
                    }
                }
            }
            catch (System.Exception ex)
            {
                System.Diagnostics.Debug.WriteLine($"LoadAddons error: {ex.Message}");
            }
        }
        
        private async Task InstallRayReconstruction()
        {
            if (SelectedGame == null) return;
            
            IsLoading = true;
            try
            {
                await _modService.InstallRayReconstructionDll(SelectedGame);
                OnPropertyChanged(nameof(ShowRayReconstructionButton));
            }
            catch (Exception ex)
            {
                System.Diagnostics.Debug.WriteLine($"Ray Reconstruction install error: {ex.Message}");
            }
            finally
            {
                IsLoading = false;
            }
        }

        /// <summary>
        /// Updates UE4SS.dll for the selected game from the UE4SS experimental-latest
        /// release. Shows a confirmation/warning, a download progress dialog, and a
        /// result message. Only UE4SS.dll is replaced.
        /// </summary>
        private async Task UpdateUE4SS()
        {
            if (SelectedGame?.HasUltraPlusUE4SS != true) return;

            var confirm = new ContentDialog
            {
                Title = "Update UE4SS",
                Content = "This updates UE4SS.dll for this game with the latest experimental build. " +
                          "\n\nThis has not been verified to work with every game. It may improve mod stability. An option to update all games is available on the settings page. To revert, simply install the latest U+ version again." +
                          "\n\nContinue? ",
                PrimaryButtonText = "Update",
                CloseButtonText = "Cancel",
                XamlRoot = App.MainWindow.Content.XamlRoot
            };

            if (await confirm.ShowAsync() != ContentDialogResult.Primary)
                return;

            var cts = new System.Threading.CancellationTokenSource();
            var progressBar = new ProgressBar { Minimum = 0, Maximum = 100, Value = 0, Width = 300, IsIndeterminate = true };
            var statusText = new TextBlock
            {
                Text = "Fetching latest UE4SS build...",
                Margin = new Thickness(0, 8, 0, 0),
                HorizontalAlignment = Microsoft.UI.Xaml.HorizontalAlignment.Center
            };
            var panel = new StackPanel();
            panel.Children.Add(progressBar);
            panel.Children.Add(statusText);

            var progressDialog = new ContentDialog
            {
                Title = "Updating UE4SS",
                Content = panel,
                CloseButtonText = "Cancel",
                XamlRoot = App.MainWindow.Content.XamlRoot
            };
            progressDialog.CloseButtonClick += (s, e) => cts.Cancel();

            var lastUIUpdate = DateTime.MinValue;
            var throttledProgress = new Progress<(long bytesDownloaded, long totalBytes)>(p =>
            {
                var now = DateTime.UtcNow;
                if ((now - lastUIUpdate).TotalMilliseconds < 250) return;
                lastUIUpdate = now;

                if (p.totalBytes > 0)
                {
                    progressBar.IsIndeterminate = false;
                    progressBar.Value = (double)p.bytesDownloaded / p.totalBytes * 100;
                    var downloadedMB = p.bytesDownloaded / (1024.0 * 1024.0);
                    var totalMB = p.totalBytes / (1024.0 * 1024.0);
                    statusText.Text = $"Downloading: {downloadedMB:F1} MB / {totalMB:F1} MB";
                }
            });

            _ = progressDialog.ShowAsync();

            UE4SSUpdateResult result;
            try
            {
                var game = SelectedGame;
                result = await Task.Run(() => _ue4ssUpdateService.UpdateGameAsync(game, null, throttledProgress, cts.Token));
            }
            catch (OperationCanceledException)
            {
                progressDialog.Hide();
                return;
            }
            catch (Exception ex)
            {
                progressDialog.Hide();
                result = new UE4SSUpdateResult { Success = false, Message = ex.Message };
            }

            progressDialog.Hide();

            var resultDialog = new ContentDialog
            {
                Title = result.Success ? "UE4SS Updated" : "Update Failed",
                Content = result.Success
                    ? $"UE4SS was updated successfully for {SelectedGame.DisplayName}."
                    : $"Could not update UE4SS: {result.Message}",
                CloseButtonText = "OK",
                XamlRoot = App.MainWindow.Content.XamlRoot
            };
            await resultDialog.ShowAsync();
        }
        
        private bool HasNvidiaGpu()
        {
            if (_hasNvidiaGpu.HasValue) return _hasNvidiaGpu.Value;
            
            try
            {
                using var searcher = new ManagementObjectSearcher("SELECT Name FROM Win32_VideoController");
                foreach (ManagementObject obj in searcher.Get())
                {
                    var name = obj["Name"]?.ToString();
                    if (name?.Contains("NVIDIA", StringComparison.OrdinalIgnoreCase) == true)
                    {
                        _hasNvidiaGpu = true;
                        return true;
                    }
                }
            }
            catch { }
            _hasNvidiaGpu = false;
            return false;
        }
        private async Task OverrideGamePath(Game game)
        {
            if (game == null) return;
            
            try
            {
                var picker = new Windows.Storage.Pickers.FolderPicker();
                picker.SuggestedStartLocation = Windows.Storage.Pickers.PickerLocationId.ComputerFolder;
                picker.FileTypeFilter.Add("*");
                
                var hwnd = WinRT.Interop.WindowNative.GetWindowHandle(App.MainWindow);
                WinRT.Interop.InitializeWithWindow.Initialize(picker, hwnd);

                var folder = await picker.PickSingleFolderAsync();
                if (folder == null) return;
                
                var manualGames = _dataService.LoadData<Dictionary<string, string>>("manual_games.json");
                manualGames[game.Name] = folder.Path;
                _dataService.SaveData("manual_games.json", manualGames);
                
                // Update the game object's path immediately
                game.Path = folder.Path;
                game.Platform = "Manual";
                game.CachedExecutablePath = null;
                game.CachedUE4SSPath = null;
                
                // Re-check UltraPlus components with new path
                var (hasPak, hasUE4SS, winFolder) = _gameDetectionService.CheckUltraPlusComponents(folder.Path, game.Config, game.Platform, game.Name);
                game.UpdateUltraPlusStatus(hasPak, hasUE4SS);
                if (winFolder != null)
                    game.CachedUE4SSPath = Path.Combine(winFolder, "ue4ss");
                
                // Force UI refresh
                var index = Games.IndexOf(game);
                if (index >= 0)
                {
                    Games.RemoveAt(index);
                    Games.Insert(index, game);
                    SelectedGame = game;
                }
            }
            catch (Exception ex)
            {
                System.Diagnostics.Debug.WriteLine($"OverrideGamePath error: {ex.Message}");
            }
        }
        
        private async Task RemoveManualOverride(Game game)
        {
            if (game == null) return;
            
            try
            {
                var manualGames = _dataService.LoadData<Dictionary<string, string>>("manual_games.json");
                if (manualGames.Remove(game.Name))
                {
                    _dataService.SaveData("manual_games.json", manualGames);
                    RefreshGames();
                }
            }
            catch (Exception ex)
            {
                System.Diagnostics.Debug.WriteLine($"RemoveManualOverride error: {ex.Message}");
            }
        }
        
        private async Task SelectGameExe(string gameName)
        {
            await _guidanceService.ShowManualGameGuidanceAsync();
            
            try
            {
                var picker = new Windows.Storage.Pickers.FolderPicker();
                picker.FileTypeFilter.Add("*");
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
                    Content = "Cannot access the selected executable.",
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
                    await LoadAddonsAsync();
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
                    await LoadAddonsAsync();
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
        
        private async Task CaptureConfigScreenshot(FrameworkElement configElement, bool compact)
        {
            if (SelectedGame == null || (!compact && configElement == null)) return;
            
            try
            {
                var screenshotService = new Services.ScreenshotService();
                
                if (compact)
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
                    Content = $"{(compact ? "Compact" : "Full")} configuration screenshot has been copied to clipboard.",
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
        
        private async Task ExportConfigTable()
        {
            if (SelectedGame?.HasUltraPlus != true || !ConfigSettings.Any()) return;
            
            try
            {
                var html = GenerateConfigHtmlTable();
                var window = Views.ConfigTableWindow.GetOrCreate();
                window.Title = $"{SelectedGame.DisplayName} - Configuration";
                window.LoadHtml(html);
                window.Activate();
            }
            catch (Exception ex)
            {
                var dialog = new ContentDialog
                {
                    Title = "WebView2 Not Available",
                    Content = $"WebView2 Runtime is required for this feature. Please install it from:\nhttps://go.microsoft.com/fwlink/p/?LinkId=2124703 : {ex.Message}",
                    CloseButtonText = "OK",
                    XamlRoot = App.MainWindow.Content.XamlRoot
                };
                await dialog.ShowAsync();
            }
        }
        
        private string GenerateConfigHtmlTable()
        {
            var sb = new System.Text.StringBuilder();
            sb.AppendLine("<!DOCTYPE html><html><head><style>");
            sb.AppendLine("body { font-family: 'Segoe UI', sans-serif; margin: 20px; padding-bottom: 40px; background: #1e1e1e; color: #fff; }");
            sb.AppendLine("h1 { color: #fff; margin-bottom: 10px; }");
            sb.AppendLine("p { margin-bottom: 20px; line-height: 1.5; }");
            sb.AppendLine("table { width: 100%; border-collapse: collapse; margin-top: 20px; margin-bottom: 40px; }");
            sb.AppendLine("th { background: #8C55F4; color: white; padding: 12px; text-align: left; font-weight: 600; }");
            sb.AppendLine("td { padding: 10px; border-bottom: 1px solid #333; }");
            sb.AppendLine("tr:hover { background: #2a2a2a; }");
            sb.AppendLine("</style></head><body>");
            sb.AppendLine($"<h1>Performance Costs</h1>");
            sb.AppendLine($"<p>This table is an estimate of the cost of settings, performance for each setting may vary per game. Each column represents the performance impact. If a setting is not present, it has a negligible impact.</p>");
            sb.AppendLine("<table><thead><tr><th>Setting</th><th>Low</th><th>Medium</th><th>High</th><th>Very High</th></tr></thead><tbody>");
            
            var performanceCosts = _configService.GetPerformanceCosts();
            
            foreach (var setting in ConfigSettings.OrderBy(s => s.Key))
            {
                if (!performanceCosts.TryGetValue(setting.Key, out var costs)) continue;
                
                var low = new System.Collections.Generic.List<string>();
                var medium = new System.Collections.Generic.List<string>();
                var high = new System.Collections.Generic.List<string>();
                var veryHigh = new System.Collections.Generic.List<string>();
                
                foreach (var kvp in costs)
                {
                    if (setting.Options == null || !setting.Options.Contains(kvp.Key)) continue;
                    
                    if (kvp.Value == "low") low.Add(kvp.Key);
                    else if (kvp.Value == "medium") medium.Add(kvp.Key);
                    else if (kvp.Value == "high") high.Add(kvp.Key);
                    else if (kvp.Value == "very_high") veryHigh.Add(kvp.Key);
                }
                
                if (low.Count + medium.Count + high.Count + veryHigh.Count == 0) continue;
                
                sb.AppendLine($"<tr><td>{setting.Key}</td><td>{string.Join(", ", low)}</td><td>{string.Join(", ", medium)}</td><td>{string.Join(", ", high)}</td><td>{string.Join(", ", veryHigh)}</td></tr>");
            }
            
            sb.AppendLine("</tbody></table></body></html>");
            return sb.ToString();
        }
        

        
        private async void LaunchGame()
        {
            if (SelectedGame == null) return;
            
            await _guidanceService.ShowLaunchGameGuidanceAsync();
            
            try
            {
                var launchArg = "";
                
                // Show launch options dialog for Steam games if options are defined
                if (SelectedGame.Platform == "Steam" && SelectedGame.Config?.launch_options != null)
                {
                    var options = SelectedGame.Config.launch_options;
                    if (options.dx11 == true || options.dx12 == true)
                    {
                        var items = new List<string>();
                        if (options.dx11 == true) items.Add("DirectX 11");
                        if (options.dx12 == true) items.Add("DirectX 12");
                        
                        var comboBox = new ComboBox { ItemsSource = items, SelectedIndex = 0, HorizontalAlignment = Microsoft.UI.Xaml.HorizontalAlignment.Stretch };
                        var dialog = new ContentDialog
                        {
                            Title = "Select Launch Option",
                            Content = comboBox,
                            PrimaryButtonText = "Launch",
                            CloseButtonText = "Cancel",
                            XamlRoot = App.MainWindow.Content.XamlRoot
                        };
                        
                        var result = await dialog.ShowAsync();
                        if (result != ContentDialogResult.Primary) return;
                        
                        launchArg = comboBox.SelectedItem?.ToString() == "DirectX 11" ? "-dx11" : "-dx12";
                    }
                }
                
                var startInfo = new System.Diagnostics.ProcessStartInfo();
                
                switch (SelectedGame.Platform)
                {
                    case "Steam":
                        startInfo.FileName = string.IsNullOrEmpty(launchArg) 
                            ? $"steam://rungameid/{GetSteamAppId()}"
                            : $"steam://rungameid/{GetSteamAppId()}//{launchArg}";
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
                await _updateService.UpdateManifests();
                var hasGameDataUpdate = await _updateService.CheckForGameDataUpdate();
                var appUpdate = await _updateService.CheckForAppUpdate();
                
                if (appUpdate != null)
                {
                    await ShowUpdateDialog(appUpdate);
                    return;
                }
                
                if (hasGameDataUpdate)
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
                        var success = await _updateService.UpdateGameData();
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
                else if (appUpdate == null)
                {
                    var dialog = new Microsoft.UI.Xaml.Controls.ContentDialog()
                    {
                        Title = "No Updates",
                        Content = "Everything is up to date.",
                        CloseButtonText = "OK",
                        XamlRoot = App.MainWindow.Content.XamlRoot
                    };
                    await dialog.ShowAsync();
                }
                
                if (SelectedGame != null)
                {
                    await LoadAvailableVersions();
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
                        await Task.Delay(100);
                        
                        if (App.MainWindow != null)
                        {
                            App.MainWindow.DispatcherQueue.TryEnqueue(() => {
                                RefreshGames();
                            });
                        }
                    }
                }
            }
            catch (Exception ex) { System.Diagnostics.Debug.WriteLine($"Silent update check error: {ex.Message}"); }
        }

        /// <summary>
        /// Checks for description overrides update and downloads if available.
        /// After downloading, reloads the DescriptionOverrideService to apply new values.
        /// Requirements 1.2, 1.3
        /// </summary>
        private async Task CheckDescriptionOverridesUpdateSilently()
        {
            try
            {
                var hasUpdate = await _updateService.CheckForDescriptionOverridesUpdate();
                if (hasUpdate)
                {
                    System.Diagnostics.Debug.WriteLine("Description overrides update available, downloading automatically...");
                    var success = await _updateService.UpdateDescriptionOverrides();
                    if (success)
                    {
                        System.Diagnostics.Debug.WriteLine("Description overrides updated successfully, reloading service...");
                        
                        // Reload the DescriptionOverrideService to apply new values
                        _configService.ReloadDescriptionOverrides();
                        
                        System.Diagnostics.Debug.WriteLine("Description overrides reloaded successfully.");
                    }
                }
            }
            catch (Exception ex) { System.Diagnostics.Debug.WriteLine($"Description overrides update check error: {ex.Message}"); }
        }

        /// <summary>
        /// Checks for UI categories update and downloads if available.
        /// Requirements 1.2, 1.3
        /// </summary>
        private async Task CheckForUiCategoriesUpdateAsync()
        {
            try
            {
                var hasUpdate = await _updateService.CheckForUiCategoriesUpdate();
                if (hasUpdate)
                {
                    System.Diagnostics.Debug.WriteLine("UI categories update available, downloading...");
                    var success = await _updateService.UpdateUiCategories();
                    if (success)
                    {
                        System.Diagnostics.Debug.WriteLine("UI categories updated successfully, reloading...");
                        _configService.ReloadCategories();
                        
                        // Force a config reload on the UI thread so the new categories are displayed immediately
                        App.MainWindow?.DispatcherQueue?.TryEnqueue(() => ForceLoadConfig());
                    }
                }
            }
            catch (Exception ex)
            {
                System.Diagnostics.Debug.WriteLine($"UI categories update check failed: {ex.Message}");
            }
        }

        /// <summary>
        /// Checks for a FAQ content update and downloads it if available. The FAQ dialog reads the
        /// cached file fresh each time it opens, so no in-memory reload is needed here.
        /// </summary>
        private async Task CheckForFaqUpdateSilently()
        {
            try
            {
                var hasUpdate = await _updateService.CheckForFaqUpdate();
                if (hasUpdate)
                {
                    System.Diagnostics.Debug.WriteLine("FAQ update available, downloading...");
                    var success = await _updateService.UpdateFaq();
                    if (success)
                        System.Diagnostics.Debug.WriteLine("FAQ updated successfully.");
                }
            }
            catch (Exception ex)
            {
                System.Diagnostics.Debug.WriteLine($"FAQ update check failed: {ex.Message}");
            }
        }

        private async Task CheckAppUpdateSilently()
        {
            try
            {
                var newVersion = await _updateService.CheckForAppUpdate();
                if (newVersion != null)
                {
                    App.MainWindow?.DispatcherQueue?.TryEnqueue(async () => {
                        // Wait for XamlRoot to be available using a TaskCompletionSource
                        var xamlRoot = await WaitForXamlRootAsync();
                        if (xamlRoot != null)
                        {
                            await ShowUpdateDialog(newVersion);
                        }
                    });
                }
            }
            catch (Exception ex) { System.Diagnostics.Debug.WriteLine($"App update check error: {ex.Message}"); }
        }
        
        private Task<Microsoft.UI.Xaml.XamlRoot?> WaitForXamlRootAsync()
        {
            var tcs = new TaskCompletionSource<Microsoft.UI.Xaml.XamlRoot?>();
            
            // Check if already available
            if (App.MainWindow?.Content?.XamlRoot != null)
            {
                tcs.SetResult(App.MainWindow.Content.XamlRoot);
                return tcs.Task;
            }
            
            // Wait for the content to be loaded
            if (App.MainWindow?.Content is FrameworkElement content)
            {
                void OnLoaded(object sender, RoutedEventArgs e)
                {
                    content.Loaded -= OnLoaded;
                    tcs.TrySetResult(content.XamlRoot);
                }
                content.Loaded += OnLoaded;
                
                // Double-check in case it loaded between our check and subscribing
                if (content.XamlRoot != null)
                {
                    content.Loaded -= OnLoaded;
                    tcs.TrySetResult(content.XamlRoot);
                }
            }
            else
            {
                tcs.SetResult(null);
            }
            
            return tcs.Task;
        }

        private async Task CheckAppUpdate()
        {
            IsLoading = true;
            try
            {
                var newVersion = await _updateService.CheckForAppUpdate();
                if (newVersion != null)
                {
                    await ShowUpdateDialog(newVersion);
                }
                else
                {
                    var dialog = new Microsoft.UI.Xaml.Controls.ContentDialog()
                    {
                        Title = "No Updates",
                        Content = "You are running the latest version.",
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

        private async Task ShowUpdateDialog(VersionInfo version)
        {
            var stackPanel = new StackPanel { Spacing = 12 };
            
            var currentVersion = System.Reflection.Assembly.GetExecutingAssembly().GetName().Version;
            var infoText = new TextBlock 
            { 
                Text = $"Version {version.Version} is available ({version.InstallerSize / 1024 / 1024:F1} MB)\nCurrent version: {currentVersion}",
                TextWrapping = TextWrapping.Wrap
            };
            stackPanel.Children.Add(infoText);
            
            if (!string.IsNullOrEmpty(version.Changelog))
            {
                var changelogHeader = new TextBlock 
                { 
                    Text = "What's New:",
                    FontWeight = Microsoft.UI.Text.FontWeights.SemiBold,
                    Margin = new Thickness(0, 8, 0, 4)
                };
                stackPanel.Children.Add(changelogHeader);
                
                var markdown = new CommunityToolkit.WinUI.Controls.MarkdownTextBlock
                {
                    Text = version.Changelog,
                    Background = new Microsoft.UI.Xaml.Media.SolidColorBrush(Microsoft.UI.Colors.Transparent),
                    UseEmphasisExtras = true,
                    UseListExtras = true,
                    UseTaskLists = true
                };
                
                var scrollViewer = new ScrollViewer 
                { 
                    Content = markdown, 
                    MaxHeight = 300,
                    Margin = new Thickness(0, 0, 0, 8)
                };
                stackPanel.Children.Add(scrollViewer);
            }
            
            var dialog = new Microsoft.UI.Xaml.Controls.ContentDialog()
            {
                Title = "Update Available",
                Content = stackPanel,
                PrimaryButtonText = "Download",
                CloseButtonText = "Later",
                XamlRoot = App.MainWindow.Content.XamlRoot
            };
            
            var result = await dialog.ShowAsync();
            if (result == Microsoft.UI.Xaml.Controls.ContentDialogResult.Primary)
            {
                await DownloadAndInstallUpdate(version);
            }
        }

        private async Task DownloadAndInstallUpdate(VersionInfo version)
        {
            IsLoading = true;
            try
            {
                var tempPath = Path.Combine(Path.GetTempPath(), "UltraPlusModManager2-Setup.exe");
                var success = await _updateService.DownloadInstaller(version.InstallerUrl, tempPath);
                
                if (success)
                {
                    var dialog = new Microsoft.UI.Xaml.Controls.ContentDialog()
                    {
                        Title = "Download Complete",
                        Content = "The installer has been downloaded. The application will now close to begin installation.",
                        PrimaryButtonText = "Install Now",
                        CloseButtonText = "Cancel",
                        XamlRoot = App.MainWindow.Content.XamlRoot
                    };
                    
                    var result = await dialog.ShowAsync();
                    if (result == Microsoft.UI.Xaml.Controls.ContentDialogResult.Primary)
                    {
                        _updateService.LaunchInstaller(tempPath);
                        App.MainWindow.Close();
                    }
                }
                else
                {
                    var dialog = new Microsoft.UI.Xaml.Controls.ContentDialog()
                    {
                        Title = "Download Failed",
                        Content = "Failed to download the installer. Please try again later.",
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

        private void OnThumbnailsUpdated()
        {
            App.MainWindow.DispatcherQueue.TryEnqueue(Microsoft.UI.Dispatching.DispatcherQueuePriority.Low, () => {
                var appDataThumbnailsPath = Path.Combine(PathService.GetDataPath(), "Thumbnails");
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
        
        /// <summary>
        /// Handles manifest update events from UpdateService.
        /// Dispatches UI updates to the UI thread.
        /// </summary>
        private void OnManifestUpdated(string manifestName)
        {
            App.MainWindow?.DispatcherQueue?.TryEnqueue(Microsoft.UI.Dispatching.DispatcherQueuePriority.Low, () => {
                System.Diagnostics.Debug.WriteLine($"Manifest updated: {manifestName}");
                // Notify that available versions may have changed
                OnPropertyChanged(nameof(SelectedGame));
                // Check all games for available updates so green dots appear without selecting each game
                _ = CheckAllGameVersionsAsync();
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

        private async Task LoadAvailableVersions()
        {
            if (SelectedGame == null) return;
            
            try
            {
                var versionService = new ModVersionService();
                var latestMod = (await versionService.GetLast5VersionsAsync(SelectedGame.Name, SelectedGame.Platform, SelectedGame.Config?.mod_filename_prefixes?.FirstOrDefault())).FirstOrDefault();
                if (latestMod != null)
                {
                    SelectedGame.AvailableVersion = latestMod.Version;
                    SelectedGame.RefreshInstalledVersionState();
                    OnPropertyChanged(nameof(SelectedGame));
                }
            }
            catch (Exception ex)
            {
                System.Diagnostics.Debug.WriteLine($"Failed to load available versions: {ex.Message}");
            }
        }

        /// <summary>
        /// Checks available mod and addon versions for all detected games in the background,
        /// so the green update dot appears in the game list without requiring each game to be selected.
        /// </summary>
        private async Task CheckAllGameVersionsAsync()
        {
            try
            {
                var versionService = new ModVersionService();
                
                foreach (var game in _allGames)
                {
                    try
                    {
                        // Check mod version
                        var latestMod = (await versionService.GetLast5VersionsAsync(game.Name, game.Platform, game.Config?.mod_filename_prefixes?.FirstOrDefault())).FirstOrDefault();
                        if (latestMod != null)
                        {
                            game.AvailableVersion = latestMod.Version;
                        }
                        
                        // Check addon versions
                        if (game.Config?.addons != null && game.Config.addons.Count > 0)
                        {
                            var allAvailableAddons = await versionService.GetAvailableAddonsAsync(game.Name, null, 0);
                            var dataService = new DataPersistenceService();
                            Dictionary<string, List<InstallMetadata>> addonRegistry = null;
                            try { addonRegistry = dataService.LoadData<Dictionary<string, List<InstallMetadata>>>("addon_registry.json"); }
                            catch { }
                            
                            bool anyAddonMismatch = false;
                            foreach (var addon in game.Config.addons)
                            {
                                if (addon?.FileName == null) continue;
                                
                                // Check if installed
                                string installedVersion = null;
                                if (addonRegistry != null && addonRegistry.ContainsKey(game.Name))
                                {
                                    var installed = addonRegistry[game.Name]
                                        .Where(a => a.Version != null && ModVersionService.VersionMatchesAddon(a.Version, addon.FileName))
                                        .OrderByDescending(a => a.InstallDate)
                                        .FirstOrDefault();
                                    if (installed != null)
                                    {
                                        var match = System.Text.RegularExpressions.Regex.Match(installed.Version, @"v([\d\.]+(?:[-_][\w\d]+)?)");
                                        installedVersion = match.Success ? "v" + match.Groups[1].Value.TrimEnd('.') : null;
                                    }
                                }
                                
                                if (installedVersion == null) continue;
                                
                                // Check available version
                                var latestAddon = allAvailableAddons.FirstOrDefault(a => ModVersionService.MatchesAddonName(a.FileName, game.Name, addon.FileName));
                                if (latestAddon != null)
                                {
                                    var availableVersion = "v" + latestAddon.Version.TrimEnd('.');
                                    var tempAddon = new GameAddon { IsInstalled = true, InstalledVersion = installedVersion, AvailableVersion = availableVersion };
                                    if (tempAddon.HasVersionMismatch)
                                    {
                                        anyAddonMismatch = true;
                                        break;
                                    }
                                }
                            }
                            
                            game.HasAddonUpdateAvailable = anyAddonMismatch;
                        }
                    }
                    catch (Exception ex)
                    {
                        System.Diagnostics.Debug.WriteLine($"Version check error for {game.Name}: {ex.Message}");
                    }
                }
            }
            catch (Exception ex)
            {
                System.Diagnostics.Debug.WriteLine($"CheckAllGameVersionsAsync error: {ex.Message}");
            }
        }

        private async Task ViewChangelog()
        {
            if (SelectedGame?.HasUltraPlus != true) return;
            
            try
            {
                var configPath = SelectedGame.GetConfigPath();
                if (configPath != null)
                {
                    var changelogPath = Path.Combine(Path.GetDirectoryName(configPath), "changelog.txt");
                    if (File.Exists(changelogPath))
                    {
                        var content = await File.ReadAllTextAsync(changelogPath);
                        
                        var markdown = new CommunityToolkit.WinUI.Controls.MarkdownTextBlock
                        {
                            Text = content,
                            Background = new Microsoft.UI.Xaml.Media.SolidColorBrush(Microsoft.UI.Colors.Transparent),
                            UseEmphasisExtras = true,
                            UseListExtras = true,
                            UseTaskLists = true
                        };
                        
                        var dialog = new Microsoft.UI.Xaml.Controls.ContentDialog()
                        {
                            Title = "Ultra+ Changelog",
                            Content = new ScrollViewer { Content = markdown, MaxHeight = 500 },
                            CloseButtonText = "Close",
                            XamlRoot = App.MainWindow.Content.XamlRoot
                        };
                        await dialog.ShowAsync();
                    }
                    else
                    {
                        var dialog = new Microsoft.UI.Xaml.Controls.ContentDialog()
                        {
                            Title = "Changelog Not Found",
                            Content = "No changelog.txt file found in the config directory.",
                            CloseButtonText = "OK",
                            XamlRoot = App.MainWindow.Content.XamlRoot
                        };
                        await dialog.ShowAsync();
                    }
                }
            }
            catch (Exception ex)
            {
                var dialog = new Microsoft.UI.Xaml.Controls.ContentDialog()
                {
                    Title = "Error",
                    Content = $"Failed to read changelog: {ex.Message}",
                    CloseButtonText = "OK",
                    XamlRoot = App.MainWindow.Content.XamlRoot
                };
                await dialog.ShowAsync();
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