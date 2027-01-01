using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Runtime.CompilerServices;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Input;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using UltraPlusModManager.Models;
using UltraPlusModManager.Services;
using UltraPlusModManager.Data;
using Microsoft.UI.Dispatching;
using Windows.ApplicationModel.DataTransfer;
using DesktopPickers = Microsoft.Windows.Storage.Pickers;

namespace UltraPlusModManager.ViewModels
{
    public class MainViewModel : INotifyPropertyChanged
    {
        private readonly GameDetectionService _gameDetectionService;
        private readonly EmbeddedModService _modService;
        private readonly ConfigService _configService;
        private readonly ThemeService _themeService;
        private readonly PresetSharingService _sharingService;
        private readonly GamePresetLibraryService _presetLibraryService;

        private readonly DataPersistenceService _dataService;
        private readonly GuidanceService _guidanceService;
        private readonly UpdateService _updateService;
        private readonly ThumbnailSyncService _thumbnailSyncService;
        private readonly UE4SSUpdateService _ue4ssUpdateService;
        private readonly ModVersionService _modVersionService;
        private readonly S3ModService _s3ModService;
        private readonly DispatcherTimer _statusTimer;
        private FileSystemWatcher _configWatcher;
        private static readonly TimeSpan PeriodicUpdateCheckInterval = TimeSpan.FromMinutes(30);
        private static readonly TimeSpan FocusManifestRefreshCooldown = TimeSpan.FromMinutes(5);

        private int _configWatcherVersion;
        private int _checkingAllVersions;
        private int _versionCheckPending;
        private CancellationTokenSource _backgroundUpdateCts;
        private string _lastPromptedAppVersion;
        private Game _selectedGame;
        private bool _isLoading;
        private bool _showDefaults;
        private bool _showPerformanceCost;
        private bool _showCategories;
        private bool _hideDescriptions;
        private bool _useFriendlySettingNames = true;
        private bool _stickyConfigHeaderEnabled = true;
        private bool _isGameSidebarVisible = true;
        private double _gameSidebarWidth = MaximumGameSidebarWidth;
        private bool _isCompactConfigLayout;
        private bool _responsiveCompactLayoutSuggested;
        private string _configViewMode = "Full";
        private bool _isAddonsCollapsed = true;
        private string _searchText = string.Empty;
        private string _configSearchText = string.Empty;
        private string _configSearchSummary = string.Empty;
        private bool _hasNoConfigSearchResults;
        private readonly HashSet<string> _collapsedConfigCategories = new(StringComparer.OrdinalIgnoreCase);
        private readonly HashSet<string> _modEnablerNoticesShown = new(StringComparer.OrdinalIgnoreCase);
        private Game _pendingModEnablerNoticeGame;
        private bool _isModEnablerNoticeVisible;
        private readonly HashSet<string> _ultimateAsiLoaderNoticesShown = new(StringComparer.OrdinalIgnoreCase);
        private Game _pendingUltimateAsiLoaderNoticeGame;
        private GameAddon _pendingUltimateAsiLoaderNoticeAddon;
        private bool _isUltimateAsiLoaderNoticeVisible;
        private ObservableCollection<Game> _allGames = new();
        private List<string> _allNotDetectedGames = new();
        private bool? _hasNvidiaGpu;
        private int _addonLoadVersion;
        private int _configLoadVersion;
        private int _refreshGamesVersion;
        private int _statusPollInFlight;
        private CancellationTokenSource _saveLastGameCts;
        private readonly ConfigRowLayoutState _rowLayoutState = new();
        private Visibility _showKeybindsButton = Visibility.Collapsed;
        private Visibility _showRayReconstructionButton = Visibility.Collapsed;

        public const string SavePresetAction = "💾 Save Preset...";
        public const string ManageSavedPresetsAction = "💾 Saved Preset Library...";
        public const string ImportPresetAction = "📥 Import Code...";

        public ConfigService ConfigService => _configService;
        public UpdateService UpdateService => _updateService;
        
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
                _rowLayoutState.Update(_isCompactConfigLayout, _hideDescriptions, AppFontSize);
                OnPropertyChanged();
                OnPropertyChanged(nameof(HideConfigDescriptions));
                OnPropertyChanged(nameof(ShowCompactConfigDescriptions));
                OnPropertyChanged(nameof(ShowStackedConfigDescriptions));
            }
        }

        public bool UseFriendlySettingNames
        {
            get => _useFriendlySettingNames;
            set
            {
                if (_useFriendlySettingNames == value) return;

                _useFriendlySettingNames = value;
                OnPropertyChanged();

                foreach (var setting in ConfigSettings)
                    setting.UseFriendlyName = value;

                if (!_showCategories)
                {
                    var sortedSettings = StandardSettings
                        .OrderBy(setting => setting.DisplayName, StringComparer.OrdinalIgnoreCase)
                        .ToList();
                    StandardSettings.Clear();
                    foreach (var setting in sortedSettings)
                        StandardSettings.Add(setting);
                }

                RebuildConfigCategoryGroups();

                try
                {
                    var preferences = _dataService.LoadData<UserPreferences>("preferences.json");
                    preferences.UseFriendlySettingNames = value;
                    _dataService.SaveData("preferences.json", preferences);
                }
                catch (Exception ex)
                {
                    Debug.WriteLine($"Unable to save friendly setting-name preference: {ex.Message}");
                }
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

        // ---------------------------------------------------------------------------------------
        // Game sidebar layout
        // ---------------------------------------------------------------------------------------

        /// <summary>Share of the window the game list pane aims to occupy.</summary>
        private const double TargetGameSidebarWindowFraction = 0.25;

        /// <summary>Narrowest pane that still fits a game card with its badge and update dot.</summary>
        private const double MinimumGameSidebarWidth = 268;

        /// <summary>Widest pane; beyond this the list only adds empty space.</summary>
        private const double MaximumGameSidebarWidth = 400;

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
        /// Pane width tracked from the window size rather than a fixed value, so a small window
        /// gives the details pane room while a large window keeps the roomier game cards.
        /// </summary>
        public double GameSidebarWidth => _gameSidebarWidth;

        /// <summary>
        /// Retargets the pane at <see cref="TargetGameSidebarWindowFraction"/> of the window,
        /// clamped to the supported range. Ignores unusable window sizes so a not-yet-measured
        /// window cannot collapse the pane.
        /// </summary>
        public void UpdateGameSidebarWidth(double windowWidth)
        {
            if (double.IsNaN(windowWidth) || windowWidth <= 0) return;

            var targetWidth = Math.Clamp(
                Math.Round(windowWidth * TargetGameSidebarWindowFraction),
                MinimumGameSidebarWidth,
                MaximumGameSidebarWidth);

            if (Math.Abs(_gameSidebarWidth - targetWidth) < 0.5) return;

            _gameSidebarWidth = targetWidth;
            OnPropertyChanged(nameof(GameSidebarWidth));
            OnPropertyChanged(nameof(GameSidebarListPadding));
            OnPropertyChanged(nameof(GameSidebarCardPadding));
            OnPropertyChanged(nameof(GameSidebarCardHoverMargin));
            OnPropertyChanged(nameof(GameSidebarCardThumbnailSize));
        }

        /// <summary>
        /// Indents the game list away from the pane edge and reserves room for the scrollbar.
        /// The indent is given up first as the pane narrows so game names keep their width.
        /// </summary>
        public Thickness GameSidebarListPadding => new(
            InterpolateForGameSidebarWidth(0, 12),
            0,
            InterpolateForGameSidebarWidth(10, 18),
            0);

        public Thickness GameSidebarCardPadding => new(
            InterpolateForGameSidebarWidth(8, 12),
            InterpolateForGameSidebarWidth(6, 8),
            InterpolateForGameSidebarWidth(8, 12),
            InterpolateForGameSidebarWidth(6, 8));

        /// <summary>
        /// Selection and hover highlight sits inside the card padding, so it has to bleed back out
        /// by exactly that padding to cover the whole card.
        /// </summary>
        public Thickness GameSidebarCardHoverMargin => NegateThickness(GameSidebarCardPadding);

        /// <summary>Side length of the small game artwork shown on each game list card.</summary>
        public double GameSidebarCardThumbnailSize => InterpolateForGameSidebarWidth(24, 32);

        /// <summary>
        /// Blends between the value a metric takes at the narrowest pane and the value it takes at
        /// the widest, so spacing and artwork track the pane width instead of snapping at a
        /// breakpoint.
        /// </summary>
        private double InterpolateForGameSidebarWidth(double atMinimumWidth, double atMaximumWidth)
        {
            var progress = Math.Clamp(
                (_gameSidebarWidth - MinimumGameSidebarWidth)
                    / (MaximumGameSidebarWidth - MinimumGameSidebarWidth),
                0,
                1);

            return atMinimumWidth + (atMaximumWidth - atMinimumWidth) * progress;
        }

        private static Thickness NegateThickness(Thickness thickness) =>
            new(-thickness.Left, -thickness.Top, -thickness.Right, -thickness.Bottom);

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
                _rowLayoutState.Update(_isCompactConfigLayout, _hideDescriptions, AppFontSize);
                OnPropertyChanged();
                OnPropertyChanged(nameof(HideConfigDescriptions));
                OnPropertyChanged(nameof(ShowCompactConfigDescriptions));
                OnPropertyChanged(nameof(ShowStackedConfigDescriptions));
                OnPropertyChanged(nameof(ConfigSectionPadding));
                OnPropertyChanged(nameof(ConfigStickyHeaderPadding));
                OnPropertyChanged(nameof(ConfigToolbarMargin));
                OnPropertyChanged(nameof(ConfigCategoryMargin));
                OnPropertyChanged(nameof(ConfigSettingMargin));
                OnPropertyChanged(nameof(ConfigSettingPadding));
                OnPropertyChanged(nameof(ConfigControlMinHeight));
            }
        }

        public bool HideConfigDescriptions => HideDescriptions;
        public bool ShowCompactConfigDescriptions => !HideDescriptions && IsCompactConfigLayout;
        public bool ShowStackedConfigDescriptions => !HideDescriptions && !IsCompactConfigLayout;

        // Keep the page's 16 px horizontal alignment grid in both layouts; compact mode only
        // reduces vertical space so section titles and nested content do not shift sideways.
        public Thickness ConfigSectionPadding => IsCompactConfigLayout
            ? new Thickness(18, 12, 16, 12)
            : new Thickness(18, 16, 16, 16);
        public Thickness ConfigStickyHeaderPadding => IsCompactConfigLayout ? new Thickness(0, 4, 0, 4) : new Thickness(0, 8, 0, 8);
        public Thickness ConfigToolbarMargin => IsCompactConfigLayout ? new Thickness(0, 0, 0, 4) : new Thickness(0, 0, 0, 15);
        public Thickness ConfigCategoryMargin => IsCompactConfigLayout ? new Thickness(0, 12, 0, 4) : new Thickness(0, 15, 0, 8);
        public Thickness ConfigSettingMargin => IsCompactConfigLayout ? new Thickness(0, 0, 0, 4) : new Thickness(0, 0, 0, 6);
        public Thickness ConfigSettingPadding => IsCompactConfigLayout
            ? new Thickness(18, 4, 12, 4)
            : new Thickness(18, 10, 12, 10);
        public double ConfigControlMinHeight => 32;

        // ---------------------------------------------------------------------------------------
        // Truncated body text budgets
        //
        // Long free-text fields are capped to a few rows with a trailing ellipsis so they cannot
        // crowd out the controls beside them. The full text stays reachable through a tooltip.
        // ---------------------------------------------------------------------------------------

        /// <summary>Rows of the per-game note kept visible before the remainder is trimmed.</summary>
        public int VisibleGameNoteLineCount => 3;

        /// <summary>
        /// Rows of an add-on description kept visible, so a long description cannot push the
        /// add-on's buttons out of view.
        /// </summary>
        public int VisibleAddonDescriptionLineCount => 3;

        /// <summary>
        /// Rows of a configuration setting's description kept visible in the stacked layout. The
        /// compact layout shows a single non-wrapping row instead.
        /// </summary>
        public int VisibleConfigDescriptionLineCount => 3;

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
            _rowLayoutState.Update(_isCompactConfigLayout, _hideDescriptions, AppFontSize);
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
        public ObservableCollection<object> VisibleConfigItems { get; } = new();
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
                _ = LoadConfigForSelectedGameAsync(value);
                _ = LoadAddonsAsync();
                _ = LoadAvailableVersions();

                if (selectedGameChanged && value != null)
                {
                    ScheduleSaveLastSelectedGame(value.Name);
                    QueueModEnablerNotice(value);
                }
            }
        }

        /// <summary>
        /// Parks the missing mod enabler warning for the newly selected game. The dialog cannot be
        /// shown from here because the first selection happens while the view model is constructed,
        /// before the main window and its XamlRoot exist, so the notice waits for a flush instead.
        /// </summary>
        private void QueueModEnablerNotice(Game game)
        {
            if (game?.RequiresModEnabler != true) return;
            if (_modEnablerNoticesShown.Contains(game.Name)) return;

            _pendingModEnablerNoticeGame = game;
            TryFlushPendingModEnablerNotice();
        }

        /// <summary>
        /// Shows the parked mod enabler notice once the UI can host a dialog. Safe to call
        /// repeatedly and a no-op when nothing is pending, so it is called on selection, when the
        /// page finishes loading, and from the status timer to retry a notice that was blocked by
        /// another dialog.
        /// </summary>
        public void TryFlushPendingModEnablerNotice()
        {
            if (_pendingModEnablerNoticeGame == null || _isModEnablerNoticeVisible) return;

            var dispatcherQueue = App.MainWindow?.DispatcherQueue;
            if (dispatcherQueue == null) return;

            // Low priority so the selection change or page load finishes rendering first.
            dispatcherQueue.TryEnqueue(
                DispatcherQueuePriority.Low,
                async () => await ShowPendingModEnablerNoticeAsync());
        }

        private async Task ShowPendingModEnablerNoticeAsync()
        {
            var game = _pendingModEnablerNoticeGame;
            if (game == null || _isModEnablerNoticeVisible) return;

            // The user can move on between the notice being parked and this callback running.
            if (!ReferenceEquals(SelectedGame, game))
            {
                _pendingModEnablerNoticeGame = null;
                return;
            }

            // Leave the notice pending: the window exists but the page has not loaded yet.
            var xamlRoot = App.MainWindow?.Content?.XamlRoot;
            if (xamlRoot == null) return;

            // Deferred so the file check stays off the selection change path.
            if (!game.IsModEnablerMissing)
            {
                _pendingModEnablerNoticeGame = null;
                return;
            }

            _isModEnablerNoticeVisible = true;
            try
            {
                await Views.ModEnablerNoticeDialog.ShowAsync(game, xamlRoot);
                // Cleared only after a successful show, so the notice is never lost.
                _modEnablerNoticesShown.Add(game.Name);
                _pendingModEnablerNoticeGame = null;
            }
            catch (Exception ex)
            {
                // Most likely another dialog owns the window. Stay pending and retry on the next tick.
                Debug.WriteLine($"Deferring mod enabler notice for {game.Name}: {ex.Message}");
            }
            finally
            {
                _isModEnablerNoticeVisible = false;
            }
        }

        private void QueueUltimateAsiLoaderNotice(Game game, GameAddon addon)
        {
            if (game == null || addon?.IsInstalled != true) return;
            if (!UltimateAsiLoaderDetector.IsRequiredByAddonDescription(addon.Description)) return;
            if (_ultimateAsiLoaderNoticesShown.Contains(game.Name)) return;

            _pendingUltimateAsiLoaderNoticeGame = game;
            _pendingUltimateAsiLoaderNoticeAddon = addon;
            TryFlushPendingUltimateAsiLoaderNotice();
        }

        public void TryFlushPendingUltimateAsiLoaderNotice()
        {
            if (_pendingUltimateAsiLoaderNoticeGame == null ||
                _pendingUltimateAsiLoaderNoticeAddon == null ||
                _isUltimateAsiLoaderNoticeVisible)
            {
                return;
            }

            var dispatcherQueue = App.MainWindow?.DispatcherQueue;
            if (dispatcherQueue == null) return;

            dispatcherQueue.TryEnqueue(
                DispatcherQueuePriority.Low,
                async () => await ShowPendingUltimateAsiLoaderNoticeAsync());
        }

        private async Task ShowPendingUltimateAsiLoaderNoticeAsync()
        {
            var game = _pendingUltimateAsiLoaderNoticeGame;
            var addon = _pendingUltimateAsiLoaderNoticeAddon;
            if (game == null || addon == null || _isUltimateAsiLoaderNoticeVisible) return;

            if (!ReferenceEquals(SelectedGame, game))
            {
                ClearPendingUltimateAsiLoaderNotice();
                return;
            }

            var xamlRoot = App.MainWindow?.Content?.XamlRoot;
            if (xamlRoot == null) return;

            var binaryFolder = GamePathService.FindWinFolder(game);
            if (UltimateAsiLoaderDetector.FindLoaderPath(binaryFolder) != null)
            {
                ClearPendingUltimateAsiLoaderNotice();
                return;
            }

            _isUltimateAsiLoaderNoticeVisible = true;
            try
            {
                await Views.UltimateAsiLoaderNoticeDialog.ShowAsync(
                    game,
                    addon,
                    binaryFolder,
                    xamlRoot);
                _ultimateAsiLoaderNoticesShown.Add(game.Name);
                ClearPendingUltimateAsiLoaderNotice();
            }
            catch (Exception ex)
            {
                Debug.WriteLine($"Deferring Ultimate ASI Loader notice for {game.Name}: {ex.Message}");
            }
            finally
            {
                _isUltimateAsiLoaderNoticeVisible = false;
            }
        }

        private void ClearPendingUltimateAsiLoaderNotice()
        {
            _pendingUltimateAsiLoaderNoticeGame = null;
            _pendingUltimateAsiLoaderNoticeAddon = null;
        }

        private void ScheduleSaveLastSelectedGame(string gameKey)
        {
            if (string.IsNullOrEmpty(gameKey)) return;

            var previousCts = Interlocked.Exchange(ref _saveLastGameCts, null);
            if (previousCts != null)
            {
                try { previousCts.Cancel(); } catch { }
                previousCts.Dispose();
            }

            var cts = new CancellationTokenSource();
            _saveLastGameCts = cts;
            _ = SaveLastSelectedGameDebouncedAsync(gameKey, cts);
        }

        private async Task SaveLastSelectedGameDebouncedAsync(string gameKey, CancellationTokenSource cts)
        {
            try
            {
                await Task.Delay(250, cts.Token).ConfigureAwait(false);
                var preferences = _dataService.LoadData<UserPreferences>("preferences.json");
                preferences.LastSelectedGameKey = gameKey;
                preferences.DefaultGameKey = null;
                _dataService.SaveData("preferences.json", preferences);
            }
            catch (OperationCanceledException)
            {
                // Superseded by a newer selection.
            }
            catch (Exception ex)
            {
                Debug.WriteLine($"Unable to save last selected game: {ex.Message}");
            }
            finally
            {
                if (Interlocked.CompareExchange(ref _saveLastGameCts, null, cts) == cts)
                    cts.Dispose();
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
            get => _showKeybindsButton;
            private set
            {
                if (_showKeybindsButton == value) return;
                _showKeybindsButton = value;
                OnPropertyChanged();
            }
        }

        public Visibility ShowRayReconstructionButton
        {
            get => _showRayReconstructionButton;
            private set
            {
                if (_showRayReconstructionButton == value) return;
                _showRayReconstructionButton = value;
                OnPropertyChanged();
            }
        }

        private (Visibility Keybinds, Visibility RayReconstruction) ProbeCapabilityButtons(
            Game game,
            string configPath,
            IReadOnlyList<ConfigSetting> settings)
        {
            var keybindsVis = Visibility.Collapsed;
            if (game?.HasUltraPlus == true && !string.IsNullOrEmpty(configPath))
            {
                var configDir = Path.GetDirectoryName(configPath);
                if (!string.IsNullOrEmpty(configDir) && File.Exists(Path.Combine(configDir, "keybinds.ini")))
                    keybindsVis = Visibility.Visible;
            }

            var rrVis = Visibility.Collapsed;
            if (game != null &&
                HasNvidiaGpu() &&
                settings != null &&
                settings.Any(s => s.Key.Contains("Denoiser", StringComparison.OrdinalIgnoreCase) ||
                                  s.Key.Contains("RayReconstruction", StringComparison.OrdinalIgnoreCase)))
            {
                try
                {
                    var dllDir = GamePathService.FindDlssDllDirectory(game);
                    if (dllDir != null && !File.Exists(Path.Combine(dllDir, "nvngx_dlssd.dll")))
                        rrVis = Visibility.Visible;
                }
                catch { }
            }

            return (keybindsVis, rrVis);
        }

        private async Task RefreshCapabilityButtonsAsync(Game targetGame, string configPath, IReadOnlyList<ConfigSetting> settings)
        {
            if (targetGame == null)
            {
                ShowKeybindsButton = Visibility.Collapsed;
                ShowRayReconstructionButton = Visibility.Collapsed;
                return;
            }

            var (keybinds, rr) = await Task.Run(() => ProbeCapabilityButtons(targetGame, configPath, settings));
            if (ReferenceEquals(SelectedGame, targetGame))
            {
                ShowKeybindsButton = keybinds;
                ShowRayReconstructionButton = rr;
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
        public ICommand DismissNewSettingsCommand { get; }
        public ICommand ChangeModSourceCommand { get; }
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
            var processes = Process.GetProcesses();
            try
            {
                var runningProcesses = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
                foreach (var process in processes)
                {
                    try { runningProcesses.Add(process.ProcessName); } catch { }
                }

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
            finally
            {
                foreach (var process in processes)
                {
                    try { process.Dispose(); } catch { }
                }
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
            : this(null, null, null, null, deferInitialRefresh: false)
        {
        }

        public MainViewModel(
            DataPersistenceService dataService,
            UpdateService updateService,
            ThumbnailSyncService thumbnailSyncService,
            ConfigService configService = null,
            bool deferInitialRefresh = false)
        {
            _dataService = dataService ?? new DataPersistenceService();
            _updateService = updateService ?? new UpdateService();
            _thumbnailSyncService = thumbnailSyncService ?? new ThumbnailSyncService();
            _modVersionService = new ModVersionService();
            _s3ModService = new S3ModService();
            _gameDetectionService = new GameDetectionService();
            _modService = new EmbeddedModService(
                new PathResolutionService(),
                _updateService,
                _modVersionService,
                _s3ModService,
                _dataService);
            _configService = configService ?? new ConfigService();
            _themeService = new ThemeService(_dataService);
            _sharingService = new PresetSharingService();
            _presetLibraryService = new GamePresetLibraryService();

            _guidanceService = new GuidanceService(_dataService);
            _ue4ssUpdateService = new UE4SSUpdateService();
            _thumbnailSyncService.ThumbnailsUpdated += OnThumbnailsUpdated;
            _updateService.ManifestUpdated += OnManifestUpdated;
            
            // Setup status update timer
            _statusTimer = new DispatcherTimer();
            _statusTimer.Interval = TimeSpan.FromSeconds(2);
            _statusTimer.Tick += (s, e) =>
            {
                UpdateGameStatuses();
                TryFlushPendingModEnablerNotice();
                TryFlushPendingUltimateAsiLoaderNotice();
            };
            _statusTimer.Start();
            

            
            // Load saved preferences
            var preferences = _dataService.LoadData<UserPreferences>("preferences.json");
            if (UserPreferencesMigration.Apply(preferences))
            {
                try
                {
                    _dataService.SaveData("preferences.json", preferences);
                }
                catch (Exception ex)
                {
                    Debug.WriteLine($"Unable to save migrated user preferences: {ex.Message}");
                }
            }
            _showDefaults = preferences.ShowDefaults;
            _settingHighlightDurationSeconds = SettingHighlightPolicy.NormalizeDuration(preferences.SettingHighlightDurationSeconds);
            _showPerformanceCost = preferences.ShowPerformanceCost;
            _showCategories = preferences.ShowCategories;
            _isAddonsCollapsed = !preferences.AddonsExpanded;
            _hideDescriptions = preferences.HideDescriptions;
            _useFriendlySettingNames = preferences.UseFriendlySettingNames;
            _stickyConfigHeaderEnabled = preferences.StickyConfigHeaderEnabled;
            _isGameSidebarVisible = preferences.GameSidebarVisible;
            _configViewMode = preferences.ConfigViewMode switch
            {
                "Comfortable" => "Full",
                "Auto" or "Full" or "Compact" => preferences.ConfigViewMode,
                _ => "Full"
            };
            AppFontSize = preferences.FontSize > 0 ? preferences.FontSize : 14;
            _rowLayoutState.Update(_isCompactConfigLayout, _hideDescriptions, AppFontSize);
            
            SettingsViewModel.UpdateAppFontSize = (fontSize) => {
                AppFontSize = fontSize;
                NotifyFontSizeChanged();
            };


            RefreshGamesCommand = new RelayCommand(async () => await RefreshGamesAsync(reloadGameData: true));
            InstallModCommand = new RelayCommand(async () => await InstallModAsync());
            DismissNewSettingsCommand = new RelayCommand(() =>
            {
                if (SelectedGame == null || _newSettingsTracker == null) return;
                _newSettingsTracker.Dismiss(SelectedGame.Name);
                RebuildConfigCategoryGroups();
            });
            ChangeModSourceCommand = new RelayCommand(async () => await ChangeModSource());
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

            if (!deferInitialRefresh)
            {
                _ = RefreshGamesAsync(reloadGameData: false);
            }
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
                // Run independent background update checks concurrently instead of serially.
                await Task.WhenAll(
                    RunBackgroundCheckAsync("App update", CheckAppUpdateSilently),
                    RunBackgroundCheckAsync("Game data update", CheckGameDataUpdateSilently),
                    RunBackgroundCheckAsync("Description overrides update", CheckDescriptionOverridesUpdateSilently),
                    RunBackgroundCheckAsync("Name overrides update", CheckNameOverridesUpdateSilently),
                    RunBackgroundCheckAsync("UI categories update", CheckForUiCategoriesUpdateAsync),
                    RunBackgroundCheckAsync("FAQ update", CheckForFaqUpdateSilently));
            }
            finally
            {
                IsInitialized = true;
                StartBackgroundUpdateChecks();
            }
        }

        private static async Task RunBackgroundCheckAsync(string name, Func<Task> check)
        {
            try
            {
                await check();
            }
            catch (Exception ex)
            {
                Debug.WriteLine($"{name} check error: {ex.Message}");
            }
        }
        
        private void UpdateGameStatuses()
        {
            var game = SelectedGame;
            if (game == null) return;
            if (Interlocked.CompareExchange(ref _statusPollInFlight, 1, 0) != 0) return;

            _ = ProbeAndApplyGameStatusAsync(game);
        }

        private async Task ProbeAndApplyGameStatusAsync(Game game)
        {
            try
            {
                var snapshot = await Task.Run(() => game.ProbeStatus());
                var dispatcher = App.MainWindow?.DispatcherQueue;
                if (dispatcher != null)
                {
                    dispatcher.TryEnqueue(() => game.ApplyStatus(snapshot));
                }
                else
                {
                    game.ApplyStatus(snapshot);
                }
            }
            catch (Exception ex)
            {
                Debug.WriteLine($"Background status probe error: {ex.Message}");
            }
            finally
            {
                Volatile.Write(ref _statusPollInFlight, 0);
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
            UpdateGameStatuses();
        }
        
        public void StopStatusTimer()
        {
            _statusTimer?.Stop();
        }

        /// <summary>
        /// Starts a single low-overhead background periodic timer (off the UI thread) that checks
        /// for manifest, game data, and app updates using conditional HTTP requests (ETag / 304).
        /// Does zero UI work or disk writes when nothing has changed.
        /// </summary>
        public void StartBackgroundUpdateChecks()
        {
            if (_backgroundUpdateCts != null)
                return;

            var cts = new CancellationTokenSource();
            _backgroundUpdateCts = cts;
            _ = RunPeriodicUpdateLoopAsync(cts.Token);
        }

        public void StopBackgroundUpdateChecks()
        {
            var cts = Interlocked.Exchange(ref _backgroundUpdateCts, null);
            if (cts == null) return;

            try { cts.Cancel(); } catch { }
            cts.Dispose();
        }

        /// <summary>
        /// Triggered when the main window regains focus. Performs a lightweight conditional
        /// manifest check only if the cooldown has elapsed since the last check.
        /// </summary>
        public void RefreshManifestsOnFocusIfStale()
        {
            var token = _backgroundUpdateCts?.Token ?? CancellationToken.None;
            if (token.IsCancellationRequested) return;

            _ = Task.Run(async () =>
            {
                try
                {
                    await _updateService.UpdateManifestsIfStaleAsync(FocusManifestRefreshCooldown, token).ConfigureAwait(false);
                }
                catch (OperationCanceledException) { }
                catch (Exception ex)
                {
                    Debug.WriteLine($"Focus manifest refresh error: {ex.Message}");
                }
            });
        }

        private async Task RunPeriodicUpdateLoopAsync(CancellationToken cancellationToken)
        {
            try
            {
                using var timer = new PeriodicTimer(PeriodicUpdateCheckInterval);
                while (await timer.WaitForNextTickAsync(cancellationToken).ConfigureAwait(false))
                {
                    await RunBackgroundCheckAsync(
                        "Periodic manifest check",
                        () => _updateService.UpdateManifestsIfStaleAsync(PeriodicUpdateCheckInterval, cancellationToken))
                        .ConfigureAwait(false);

                    await RunBackgroundCheckAsync(
                        "Periodic game data check",
                        CheckGameDataUpdateSilently)
                        .ConfigureAwait(false);

                    await RunBackgroundCheckAsync(
                        "Periodic app update check",
                        CheckAppUpdateSilently)
                        .ConfigureAwait(false);
                }
            }
            catch (OperationCanceledException) { }
            catch (Exception ex)
            {
                Debug.WriteLine($"Periodic update loop stopped: {ex.Message}");
            }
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
                var watcherVersion = System.Threading.Interlocked.Increment(ref _configWatcherVersion);
                _configWatcher = new FileSystemWatcher
                {
                    Path = Path.GetDirectoryName(configPath),
                    Filter = Path.GetFileName(configPath),
                    NotifyFilter = NotifyFilters.LastWrite
                };

                _configWatcher.Changed += async (s, e) =>
                {
                    try
                    {
                        await Task.Delay(150);
                        if (watcherVersion != System.Threading.Volatile.Read(ref _configWatcherVersion))
                            return;

                        App.MainWindow?.DispatcherQueue?.TryEnqueue(() =>
                        {
                            if (watcherVersion == System.Threading.Volatile.Read(ref _configWatcherVersion))
                                LoadConfig();
                        });
                    }
                    catch (Exception ex)
                    {
                        Debug.WriteLine($"Config watcher callback error: {ex.Message}");
                    }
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
            System.Threading.Interlocked.Increment(ref _configWatcherVersion);
            if (_configWatcher != null)
            {
                _configWatcher.EnableRaisingEvents = false;
                _configWatcher.Dispose();
                _configWatcher = null;
            }
        }

        private void RefreshGames()
        {
            _ = RefreshGamesAsync(reloadGameData: true);
        }

        public async Task RefreshGamesAsync(bool reloadGameData = true)
        {
            var version = ++_refreshGamesVersion;
            var showOverlay = reloadGameData && _allGames.Count > 0;
            if (showOverlay)
                IsLoading = true;

            // On cold startup, hydrate immediately from the last-detected games cache so the
            // sidebar, artwork, and selected game's configuration appear without waiting for a
            // full multi-store scan. A full background scan still runs immediately after to reconcile.
            var hydratedFromCache = false;
            if (!reloadGameData && _allGames.Count == 0)
            {
                hydratedFromCache = TryHydrateFromDetectedGamesCache();
            }

            var previouslySelectedGameName = SelectedGame?.Name;

            try
            {
                var detectionResult = await Task.Run(() =>
                {
                    if (reloadGameData)
                        GameDatabase.ReloadGameData();

                    return _gameDetectionService.DetectGamesWithNotFound();
                });

                if (version != _refreshGamesVersion)
                    return;

                var sortedDetected = detectionResult.DetectedGames
                    .OrderBy(g => g.DisplayName)
                    .ToList();

                // Persist fresh snapshot for instant next startup (fire-and-forget off UI thread).
                _ = SaveDetectedGamesCacheAsync(sortedDetected);

                var detectedGameKeys = sortedDetected.Select(g => g.Name).ToHashSet();
                var freshNotDetected = detectionResult.NotDetectedGames
                    .Where(gameName => !detectedGameKeys.Contains(gameName))
                    .ToList();

                // If startup already hydrated identical games from cache, avoid resetting UI lists
                // or re-triggering SelectedGame / config reload (zero flicker!).
                if (!hydratedFromCache || HaveDetectedGamesChanged(_allGames, sortedDetected))
                {
                    var selectionToPreserve = SelectedGame?.Name ?? previouslySelectedGameName;
                    _allGames.Clear();
                    _allNotDetectedGames.Clear();

                    foreach (var game in sortedDetected)
                        _allGames.Add(game);

                    foreach (var gameName in freshNotDetected)
                        _allNotDetectedGames.Add(gameName);

                    FilterGames();
                    RestoreGameSelection(selectionToPreserve);
                }

                // On manual refresh (or after adding games), sync thumbnails for any newly discovered
                // games. On initial launch, AppInitializer.RunDeferredNetworkSyncAsync already runs sync.
                if (reloadGameData || _allGames.Any(g => UnsupportedGameLayout.IsUnsupportedGameKey(g.Name)))
                {
                    SyncThumbnailsInBackground();
                }

                UpdatePathIssueStatus();
                _ = CheckAllGameVersionsAsync();
            }
            catch (Exception ex)
            {
                System.Diagnostics.Debug.WriteLine($"Error during game refresh: {ex.Message}");
                ShowGameDetectionErrorDialog(ex.Message);
            }
            finally
            {
                if (showOverlay && version == _refreshGamesVersion)
                    IsLoading = false;
            }
        }

        private bool TryHydrateFromDetectedGamesCache()
        {
            try
            {
                var cache = _dataService.LoadData<DetectedGamesCache>("detected_games_cache.json");
                if (cache?.Games == null || cache.Games.Count == 0)
                    return false;

                var supported = GameDatabase.SupportedGames;
                if (supported == null || supported.Count == 0)
                    return false;

                var hydrated = new List<Game>();
                var hydratedKeys = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

                foreach (var entry in cache.Games)
                {
                    if (entry == null || string.IsNullOrWhiteSpace(entry.Name) || string.IsNullOrWhiteSpace(entry.Path))
                        continue;

                    // Skip unsupported manual entries in the quick cache; full scan loads their dynamic config.
                    if (UnsupportedGameLayout.IsUnsupportedGameKey(entry.Name))
                        continue;

                    if (!supported.TryGetValue(entry.Name, out var config))
                        continue;

                    if (!Directory.Exists(entry.Path))
                        continue;

                    var displayName = !string.IsNullOrEmpty(config.full_name)
                        ? config.full_name
                        : (!string.IsNullOrEmpty(config.game_name) ? config.game_name : entry.DisplayName);

                    var game = new Game
                    {
                        Name = entry.Name,
                        DisplayName = displayName,
                        Path = entry.Path,
                        Platform = entry.Platform,
                        IsInstalled = true,
                        SteamAppId = entry.SteamAppId,
                        EpicAppId = entry.EpicAppId,
                        Config = config,
                        CachedExecutablePath = entry.CachedExecutablePath,
                        CachedUE4SSPath = entry.CachedUE4SSPath,
                        ThumbnailPath = entry.ThumbnailPath,
                        HasUltraPlus = entry.HasUltraPlus,
                        HasUltraPlusPak = entry.HasUltraPlusPak,
                        HasUltraPlusUE4SS = entry.HasUltraPlusUE4SS
                    };

                    if (hydratedKeys.Add(game.Name))
                        hydrated.Add(game);
                }

                if (hydrated.Count == 0)
                    return false;

                _allGames.Clear();
                _allNotDetectedGames.Clear();

                foreach (var game in hydrated.OrderBy(g => g.DisplayName))
                    _allGames.Add(game);

                foreach (var kvp in supported)
                {
                    if (!hydratedKeys.Contains(kvp.Key))
                        _allNotDetectedGames.Add(kvp.Value.game_name ?? kvp.Key);
                }

                FilterGames();
                RestoreGameSelection(null);
                return true;
            }
            catch (Exception ex)
            {
                Debug.WriteLine($"Detected games cache hydration skipped: {ex.Message}");
                return false;
            }
        }

        private async Task SaveDetectedGamesCacheAsync(List<Game> detectedGames)
        {
            try
            {
                var cache = new DetectedGamesCache
                {
                    UpdatedUtc = DateTime.UtcNow,
                    Games = detectedGames
                        .Where(g => g != null && !UnsupportedGameLayout.IsUnsupportedGameKey(g.Name))
                        .Select(g => new DetectedGameCacheEntry
                        {
                            Name = g.Name,
                            DisplayName = g.DisplayName,
                            Path = g.Path,
                            Platform = g.Platform,
                            SteamAppId = g.SteamAppId,
                            EpicAppId = g.EpicAppId,
                            CachedExecutablePath = g.CachedExecutablePath,
                            CachedUE4SSPath = g.CachedUE4SSPath,
                            ThumbnailPath = g.ThumbnailPath,
                            HasUltraPlus = g.HasUltraPlus,
                            HasUltraPlusPak = g.HasUltraPlusPak,
                            HasUltraPlusUE4SS = g.HasUltraPlusUE4SS
                        })
                        .ToList()
                };

                await _dataService.SaveDataAsync("detected_games_cache.json", cache).ConfigureAwait(false);
            }
            catch (Exception ex)
            {
                Debug.WriteLine($"Unable to save detected games cache: {ex.Message}");
            }
        }

        private static bool HaveDetectedGamesChanged(IReadOnlyList<Game> current, IReadOnlyList<Game> incoming)
        {
            if (current.Count != incoming.Count)
                return true;

            for (var i = 0; i < current.Count; i++)
            {
                var a = current[i];
                var b = incoming[i];
                if (!string.Equals(a.Name, b.Name, StringComparison.OrdinalIgnoreCase) ||
                    !string.Equals(a.Path, b.Path, StringComparison.OrdinalIgnoreCase) ||
                    !string.Equals(a.Platform, b.Platform, StringComparison.OrdinalIgnoreCase) ||
                    !string.Equals(a.CachedExecutablePath, b.CachedExecutablePath, StringComparison.OrdinalIgnoreCase) ||
                    !string.Equals(a.CachedUE4SSPath, b.CachedUE4SSPath, StringComparison.OrdinalIgnoreCase) ||
                    !string.Equals(a.ThumbnailPath, b.ThumbnailPath, StringComparison.OrdinalIgnoreCase) ||
                    a.HasUltraPlus != b.HasUltraPlus ||
                    a.HasUltraPlusPak != b.HasUltraPlusPak ||
                    a.HasUltraPlusUE4SS != b.HasUltraPlusUE4SS ||
                    !string.Equals(a.ModSourceDisplay, b.ModSourceDisplay, StringComparison.Ordinal) ||
                    !string.Equals(a.ModSourceError, b.ModSourceError, StringComparison.Ordinal))
                {
                    return true;
                }
            }

            return false;
        }

        /// <summary>
        /// Reselects the game that was open before the refresh, falling back to the game from the
        /// previous app session and then to the first game in the list.
        /// </summary>
        private void RestoreGameSelection(string previouslySelectedGameName)
        {
            if (!_allGames.Any())
            {
                SelectedGame = null;
                return;
            }

            if (!string.IsNullOrEmpty(previouslySelectedGameName))
            {
                var previousGame = _allGames.FirstOrDefault(g =>
                    g.Name.Equals(previouslySelectedGameName, StringComparison.OrdinalIgnoreCase));
                if (previousGame != null)
                {
                    SelectedGame = previousGame;
                    return;
                }
            }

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
                Debug.WriteLine($"Error restoring last selected game: {ex.Message}");
                if (_allGames.Any())
                {
                    SelectedGame = _allGames.First();
                }
            }
        }

        private async Task ChangeModSource()
        {
            var game = SelectedGame;
            if (game == null || IsLoading) return;
            var preferences = _dataService.LoadData<UserPreferences>("preferences.json");
            preferences.GenericModOverrides ??= new Dictionary<string, GenericModOverride>();
            preferences.GenericModOverrides.TryGetValue(game.Name, out var current);
            var selector = new ComboBox
            {
                Header = "Mod source",
                ItemsSource = new[] { "Automatic", "UE4 Generic", "UE5 Generic" },
                SelectedIndex = current == null ? 0 : current.EngineVersion == 4 ? 1 : 2
            };
            var executable = new TextBox
            {
                Header = "Game executable (correct this if detection is wrong)",
                Text = current?.ExecutablePath ?? game.GetExecutablePath() ?? string.Empty
            };
            var panel = new StackPanel { Spacing = 12 };
            panel.Children.Add(selector);
            panel.Children.Add(executable);
            panel.Children.Add(new TextBlock
            {
                Text = "Switching sources removes the tracked current mod first, then opens installation for the selected source. You will choose whether to retain UE4SS. Saved library presets remain available. If installation is cancelled or fails after removal, the old mod is not restored. Generic compatibility is not guaranteed. Close the game before continuing.",
                TextWrapping = TextWrapping.Wrap
            });
            var dialog = new ContentDialog
            {
                Title = $"Mod Source — {game.DisplayName}", Content = panel,
                PrimaryButtonText = "Switch and Install", CloseButtonText = "Cancel",
                XamlRoot = App.MainWindow.Content.XamlRoot
            };
            if (await dialog.ShowAsync() != ContentDialogResult.Primary) return;
            IsLoading = true;
            try
            {
                game.UpdateStatus();
                if (game.Status.IsRunning)
                    throw new InvalidOperationException("Close the game before changing its mod source.");
                GenericModOverride source = selector.SelectedIndex == 0 ? null : new GenericModOverride
                {
                    EngineVersion = selector.SelectedIndex == 1 ? 4 : 5,
                    ExecutablePath = executable.Text.Trim()
                };
                // Validate the target layout before removing any installed files.
                var target = source == null ? null : _gameDetectionService.CreateGenericOverride(game, source);
                target?.UpdateStatus();
                if (target?.Status.IsRunning == true)
                    throw new InvalidOperationException("Close the target game before installing the generic mod.");
                if (game.HasUltraPlus && !await _modService.UninstallMod(game)) return;

                // Reload preferences after dialogs so unrelated preference changes are preserved.
                preferences = _dataService.LoadData<UserPreferences>("preferences.json");
                preferences.GenericModOverrides ??= new Dictionary<string, GenericModOverride>();
                if (source == null) preferences.GenericModOverrides.Remove(game.Name);
                else preferences.GenericModOverrides[game.Name] = source;
                _dataService.SaveData("preferences.json", preferences);

                if (target == null)
                {
                    RefreshGames();
                    IsLoading = true;
                    target = _allGames.FirstOrDefault(item => item.Name == game.Name)
                        ?? throw new InvalidOperationException("Automatic detection could not find this game. Add its correct executable manually.");
                }
                else
                {
                    var index = _allGames.IndexOf(game);
                    if (index >= 0) _allGames[index] = target;
                    FilterGames();
                }
                SelectedGame = target;
                await _modService.InstallMod(target);
            }
            catch (Exception exception)
            {
                Debug.WriteLine($"Mod source switch failed: {exception}");
                await ShowPresetMessage("Mod Source Change", exception.Message);
            }
            finally
            {
                var selected = SelectedGame;
                if (selected != null)
                {
                    var (hasPak, hasUE4SS, _) = _gameDetectionService.CheckUltraPlusComponents(selected, selected.Name);
                    selected.UpdateUltraPlusStatus(hasPak, hasUE4SS);
                    SelectedGame = selected;
                }
                IsLoading = false;
            }
        }

        internal async Task<Game> ResolveDropTargetAsync(DroppedMod archive)
        {
            var matches = _allGames.Where(archive.Matches).ToList();
            if (matches.Count == 0 && _allGames.FirstOrDefault(g => archive.Matches(g, platformRequired: false)) is Game otherStore)
            {
                var variant = otherStore.Platform == "GamePass" ? "the -gamepass archive" : "the archive without -gamepass";
                throw new InvalidDataException($"{otherStore.DisplayName} is installed through {otherStore.Platform}. Drop {variant} for this game.");
            }
            if (matches.Count == 0 && archive.CanInspectStandalone)
            {
                // Inspect the actual package before offering unrelated games. A full game
                // build (including one for the wrong store) must never use this fallback.
                IsLoading = true;
                try
                {
                    if (!await _modService.PrepareDropAsync(archive)) return null;
                    if (await Task.Run(archive.DetectStandalone))
                    {
                        var candidates = _allGames.Where(archive.Matches).ToArray();
                        matches = await Task.Run(() => candidates.Where(g => DroppedMod.Ue4ssDirectory(g) != null).ToList());
                        if (matches.Count == 0)
                            throw new InvalidDataException("Install UE4SS for a game before adding this standalone mod.");
                    }
                }
                finally { IsLoading = false; }
            }
            if (matches.Count == 0)
                throw new InvalidDataException($"No installed game matches {archive.FileName}.\n\nCheck the game name, mod source and Game Pass version, or add the game first.");
            if (matches.Count == 1 && archive.StandaloneName == null) return matches[0];

            // Generic UE builds and standalone UE4SS add-ons can have many valid targets.
            var choices = new ComboBox { PlaceholderText = "Select a game", HorizontalAlignment = HorizontalAlignment.Stretch };
            foreach (var game in matches)
                choices.Items.Add($"{game.DisplayName} ({game.Platform}) — {game.Path}");
            var dialog = new ContentDialog
            {
                Title = archive.StandaloneName == null ? "Choose a game for this archive" : $"Choose a game for {archive.StandaloneName}",
                Content = new StackPanel
                {
                    Spacing = 12,
                    Children = { new TextBlock { Text = archive.FileName, TextWrapping = TextWrapping.Wrap }, choices }
                },
                PrimaryButtonText = "Continue",
                IsPrimaryButtonEnabled = false,
                CloseButtonText = "Cancel",
                XamlRoot = App.MainWindow.Content.XamlRoot
            };
            choices.SelectionChanged += (_, _) => dialog.IsPrimaryButtonEnabled = choices.SelectedIndex >= 0;
            return await dialog.ShowAsync() == ContentDialogResult.Primary ? matches[choices.SelectedIndex] : null;
        }

        internal async Task InstallModAsync(DroppedMod archive = null)
        {
            var target = SelectedGame;
            if (target == null || IsLoading) return;
            if (archive == null) await _guidanceService.ShowInstallModGuidanceAsync();

            IsLoading = true;
            try
            {
                try
                {
                    var success = await _modService.InstallMod(target, archive);
                    if (success)
                    {
                        if (archive?.StandaloneName != null || archive?.FindAddon(target) != null)
                        {
                            await LoadAddonsAsync();
                            return;
                        }
                        var (hasPak, hasUE4SS, _) = _gameDetectionService.CheckUltraPlusComponents(target, target.Name);
                        target.UpdateUltraPlusStatus(hasPak, hasUE4SS);
                        if (!ReferenceEquals(target, SelectedGame)) return;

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
                    var (hasPak, hasUE4SS, _) = _gameDetectionService.CheckUltraPlusComponents(SelectedGame, SelectedGame.Name);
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
                    var (hasPak, hasUE4SS, _) = _gameDetectionService.CheckUltraPlusComponents(SelectedGame, SelectedGame.Name);
                    SelectedGame.UpdateUltraPlusStatus(hasPak, hasUE4SS);
                    
                    OnPropertyChanged(nameof(SelectedGame));
                    OnPropertyChanged(nameof(CanInstall));
                    OnPropertyChanged(nameof(CanUpdate));
                    OnPropertyChanged(nameof(ShowConfig));
                    ConfigSettings.Clear();
                    await LoadAddonsAsync();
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
                    configPath = ExecutableDirectoryLayout.GetConfigPath(Path.Combine(winFolder, ExecutableDirectoryLayout.UE4SSDirectoryName));
                }
            }
            
            if (configPath != null)
            {
                var mainWindow = (Views.MainWindow)App.MainWindow;
                var mainPage = (Views.MainPage)mainWindow.Content;
                mainPage.NavigateToConfig(configPath);
            }
        }
        
        private int _settingHighlightDurationSeconds = 30;

        public void UpdateSettingHighlightDuration(int seconds)
        {
            _settingHighlightDurationSeconds = SettingHighlightPolicy.NormalizeDuration(seconds);
            foreach (var setting in ConfigSettings)
                setting.ConfigureHighlighting(_settingHighlightDurationSeconds);
        }

        private async Task LoadConfigForSelectedGameAsync(Game targetGame)
        {
            var loadVersion = ++_configLoadVersion;

            if (targetGame?.HasUltraPlus != true)
            {
                ClearLoadedConfig();
                return;
            }

            // Capture display flags before offloading disk I/O so background work touches no mutable VM state.
            var showCategories = _showCategories;
            var useFriendlyNames = _useFriendlySettingNames;
            var showDefaults = _showDefaults;
            var showPerformanceCost = _showPerformanceCost;
            var highlightDurationSeconds = _settingHighlightDurationSeconds;

            try
            {
                var prepared = await Task.Run<(string ConfigPath, List<ConfigSetting> Settings, List<string> PresetNames, Visibility KeybindsVis, Visibility RayReconstructionVis)?>(() =>
                {
                    var configPath = targetGame.GetConfigPath();
                    if (configPath == null || !File.Exists(configPath))
                        return null;

                    var settings = _configService.LoadConfig(configPath, targetGame);
                    var categories = _configService.CategorizeSettings(settings);
                    var categoryOrder = categories.Select((c, i) => new { c.Name, Index = i })
                        .GroupBy(x => x.Name)
                        .ToDictionary(g => g.Key, g => g.First().Index);

                    settings = showCategories
                        ? settings.OrderBy(s => categoryOrder.GetValueOrDefault(s.Category, int.MaxValue)).ToList()
                        : settings.OrderBy(s => s.DisplayName).ToList();

                    var enableKeybindsValue = settings
                        .FirstOrDefault(setting => setting.Key == "EnableKeybinds")?.Value;

                    string lastCategory = null;
                    foreach (var setting in settings)
                    {
                        setting.UseFriendlyName = useFriendlyNames;
                        setting.ShowDefaults = showDefaults;
                        setting.ShowPerformanceCost = showPerformanceCost;
                        setting.ShowKeybindIndicator = KeybindIndicatorPolicy.ShouldShow(
                            enableKeybindsValue,
                            setting.Keybind);
                        setting.ShowCategoryHeader = showCategories && setting.Category != lastCategory;
                        if (setting.ShowCategoryHeader) lastCategory = setting.Category;
                        // Pre-warm cached numeric/enum option list off the UI thread.
                        _ = setting.DisplayOptions;
                    }

                    // Scan presets ONCE and migrate custom presets off the UI thread.
                    var rawPresets = _configService.GetAvailablePresets(configPath, targetGame);
                    MigrateCustomPresetsToLibrary(targetGame, configPath, rawPresets);
                    var orderedPresets = rawPresets.OrderBy(p =>
                        p.StartsWith("uplus_", StringComparison.OrdinalIgnoreCase)
                            ? -1
                            : Array.IndexOf(QualityPresetOrder, p.ToLower()));
                    var presetNames = _presetLibraryService
                        .GetAvailablePresetNames(targetGame.Name, orderedPresets)
                        .ToList();

                    var (keybindsVis, rrVis) = ProbeCapabilityButtons(targetGame, configPath, settings);

                    return (configPath, settings, presetNames, keybindsVis, rrVis);
                });

                if (loadVersion != _configLoadVersion || !ReferenceEquals(SelectedGame, targetGame))
                    return;

                if (prepared == null)
                {
                    ClearLoadedConfig();
                    return;
                }

                var (configPath, settings, presetNames, keybindsVis, rrVis) = prepared.Value;

                foreach (var existing in ConfigSettings)
                    existing.PropertyChanged -= Setting_PropertyChanged;

                ConfigSettings.Clear();
                StandardSettings.Clear();
                AvailablePresets.Clear();

                foreach (var setting in settings)
                {
                    setting.Layout = _rowLayoutState;
                    setting.ConfigureHighlighting(highlightDurationSeconds);
                    setting.PropertyChanged += Setting_PropertyChanged;
                    ConfigSettings.Add(setting);
                    StandardSettings.Add(setting);
                }

                ObserveConfigSettings();
                RebuildConfigCategoryGroups();

                AvailablePresets.Add(SavePresetAction);
                AvailablePresets.Add(ManageSavedPresetsAction);
                AvailablePresets.Add(ImportPresetAction);
                foreach (var preset in presetNames)
                    AvailablePresets.Add(preset);

                ShowKeybindsButton = keybindsVis;
                ShowRayReconstructionButton = rrVis;
                StartConfigWatcher();
            }
            catch (Exception ex)
            {
                System.Diagnostics.Debug.WriteLine($"Async config load error: {ex.Message}");
            }
        }

        private void ClearLoadedConfig()
        {
            foreach (var existing in ConfigSettings)
                existing.PropertyChanged -= Setting_PropertyChanged;

            ConfigSettings.Clear();
            StandardSettings.Clear();
            RebuildConfigCategoryGroups();
            AvailablePresets.Clear();
            ShowKeybindsButton = Visibility.Collapsed;
            ShowRayReconstructionButton = Visibility.Collapsed;
            StopConfigWatcher();
        }

        private void LoadConfig()
        {
            try
            {
                // Supersede any in-flight async switch load so it cannot overwrite this explicit load.
                ++_configLoadVersion;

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
                                ObserveConfigSettings();
                                RebuildConfigCategoryGroups();
                                _ = RefreshCapabilityButtonsAsync(SelectedGame, configPath, ConfigSettings.ToList());
                                return;
                            }
                            // New settings detected, fall through to full reload
                        }
                        
                        // Full load for first time or when no settings exist
                        foreach (var existing in ConfigSettings)
                            existing.PropertyChanged -= Setting_PropertyChanged;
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
                            settings = settings.OrderBy(s => s.DisplayName).ToList();
                        }

                        var enableKeybindsValue = settings
                            .FirstOrDefault(setting => setting.Key == "EnableKeybinds")?.Value;
                        
                        foreach (var setting in settings)
                        {
                            setting.Layout = _rowLayoutState;
                            setting.ConfigureHighlighting(_settingHighlightDurationSeconds);
                            setting.PropertyChanged += Setting_PropertyChanged;
                            setting.UseFriendlyName = _useFriendlySettingNames;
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
                        ObserveConfigSettings();
                        RebuildConfigCategoryGroups();
                        
                        LoadPresets(configPath);
                        _ = RefreshCapabilityButtonsAsync(SelectedGame, configPath, ConfigSettings.ToList());
                        StartConfigWatcher();
                    }
                    else
                    {
                        ClearLoadedConfig();
                    }
                }
                else
                {
                    ClearLoadedConfig();
                }
            }
            catch (Exception ex)
            {
                System.Diagnostics.Debug.WriteLine($"Config load error: {ex.Message}");
            }
        }

        private NewSettingsTracker _newSettingsTracker;
        public bool HasNewSettings => SelectedGame != null && _newSettingsTracker != null &&
            ConfigSettings.Any(setting => _newSettingsTracker.IsNew(SelectedGame.Name, setting.Key));

        private void ObserveConfigSettings()
        {
            if (SelectedGame == null || ConfigSettings.Count == 0) return;
            _newSettingsTracker ??= new NewSettingsTracker(
                _dataService.LoadData<Dictionary<string, HashSet<string>>>("known_config_settings.json"));
            if (_newSettingsTracker.Observe(SelectedGame.Name, ConfigSettings.Select(setting => setting.Key)))
            {
                try
                {
                    _dataService.SaveData("known_config_settings.json", _newSettingsTracker.KnownSettings);
                }
                catch (Exception exception)
                {
                    Debug.WriteLine($"Unable to save known configuration settings: {exception.Message}");
                }
            }
        }

        private void RebuildConfigCategoryGroups()
        {
            OnPropertyChanged(nameof(HasNewSettings));
            StandardConfigCategories.Clear();
            AvailableConfigCategories.Clear();

            var query = ConfigSearchText.Trim();
            var hasQuery = query.Length > 0;
            bool Matches(ConfigSetting setting) => !hasQuery
                || ContainsSearchText(setting.DisplayName, query)
                || ContainsSearchText(setting.Key, query)
                || ContainsSearchText(setting.Description, query)
                || ContainsSearchText(setting.Category, query)
                || ContainsSearchText(setting.Value, query);

            bool IsNew(ConfigSetting setting) => SelectedGame != null &&
                _newSettingsTracker?.IsNew(SelectedGame.Name, setting.Key) == true;
            var newSettings = StandardSettings.Where(setting => IsNew(setting) && Matches(setting)).ToList();
            if (newSettings.Count > 0)
            {
                var group = new ConfigCategoryGroup { Name = "New Settings", ShowHeader = true, Layout = _rowLayoutState };
                foreach (var setting in newSettings) group.Settings.Add(setting);
                StandardConfigCategories.Add(group);
                AvailableConfigCategories.Add(group.Name);
            }
            AddCategoryGroups(StandardSettings.Where(setting => !IsNew(setting) && Matches(setting)), StandardConfigCategories, hasQuery);

            foreach (var category in StandardSettings
                         .Select(setting => GetConfigCategoryName(setting.Category))
                         .Distinct(StringComparer.OrdinalIgnoreCase))
            {
                AvailableConfigCategories.Add(category);
            }

            RebuildVisibleConfigItems();

            var matchCount = StandardConfigCategories.Sum(group => group.Count);
            ConfigSearchSummary = hasQuery ? $"{matchCount} of {ConfigSettings.Count}" : string.Empty;
            HasNoConfigSearchResults = hasQuery && matchCount == 0;
        }

        private void RebuildVisibleConfigItems()
        {
            VisibleConfigItems.Clear();
            foreach (var group in StandardConfigCategories)
            {
                if (group.ShowHeader)
                    VisibleConfigItems.Add(group);

                if (!group.IsCollapsed)
                {
                    foreach (var setting in group.Settings)
                        VisibleConfigItems.Add(setting);
                }
            }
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
                    Layout = _rowLayoutState,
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

            var changed = false;
            foreach (var category in StandardConfigCategories
                         .Where(group => string.Equals(group.Name, categoryName, StringComparison.OrdinalIgnoreCase)))
            {
                if (category.IsCollapsed != collapsed)
                {
                    category.IsCollapsed = collapsed;
                    changed = true;
                }
            }

            if (changed)
                RebuildVisibleConfigItems();
        }

        private void SetAllConfigCategoriesCollapsed(bool collapsed)
        {
            var changed = false;
            foreach (var category in StandardConfigCategories.Where(group => group.ShowHeader))
            {
                if (collapsed)
                    _collapsedConfigCategories.Add(category.Name);
                else
                    _collapsedConfigCategories.Remove(category.Name);

                if (category.IsCollapsed != collapsed)
                {
                    category.IsCollapsed = collapsed;
                    changed = true;
                }
            }

            if (changed)
                RebuildVisibleConfigItems();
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
                foreach (var existing in ConfigSettings)
                    existing.PropertyChanged -= Setting_PropertyChanged;
                ConfigSettings.Clear();
                StandardSettings.Clear();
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
            var presets = _configService.GetAvailablePresets(configPath, SelectedGame);
            MigrateCustomPresetsToLibrary(SelectedGame, configPath, presets);
            RefreshPresetList(configPath, presets);
        }

        private void RefreshPresetList(string configPath, List<string> preloadedPresets = null)
        {
            AvailablePresets.Clear();
            AvailablePresets.Add(SavePresetAction);
            AvailablePresets.Add(ManageSavedPresetsAction);
            AvailablePresets.Add(ImportPresetAction);
            var presets = preloadedPresets ?? _configService.GetAvailablePresets(configPath, SelectedGame);
            var orderedPresets = presets.OrderBy(p => p.StartsWith("uplus_", StringComparison.OrdinalIgnoreCase) ? -1 : Array.IndexOf(QualityPresetOrder, p.ToLower()));
            foreach (var preset in _presetLibraryService.GetAvailablePresetNames(SelectedGame?.Name, orderedPresets))
            {
                AvailablePresets.Add(preset);
            }
        }

        /// <summary>
        /// Copies custom presets created by earlier manager versions out of the game folder the
        /// first time they are seen. Existing library entries are never overwritten by migration.
        /// </summary>
        private void MigrateCustomPresetsToLibrary(Game targetGame, string configPath, IEnumerable<string> presetNames)
        {
            if (targetGame == null) return;

            foreach (var presetName in presetNames)
            {
                try
                {
                    if (!_configService.IsCustomPreset(configPath, presetName, targetGame)) continue;

                    var values = _configService.GetPresetValues(configPath, presetName, targetGame);
                    if (values == null || values.Count == 0) continue;

                    var description = _configService.GetPresetDescription(configPath, presetName, targetGame);
                    _presetLibraryService.ImportPresetIfMissing(
                        targetGame.Name,
                        targetGame.DisplayName,
                        presetName,
                        description,
                        values);
                }
                catch (Exception ex)
                {
                    Debug.WriteLine($"Unable to migrate preset '{presetName}' to the saved library: {ex.Message}");
                }
            }
        }
        
        public async void ApplyPreset(string presetName)
        {
            if (SelectedGame?.HasUltraPlus == true && !string.IsNullOrEmpty(presetName))
            {
                var savedPreset = _presetLibraryService.GetPreset(SelectedGame.Name, presetName);
                if (savedPreset != null)
                {
                    await RestoreSavedPreset(savedPreset);
                    return;
                }

                var configPath = SelectedGame.GetConfigPath();
                if (configPath != null)
                {
                    try
                    {
                        foreach (var setting in ConfigSettings)
                            setting.PropertyChanged -= Setting_PropertyChanged;

                        var oldValues = SnapshotSettingValues();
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
                        {
                            setting.PropertyChanged -= Setting_PropertyChanged;
                            setting.PropertyChanged += Setting_PropertyChanged;
                        }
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
                    setting.HighlightChange();
                    _configService.UpdatePerformanceCost(setting);
                }
            }

            var firstChanged = GetFirstVisibleChangedSetting(oldValues);
            if (firstChanged != null)
            {
                SetConfigCategoryCollapsed(GetConfigCategoryName(firstChanged.Category), false);
                ScrollToSettingRequested?.Invoke(firstChanged);
            }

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
        /// Returns a staged clone of a setting, independent of its display category.
        /// </summary>
        public ConfigSetting GetWizardSetting(string key)
        {
            return ConfigSettings
                .FirstOrDefault(s => string.Equals(s.Key, key, StringComparison.OrdinalIgnoreCase))
                ?.Clone();
        }

        /// <summary>
        /// Returns true when the selected game has a saved default config file that the wizard can
        /// restore, i.e. a full "reset all settings" is possible.
        /// </summary>
        private Dictionary<string, string> SnapshotSettingValues()
        {
            var snapshot = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            foreach (var setting in ConfigSettings)
            {
                if (!string.IsNullOrEmpty(setting?.Key))
                    snapshot[setting.Key] = setting.Value;
            }
            return snapshot;
        }

        public bool CanResetToDefaults()
        {
            var configPath = SelectedGame?.GetConfigPath();
            if (SelectedGame?.HasUltraPlus != true || configPath == null)
                return false;

            var defaultPath = Path.ChangeExtension(configPath, ".default");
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
            var oldValues = SnapshotSettingValues();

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
                if (hasOverrides && ApplyOverrideValues(overrides) > 0)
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
                {
                    setting.PropertyChanged -= Setting_PropertyChanged;
                    setting.PropertyChanged += Setting_PropertyChanged;
                }
            }
        }

        /// <summary>
        /// Applies a set of key/value overrides to the live settings, validating each value against
        /// the setting's options and numeric range. Returns the number of compatible values applied.
        /// </summary>
        private int ApplyOverrideValues(IReadOnlyDictionary<string, string> overrides, IEnumerable<ConfigSetting> targetSettings = null)
        {
            if (overrides == null || overrides.Count == 0) return 0;

            var appliedCount = 0;
            var settings = targetSettings ?? ConfigSettings;

            foreach (var kvp in overrides)
            {
                var setting = settings.FirstOrDefault(s =>
                    string.Equals(s.Key, kvp.Key, StringComparison.OrdinalIgnoreCase));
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

                if (setting.Options != null && setting.Options.Length > 0)
                {
                    var compatibleOption = setting.Options.FirstOrDefault(option =>
                        string.Equals(option, value, StringComparison.OrdinalIgnoreCase));
                    if (compatibleOption == null) continue;
                    value = compatibleOption;
                }

                setting.Value = value;
                appliedCount++;
            }

            return appliedCount;
        }

        private async Task SavePreset()
        {
            if (SelectedGame?.HasUltraPlus != true) return;
            if (!ConfigSettings.Any()) return;

            await _guidanceService.ShowSavePresetGuidanceAsync();

            var nameBox = new TextBox
            {
                Header = "Name",
                PlaceholderText = "Enter preset name",
                MaxLength = GamePresetLibraryService.MaximumNameLength
            };
            var descriptionBox = new TextBox
            {
                Header = "Description",
                PlaceholderText = "What is this preset for?",
                AcceptsReturn = true,
                TextWrapping = TextWrapping.Wrap,
                MinHeight = 96,
                MaxLength = GamePresetLibraryService.MaximumDescriptionLength
            };
            var content = new StackPanel { Spacing = 12 };
            content.Children.Add(new TextBlock
            {
                Text = "The preset is stored by Ultra+ Mod Manager for this game, so it can be restored after the game or mod is reinstalled.",
                TextWrapping = TextWrapping.Wrap,
                Opacity = 0.8
            });
            content.Children.Add(nameBox);
            content.Children.Add(descriptionBox);

            var dialog = new ContentDialog
            {
                Title = "Save Preset",
                Content = content,
                PrimaryButtonText = "Save",
                CloseButtonText = "Cancel",
                IsPrimaryButtonEnabled = false,
                DefaultButton = ContentDialogButton.Primary,
                XamlRoot = App.MainWindow.Content.XamlRoot
            };
            nameBox.TextChanged += (_, _) =>
                dialog.IsPrimaryButtonEnabled = GamePresetLibraryService.ValidatePresetName(nameBox.Text) == null;

            var result = await dialog.ShowAsync();
            if (result == ContentDialogResult.Primary)
            {
                var presetName = nameBox.Text.Trim();
                var description = descriptionBox.Text.Trim();
                var existingSavedPreset = _presetLibraryService.GetPreset(SelectedGame.Name, presetName);

                if (existingSavedPreset != null)
                {
                    var overwriteDialog = new ContentDialog
                    {
                        Title = "Replace Saved Preset?",
                        Content = $"A preset named '{presetName}' already exists for {SelectedGame.DisplayName}. Replace it with the current configuration and description?",
                        PrimaryButtonText = "Replace",
                        CloseButtonText = "Cancel",
                        XamlRoot = App.MainWindow.Content.XamlRoot
                    };
                    if (await overwriteDialog.ShowAsync() != ContentDialogResult.Primary) return;
                }

                try
                {
                    var settings = ConfigSettings.ToDictionary(
                        setting => setting.Key,
                        setting => setting.Value,
                        StringComparer.OrdinalIgnoreCase);
                    _presetLibraryService.SavePreset(
                        SelectedGame.Name,
                        SelectedGame.DisplayName,
                        presetName,
                        description,
                        settings);
                    var configPath = SelectedGame.GetConfigPath();
                    if (configPath != null) RefreshPresetList(configPath);
                }
                catch (Exception ex)
                {
                    Debug.WriteLine($"Unable to save persistent preset '{presetName}': {ex.Message}");
                    await ShowPresetMessage("Save Failed", "The preset could not be saved. Please try again.");
                }
            }
        }

        public async Task ApplyPresetHotkey(SavedGamePreset preset, string foregroundExecutable)
        {
            if (IsLoading) return;
            var game = _allGames.FirstOrDefault(item =>
                string.Equals(item.Name, preset.GameKey, StringComparison.OrdinalIgnoreCase));
            if (game?.HasUltraPlus != true || !string.Equals(game.GetExecutablePath(),
                foregroundExecutable, StringComparison.OrdinalIgnoreCase)) return;

            var configPath = game.GetConfigPath();
            if (configPath == null) return;
            var currentPreset = _presetLibraryService.GetPreset(game.Name, preset.Name);
            if (currentPreset == null) return;
            var settings = _configService.LoadConfig(configPath, game);
            if (ApplyOverrideValues(currentPreset.Settings, settings) == 0) return;
            await _configService.SaveConfig(configPath, settings);
            Debug.WriteLine($"Applied preset shortcut '{preset.Name}' for {game.Name}.");
        }

        public IReadOnlyList<SavedGamePreset> GetAllSavedPresets()
        {
            return _presetLibraryService.GetAllPresets();
        }

        /// <summary>
        /// Applies a durable preset to the selected game's installed configuration. Presets from
        /// another game import only keys and values compatible with the target game's settings.
        /// </summary>
        public async Task<bool> RestoreSavedPreset(SavedGamePreset preset)
        {
            if (preset == null || SelectedGame?.HasUltraPlus != true) return false;

            var configPath = SelectedGame.GetConfigPath();
            if (configPath == null) return false;
            var isCrossGameImport = !string.Equals(
                preset.GameKey,
                SelectedGame.Name,
                StringComparison.OrdinalIgnoreCase);

            var oldValues = ConfigSettings.ToDictionary(setting => setting.Key, setting => setting.Value);
            try
            {
                foreach (var setting in ConfigSettings)
                    setting.PropertyChanged -= Setting_PropertyChanged;

                var appliedCount = ApplyOverrideValues(preset.Settings);
                if (appliedCount == 0)
                {
                    await ShowPresetMessage(
                        "Preset Not Compatible",
                        isCrossGameImport
                            ? $"'{preset.Name}' from {preset.GameDisplayName} has no compatible settings in {SelectedGame.DisplayName}."
                            : "None of the saved settings are available in the currently installed version of this game's mod.");
                    return false;
                }

                await _configService.SaveConfig(configPath, ConfigSettings.ToList());
                HighlightAndScrollChanges(oldValues);

                if (isCrossGameImport)
                {
                    var totalCount = preset.Settings?.Count ?? 0;
                    await ShowPresetMessage(
                        "Preset Imported",
                        $"Imported {appliedCount} of {totalCount} settings from '{preset.Name}' for {preset.GameDisplayName} into {SelectedGame.DisplayName}. Unsupported settings and values were skipped.");
                }

                return true;
            }
            catch (Exception ex)
            {
                Debug.WriteLine($"Unable to restore saved preset '{preset.Name}': {ex.Message}");
                await ShowPresetMessage("Restore Failed", "The saved preset could not be restored. Please try again.");
                return false;
            }
            finally
            {
                foreach (var setting in ConfigSettings)
                {
                    setting.PropertyChanged -= Setting_PropertyChanged;
                    setting.PropertyChanged += Setting_PropertyChanged;
                }
            }
        }

        public async Task<bool> DeleteSavedPreset(SavedGamePreset preset)
        {
            if (preset == null) return false;

            var confirmDialog = new ContentDialog
            {
                Title = "Delete Saved Preset",
                Content = $"Permanently delete '{preset.Name}' from the saved preset library for {preset.GameDisplayName}?",
                PrimaryButtonText = "Delete",
                CloseButtonText = "Cancel",
                XamlRoot = App.MainWindow.Content.XamlRoot
            };
            if (await confirmDialog.ShowAsync() != ContentDialogResult.Primary) return false;

            var deleted = _presetLibraryService.DeletePreset(preset.GameKey, preset.Name);
            if (deleted) Views.MainWindow.RefreshPresetHotkeys();
            var configPath = SelectedGame?.GetConfigPath();
            if (deleted && configPath != null) RefreshPresetList(configPath);
            return deleted;
        }

        public bool IsSavedPreset(string presetName) =>
            _presetLibraryService.GetPreset(SelectedGame?.Name, presetName) != null;

        private static async Task ShowPresetMessage(string title, string message)
        {
            var dialog = new ContentDialog
            {
                Title = title,
                Content = message,
                CloseButtonText = "OK",
                XamlRoot = App.MainWindow.Content.XamlRoot
            };
            await dialog.ShowAsync();
        }

        private async Task DeletePreset(string presetName)
        {
            if (SelectedGame?.HasUltraPlus != true || string.IsNullOrEmpty(presetName)) return;

            var savedPreset = _presetLibraryService.GetPreset(SelectedGame.Name, presetName);
            if (savedPreset != null)
            {
                await DeleteSavedPreset(savedPreset);
                return;
            }
            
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

            Dictionary<string, string> presetValues;
            try
            {
                presetValues = await _sharingService.ImportPreset(code);
            }
            catch (Exception ex)
            {
                System.Diagnostics.Debug.WriteLine($"Import error: {ex.Message}");
                return false;
            }

            if (presetValues == null || SelectedGame?.HasUltraPlus != true) return false;

            try
            {
                foreach (var setting in ConfigSettings)
                    setting.PropertyChanged -= Setting_PropertyChanged;

                var oldValues = SnapshotSettingValues();
                ApplyOverrideValues(presetValues);

                var configPath = SelectedGame.GetConfigPath();
                if (configPath != null)
                {
                    await _configService.SaveConfig(configPath, ConfigSettings.ToList());
                }

                HighlightAndScrollChanges(oldValues);
                return true;
            }
            catch (Exception ex)
            {
                System.Diagnostics.Debug.WriteLine($"Import error: {ex.Message}");
                return false;
            }
            finally
            {
                foreach (var setting in ConfigSettings)
                {
                    setting.PropertyChanged -= Setting_PropertyChanged;
                    setting.PropertyChanged += Setting_PropertyChanged;
                }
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
                
                var targetGame = SelectedGame;
                if (targetGame?.Config?.addons != null)
                {
                    System.Diagnostics.Debug.WriteLine($"Found {targetGame.Config.addons.Count} addons for {targetGame.Name}");

                    var allAvailableAddons = await _modVersionService.GetAvailableAddonsAsync(targetGame.Name, null, 0);
                    Dictionary<string, List<InstallMetadata>> addonRegistry = null;
                    try { addonRegistry = _dataService.LoadData<Dictionary<string, List<InstallMetadata>>>("addon_registry.json"); }
                    catch (Exception ex) { System.Diagnostics.Debug.WriteLine($"Addon registry error: {ex.Message}"); }

                    foreach (var addon in targetGame.Config.addons)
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
                            if (addonRegistry != null && addonRegistry.TryGetValue(targetGame.Name, out var installedAddons))
                            {
                                var installedAddon = installedAddons
                                    .Where(a => a.Ue4ssAddonName == null && a.Version != null &&
                                                !string.IsNullOrEmpty(addon.FileName) &&
                                                ModVersionService.VersionMatchesAddon(a.Version, addon.FileName))
                                    .OrderByDescending(a => a.InstallDate)
                                    .FirstOrDefault();

                                if (installedAddon != null)
                                {
                                    newAddon.IsInstalled = true;
                                    newAddon.InstalledVersion = AddonVersionLabel.FromRegistryVersion(installedAddon.Version) ?? "Unknown";
                                }
                            }

                            // Check for manually installed addons by searching Paks directory
                            if (!newAddon.IsInstalled)
                            {
                                try
                                {
                                    var paksPath = GamePathService.GetPakModsPath(targetGame);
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
                            var latestAddon = allAvailableAddons.FirstOrDefault(a => ModVersionService.MatchesAddonName(a.FileName, targetGame.Name, addon.FileName));
                            if (latestAddon != null)
                            {
                                newAddon.AvailableVersion = "v" + latestAddon.Version.TrimEnd('.');
                            }

                            // Use description from manifest if available, otherwise from config
                            if (string.IsNullOrEmpty(newAddon.Description) && latestAddon != null && !string.IsNullOrEmpty(latestAddon.Description))
                            {
                                newAddon.Description = latestAddon.Description;
                            }

                            if (currentVersion != _addonLoadVersion) return;
                            Addons.Add(newAddon);
                        }
                    }

                    if (currentVersion != _addonLoadVersion) return;
                    if (addonRegistry != null && addonRegistry.TryGetValue(targetGame.Name, out var records)
                        && records.Any(r => !string.IsNullOrWhiteSpace(r.Ue4ssAddonName)))
                    {
                        var standalone = await Task.Run(() =>
                        {
                            var dir = DroppedMod.Ue4ssDirectory(targetGame);
                            return records.Where(r => !string.IsNullOrWhiteSpace(r.Ue4ssAddonName) &&
                                r.InstalledFiles.Any(path => Ue4ssAddonLayout.IsTrackedPathSafe(dir, r.Ue4ssAddonName, path)
                                    && File.Exists(path))).ToList();
                        });
                        if (currentVersion != _addonLoadVersion) return;
                        foreach (var entry in standalone)
                        {
                            Addons.Add(new GameAddon
                            {
                                Name = entry.Ue4ssAddonName,
                                FileName = entry.Ue4ssAddonName,
                                IsInstalled = true,
                                IsStandalone = true,
                                InstalledVersion = entry.Version,
                                Description = "Standalone UE4SS add-on. Drop a newer archive to update it."
                            });
                        }
                    }

                    // Update addon update availability on the game model
                    if (ReferenceEquals(SelectedGame, targetGame))
                    {
                        targetGame.HasAddonUpdateAvailable = Addons.Any(a => a.HasVersionMismatch);

                        var loaderDependentAddon = Addons.FirstOrDefault(addon =>
                            addon.IsInstalled &&
                            UltimateAsiLoaderDetector.IsRequiredByAddonDescription(addon.Description));
                        if (loaderDependentAddon != null)
                        {
                            QueueUltimateAsiLoaderNotice(targetGame, loaderDependentAddon);
                        }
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
                await RefreshCapabilityButtonsAsync(SelectedGame, SelectedGame.GetConfigPath(), ConfigSettings.ToList());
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
            var game = SelectedGame;
            if (game?.HasUltraPlusUE4SS != true) return;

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

            using var cts = new System.Threading.CancellationTokenSource();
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
            progressDialog.CloseButtonClick += (s, e) => { try { cts.Cancel(); } catch { } };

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

            var showProgressTask = progressDialog.ShowAsync().AsTask();

            UE4SSUpdateResult result;
            try
            {
                result = await Task.Run(() => _ue4ssUpdateService.UpdateGameAsync(game, null, throttledProgress, cts.Token));
            }
            catch (OperationCanceledException)
            {
                progressDialog.Hide();
                try { await showProgressTask; } catch { }
                return;
            }
            catch (Exception ex)
            {
                result = new UE4SSUpdateResult { Success = false, Message = ex.Message };
            }

            progressDialog.Hide();
            try { await showProgressTask; } catch { }

            var resultDialog = new ContentDialog
            {
                Title = result.Success ? "UE4SS Updated" : "Update Failed",
                Content = result.Success
                    ? $"UE4SS was updated successfully for {game.DisplayName}."
                    : $"Could not update UE4SS: {result.Message}",
                CloseButtonText = "OK",
                XamlRoot = App.MainWindow.Content.XamlRoot
            };
            await resultDialog.ShowAsync();
        }

        private bool HasNvidiaGpu()
        {
            _hasNvidiaGpu ??= GpuDetector.HasNvidiaGpu();
            return _hasNvidiaGpu.Value;
        }
        private async Task OverrideGamePath(Game game)
        {
            if (game == null) return;
            
            try
            {
                var picker = new Windows.Storage.Pickers.FileOpenPicker();
                picker.SuggestedStartLocation = Windows.Storage.Pickers.PickerLocationId.ComputerFolder;
                picker.FileTypeFilter.Add(".exe");
                
                var hwnd = WinRT.Interop.WindowNative.GetWindowHandle(App.MainWindow);
                WinRT.Interop.InitializeWithWindow.Initialize(picker, hwnd);

                var file = await picker.PickSingleFileAsync().AsTask();
                if (file == null) return;

                var executablePath = file.Path;
                UnsupportedGameLayout unsupportedLayout = null;
                if (UnsupportedGameLayout.IsUnsupportedGameKey(game.Name))
                {
                    unsupportedLayout = UnsupportedGameLayout.Detect(executablePath);
                    executablePath = unsupportedLayout.ExecutablePath;
                }
                var platform = DetectManualGamePlatform(executablePath);
                var gameDirectory = unsupportedLayout?.ProjectPath ?? InferManualGameRoot(executablePath, game.Config, platform);
                if (string.IsNullOrEmpty(gameDirectory) || !Directory.Exists(gameDirectory))
                {
                    await ShowManualGameError(
                        "Invalid Game Executable",
                        "Could not determine the game installation root from the selected executable.");
                    return;
                }

                var resolvedExecutablePath = ValidateManualExecutable(gameDirectory, game.Config, platform, executablePath);
                if (resolvedExecutablePath == null)
                {
                    await ShowManualGameError(
                        "Invalid Game Executable",
                        "The selected file is not a valid executable for this supported game.");
                    return;
                }

                var manualGames = _dataService.LoadData<Dictionary<string, string>>("manual_games.json");
                manualGames[game.Name] = gameDirectory;
                _dataService.SaveData("manual_games.json", manualGames);

                var manualExecutables = _dataService.LoadData<Dictionary<string, string>>("manual_game_executables.json");
                manualExecutables[game.Name] = resolvedExecutablePath;
                _dataService.SaveData("manual_game_executables.json", manualExecutables);
                
                // Update the game object's path immediately
                game.Path = gameDirectory;
                game.Platform = platform;
                game.CachedExecutablePath = resolvedExecutablePath;
                game.CachedUE4SSPath = null;
                if (unsupportedLayout != null)
                {
                    game.Config.exe_path = Path.GetRelativePath(gameDirectory, resolvedExecutablePath);
                    game.Config.executable_name = Path.GetFileName(resolvedExecutablePath);
                }
                
                // Re-check UltraPlus components with new path
                var (hasPak, hasUE4SS, winFolder) = _gameDetectionService.CheckUltraPlusComponents(game, game.Name);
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

                    var manualExecutables = _dataService.LoadData<Dictionary<string, string>>("manual_game_executables.json");
                    if (manualExecutables.Remove(game.Name))
                        _dataService.SaveData("manual_game_executables.json", manualExecutables);

                    var manualEngines = _dataService.LoadData<Dictionary<string, int>>("manual_game_engines.json");
                    if (manualEngines.Remove(game.Name))
                        _dataService.SaveData("manual_game_engines.json", manualEngines);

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
                var picker = new Windows.Storage.Pickers.FileOpenPicker();
                picker.FileTypeFilter.Add(".exe");
                picker.SuggestedStartLocation = Windows.Storage.Pickers.PickerLocationId.ComputerFolder;
                
                var hwnd = WinRT.Interop.WindowNative.GetWindowHandle(App.MainWindow);
                WinRT.Interop.InitializeWithWindow.Initialize(picker, hwnd);

                var file = await picker.PickSingleFileAsync().AsTask();
                if (file == null) return;
                
                // Find the game config by the clicked game name
                var matchedGame = GameDatabase.SupportedGames.FirstOrDefault(g => g.Value.game_name == gameName);
                    
                if (matchedGame.Key != null)
                {
                    var selectedExecutablePath = file.Path;
                    var platform = DetectManualGamePlatform(selectedExecutablePath);
                    var gameDir = InferManualGameRoot(selectedExecutablePath, matchedGame.Value, platform);
                    var exePath = ValidateManualExecutable(
                        gameDir,
                        matchedGame.Value,
                        platform,
                        selectedExecutablePath);

                    if (string.IsNullOrEmpty(gameDir) || exePath == null)
                    {
                        await ShowManualGameError(
                            "Invalid Game Executable",
                            $"The selected file is not a valid executable for '{gameName}'.");
                        return;
                    }
                        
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
                        _allNotDetectedGames.Remove(gameName);
                        NotDetectedGames.Remove(gameName);
                            
                        // Save manual game to persistence
                        var dataService = new DataPersistenceService();
                        var manualGames = dataService.LoadData<Dictionary<string, string>>("manual_games.json");
                        manualGames[matchedGame.Key] = gameDir;
                        dataService.SaveData("manual_games.json", manualGames);

                        var manualExecutables = dataService.LoadData<Dictionary<string, string>>("manual_game_executables.json");
                        manualExecutables[matchedGame.Key] = exePath;
                        dataService.SaveData("manual_game_executables.json", manualExecutables);
                            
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
        
        internal async Task AddManualGame(string selectedPath = null)
        {
            await _guidanceService.ShowManualGameGuidanceAsync();
            
            try
            {
                var exePath = await PickManualGameExecutableAsync(selectedPath);
                if (exePath == null) return;
                var platform = DetectManualGamePlatform(exePath);

                // The executable name is a stronger identity signal than a fixed number of
                // parent directories (UE store layouts vary between Win64, WinGDK, and WinGRTS).
                var selectedExecutableName = Path.GetFileNameWithoutExtension(exePath);
                var matchedGame = _gameDetectionService.FindMatchingGameByName(selectedExecutableName);
                if (matchedGame == null)
                {
                    var currentDirectory = Path.GetDirectoryName(exePath);
                    for (var depth = 0; depth < 6 && matchedGame == null && !string.IsNullOrEmpty(currentDirectory); depth++)
                    {
                        matchedGame = _gameDetectionService.FindMatchingGameByName(Path.GetFileName(currentDirectory));
                        currentDirectory = Path.GetDirectoryName(currentDirectory);
                    }
                }

                if (matchedGame != null)
                {
                    var matchedConfig = matchedGame.Value.Value;
                    var needsExecutableLookup = ExecutableDirectoryLayout.IsConfigured(matchedConfig.executable_directory)
                        ? ExecutableDirectoryLayout.InferInstallRoot(exePath, matchedConfig.executable_directory) == null
                        : string.IsNullOrEmpty(GameExecutableResolver.FindUnrealProjectPath(exePath));
                    if (matchedConfig.install_root_only != true && needsExecutableLookup)
                    {
                        var selectedLauncher = exePath;
                        exePath = await Task.Run(() => ManualGameFolderResolver.ResolveExecutable(
                            Path.GetDirectoryName(selectedLauncher),
                            platform,
                            matchedConfig.executable_directory,
                            matchedConfig.exe_path,
                            matchedConfig.executable_name));
                    }
                    var gameDir = InferManualGameRoot(exePath, matchedGame.Value.Value, platform);
                    var resolvedExecutablePath = ValidateManualExecutable(
                        gameDir,
                        matchedGame.Value.Value,
                        platform,
                        exePath);

                    if (string.IsNullOrEmpty(gameDir) || !Directory.Exists(gameDir) || resolvedExecutablePath == null)
                    {
                        var dialog = new Microsoft.UI.Xaml.Controls.ContentDialog()
                        {
                            Title = "Invalid Game Path",
                            Content = "Could not determine the game installation root from the selected executable.",
                            CloseButtonText = "OK",
                            XamlRoot = App.MainWindow.Content.XamlRoot
                        };
                        await dialog.ShowAsync();
                        return;
                    }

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
                        DisplayName = !string.IsNullOrEmpty(matchedGame.Value.Value.full_name)
                            ? matchedGame.Value.Value.full_name
                            : (matchedGame.Value.Value.game_name ?? selectedExecutableName),
                        Path = gameDir,
                        Platform = platform,
                        IsInstalled = true,
                        HasUltraPlus = false,
                        Config = matchedGame.Value.Value,
                        ThumbnailPath = $"ms-appx:///Assets/Thumbnails/{matchedGame.Value.Key}.jpg",
                        CachedExecutablePath = resolvedExecutablePath
                    };
                        
                    // Save manual game to persistence
                    var dataService = new DataPersistenceService();
                    var manualGames = dataService.LoadData<Dictionary<string, string>>("manual_games.json");
                    manualGames[matchedGame.Value.Key] = gameDir;
                    dataService.SaveData("manual_games.json", manualGames);

                    var manualExecutables = dataService.LoadData<Dictionary<string, string>>("manual_game_executables.json");
                    manualExecutables[matchedGame.Value.Key] = resolvedExecutablePath;
                    dataService.SaveData("manual_game_executables.json", manualExecutables);
                        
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
                    await AddUnsupportedGameAsync(exePath);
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
                    Content = string.IsNullOrWhiteSpace(ex.Message)
                        ? $"An error occurred while adding the game ({ex.GetType().Name}, 0x{ex.HResult:X8})."
                        : $"An error occurred while adding the game: {ex.Message}",
                    CloseButtonText = "OK",
                    XamlRoot = App.MainWindow.Content.XamlRoot
                };
                await dialog.ShowAsync();
            }
        }

        internal static async Task<string> ReadManualGamePathAsync(DataPackageView data)
        {
            string path = null;
            if (data.Contains(StandardDataFormats.StorageItems))
            {
                var items = await data.GetStorageItemsAsync();
                if (items.Count == 1) path = items[0].Path;
            }
            else if (data.Contains(StandardDataFormats.Text))
            {
                path = await data.GetTextAsync();
            }
            return await Task.Run(() => ManualGameFolderResolver.ValidateSelection(path));
        }

        private static async Task<string> PickManualGamePathAsync()
        {
            var panel = new StackPanel { Spacing = 12 };
            panel.Children.Add(new TextBlock
            {
                Text = "Recommended: select the individual game's installation folder and let the manager find the executable. This also avoids Game Pass executable permission errors.\n\nIf selecting an executable, use the game file under <GameProject>\\Binaries\\Win64 (or WinGDK), usually ending in -Shipping.exe. The .exe in the top-level install folder is often only a launcher.\n\nExample: Stalker2\\Binaries\\Win64\\Stalker2-Win64-Shipping.exe, rather than the root Stalker2.exe. If a root launcher is selected, the manager will try to locate the real game executable automatically.",
                TextWrapping = TextWrapping.Wrap
            });
            var hint = new TextBlock
            {
                Text = "Drag a game folder or .exe anywhere in the main window to add it. You can also drop it here or paste a copied item or path (Ctrl+V).",
                TextWrapping = TextWrapping.Wrap
            };
            panel.Children.Add(hint);
            var paste = new Button { Content = "Paste", AccessKey = "P" };
            paste.KeyboardAccelerators.Add(new Microsoft.UI.Xaml.Input.KeyboardAccelerator
            {
                Key = Windows.System.VirtualKey.V,
                Modifiers = Windows.System.VirtualKeyModifiers.Control
            });
            panel.Children.Add(paste);
            var choice = new ContentDialog
            {
                Title = "Select Game Location",
                Content = panel,
                PrimaryButtonText = "Select Executable",
                SecondaryButtonText = "Select Folder",
                CloseButtonText = "Cancel",
                XamlRoot = App.MainWindow.Content.XamlRoot
            };

            string transferred = null;
            bool closed = false;
            async Task TransferAsync(DataPackageView data)
            {
                if (!paste.IsEnabled || closed) return;
                paste.IsEnabled = choice.IsPrimaryButtonEnabled = choice.IsSecondaryButtonEnabled = false;
                try
                {
                    var path = await ReadManualGamePathAsync(data ?? Clipboard.GetContent());
                    if (closed) return;
                    transferred = path;
                    choice.Hide();
                }
                catch (Exception ex)
                {
                    hint.Text = string.IsNullOrWhiteSpace(ex.Message) ? "Could not read the selection." : ex.Message;
                }
                finally
                {
                    paste.IsEnabled = choice.IsPrimaryButtonEnabled = choice.IsSecondaryButtonEnabled = true;
                }
            }

            choice.Closing += (_, _) => closed = true;
            paste.Click += async (_, _) => await TransferAsync(null);
            choice.AllowDrop = true;
            choice.DragOver += (_, args) =>
            {
                if (!args.DataView.Contains(StandardDataFormats.StorageItems) && !args.DataView.Contains(StandardDataFormats.Text)) return;
                args.AcceptedOperation = DataPackageOperation.Copy;
                args.Handled = true;
            };
            choice.Drop += async (_, args) =>
            {
                args.Handled = true;
                var deferral = args.GetDeferral();
                try { await TransferAsync(args.DataView); }
                finally { deferral.Complete(); }
            };

            var result = await choice.ShowAsync();
            if (result == ContentDialogResult.None) return transferred;

            // Windows.Storage.Pickers cannot open when UPM runs elevated.
            var windowId = App.MainWindow.AppWindow.Id;
            if (result == ContentDialogResult.Secondary)
            {
                var picker = new DesktopPickers.FolderPicker(windowId)
                {
                    SuggestedStartLocation = DesktopPickers.PickerLocationId.ComputerFolder
                };
                return (await picker.PickSingleFolderAsync())?.Path;
            }
            var filePicker = new DesktopPickers.FileOpenPicker(windowId)
            {
                SuggestedStartLocation = DesktopPickers.PickerLocationId.ComputerFolder
            };
            filePicker.FileTypeFilter.Add(".exe");
            return (await filePicker.PickSingleFileAsync())?.Path;
        }

        private static async Task<string> PickManualGameExecutableAsync(string selectedPath)
        {
            selectedPath ??= await PickManualGamePathAsync();
            if (selectedPath == null) return null;

            return await Task.Run(() =>
            {
                if (!Directory.Exists(selectedPath)) return selectedPath;

                // Games whose executable lives outside Binaries\Win* are recognised by their executable_directory.
                foreach (var config in GameDatabase.SupportedGames.Values
                             .Where(candidate => ExecutableDirectoryLayout.IsConfigured(candidate.executable_directory)))
                {
                    var executable = ManualGameFolderResolver.TryResolveExecutableInDirectory(
                        selectedPath,
                        DetectManualGamePlatform(selectedPath),
                        config.executable_directory,
                        config.exe_path,
                        config.executable_name);
                    if (executable != null) return executable;
                }

                return ManualGameFolderResolver.ResolveExecutable(selectedPath);
            });
        }

        private async Task AddUnsupportedGameAsync(string selectedExecutablePath)
        {
            var layout = UnsupportedGameLayout.Detect(selectedExecutablePath);
            if (_allGames.Any(game =>
                string.Equals(game.Path, layout.ProjectPath, StringComparison.OrdinalIgnoreCase) ||
                string.Equals(game.GetExecutablePath(), layout.ExecutablePath, StringComparison.OrdinalIgnoreCase)))
            {
                await ShowManualGameError("Game Already Added", "This game is already in your games list.");
                return;
            }

            var engineSelector = new ComboBox
            {
                Header = "Game engine",
                ItemsSource = new[] { "Unreal Engine 4 — UE4_Generic", "Unreal Engine 5 — UE5_Generic" },
                SelectedIndex = 1,
                HorizontalAlignment = HorizontalAlignment.Stretch
            };
            var content = new StackPanel { Spacing = 12 };
            content.Children.Add(new TextBlock
            {
                Text = $"Add '{layout.DisplayName}'?\n\nExecutable: {layout.ExecutablePath}",
                TextWrapping = TextWrapping.Wrap
            });
            content.Children.Add(engineSelector);
            content.Children.Add(new TextBlock
            {
                Text = "Select the game's engine version to choose the matching generic mod. Compatibility is not guaranteed; the folder layout alone does not verify the engine version. Binary files will be installed beside the executable and PAK files into the project's Content\\Paks\\~mods folder.",
                TextWrapping = TextWrapping.Wrap
            });
            var confirmation = new ContentDialog
            {
                Title = "Add Unsupported Game",
                Content = content,
                PrimaryButtonText = "Add Game",
                CloseButtonText = "Cancel",
                XamlRoot = App.MainWindow.Content.XamlRoot
            };
            if (await confirmation.ShowAsync() != ContentDialogResult.Primary) return;

            var engineVersion = engineSelector.SelectedIndex == 0 ? 4 : 5;
            var game = _gameDetectionService.CreateUnsupportedGame(layout, engineVersion: engineVersion);
            var manualEngines = _dataService.LoadData<Dictionary<string, int>>("manual_game_engines.json");
            manualEngines[game.Name] = engineVersion;
            _dataService.SaveData("manual_game_engines.json", manualEngines);
            var manualExecutables = _dataService.LoadData<Dictionary<string, string>>("manual_game_executables.json");
            manualExecutables[game.Name] = layout.ExecutablePath;
            _dataService.SaveData("manual_game_executables.json", manualExecutables);
            var manualGames = _dataService.LoadData<Dictionary<string, string>>("manual_games.json");
            manualGames[game.Name] = layout.ProjectPath;
            _dataService.SaveData("manual_games.json", manualGames);

            _allGames.Add(game);
            FilterGames();
            SelectedGame = game;
            SyncThumbnailsInBackground();
        }

        private static string DetectManualGamePlatform(string executablePath)
        {
            if (string.IsNullOrWhiteSpace(executablePath)) return "Manual";

            var executableDirectory = Path.GetDirectoryName(executablePath);
            if (executablePath.Contains("WindowsApps", StringComparison.OrdinalIgnoreCase) ||
                executablePath.Contains("XboxGames", StringComparison.OrdinalIgnoreCase) ||
                executablePath.Contains("Xbox Games", StringComparison.OrdinalIgnoreCase) ||
                File.Exists(Path.Combine(executableDirectory ?? string.Empty, "MicrosoftGame.config")) ||
                File.Exists(Path.Combine(executableDirectory ?? string.Empty, "GameLaunchHelper.exe")))
            {
                return "GamePass";
            }

            if (executablePath.Contains(@"steamapps\common", StringComparison.OrdinalIgnoreCase)) return "Steam";
            if (executablePath.Contains("Epic Games", StringComparison.OrdinalIgnoreCase)) return "Epic";
            if (executablePath.Contains("GOG Galaxy", StringComparison.OrdinalIgnoreCase)) return "GOG";
            if (executablePath.Contains("EA Games", StringComparison.OrdinalIgnoreCase)) return "EA";
            if (executablePath.Contains("Ubisoft", StringComparison.OrdinalIgnoreCase)) return "Ubisoft";
            return "Manual";
        }

        private static string InferManualGameRoot(string executablePath, GameConfig config, string platform)
        {
            return GameExecutableResolver.InferInstallRootFromExecutable(new GameExecutableSearchOptions
            {
                ExplicitExecutablePath = executablePath,
                Platform = platform,
                ConfiguredExecutablePath = config?.exe_path,
                GamePassExecutablePath = config?.gamepass_exe_path,
                UnrealProjectPath = config?.ue_game_path,
                ExecutableDirectory = config?.executable_directory
            });
        }

        private static string ValidateManualExecutable(
            string gameDirectory,
            GameConfig config,
            string platform,
            string executablePath)
        {
            if (string.IsNullOrWhiteSpace(gameDirectory) || !Directory.Exists(gameDirectory) ||
                string.IsNullOrWhiteSpace(executablePath) || !File.Exists(executablePath))
            {
                return null;
            }

            var hasExecutableDirectory = ExecutableDirectoryLayout.IsConfigured(config?.executable_directory);
            if (config?.install_root_only != true &&
                (hasExecutableDirectory
                    ? ExecutableDirectoryLayout.InferInstallRoot(executablePath, config.executable_directory) == null
                    : string.IsNullOrEmpty(GameExecutableResolver.FindUnrealProjectPath(executablePath))))
            {
                return null;
            }

            var resolvedExecutablePath = GameExecutableResolver.Resolve(new GameExecutableSearchOptions
            {
                InstallRootPath = gameDirectory,
                ExplicitExecutablePath = executablePath,
                Platform = platform,
                ConfiguredExecutablePath = config?.exe_path,
                GamePassExecutablePath = config?.gamepass_exe_path,
                UnrealProjectPath = config?.ue_game_path,
                PreferredExecutableName = config?.executable_name,
                ExecutableDirectory = config?.executable_directory
            });

            return string.Equals(
                Path.GetFullPath(resolvedExecutablePath ?? string.Empty),
                Path.GetFullPath(executablePath),
                StringComparison.OrdinalIgnoreCase)
                ? resolvedExecutablePath
                : null;
        }

        private static async Task ShowManualGameError(string title, string message)
        {
            var dialog = new Microsoft.UI.Xaml.Controls.ContentDialog
            {
                Title = title,
                Content = message,
                CloseButtonText = "OK",
                XamlRoot = App.MainWindow.Content.XamlRoot
            };
            await dialog.ShowAsync();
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
            foreach (var extension in ModArchive.SupportedExtensions) picker.FileTypeFilter.Add(extension);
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
                        Content = "Failed to install the add-on. Please ensure the ZIP or 7z file is valid and contains the correct PAK files.",
                        CloseButtonText = "OK",
                        XamlRoot = App.MainWindow.Content.XamlRoot
                    };
                    await dialog.ShowAsync();
                }
            }
            catch (OperationCanceledException)
            {
                // The user cancelled from the progress dialog; the install was rolled back.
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
        
        public Task CaptureFullConfigScreenshotAsync(FrameworkElement configElement) =>
            CaptureConfigScreenshot(configElement, compact: false);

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
        
        private Task ExportConfigTable()
        {
            if (SelectedGame?.HasUltraPlus != true || !ConfigSettings.Any()) return Task.CompletedTask;

            var rows = BuildPerformanceCostRows();
            var window = Views.ConfigTableWindow.GetOrCreate();
            window.Title = $"{SelectedGame.DisplayName} - Performance Costs";
            window.LoadRows(rows);
            window.Activate();
            return Task.CompletedTask;
        }

        private List<PerformanceCostRow> BuildPerformanceCostRows()
        {
            var rows = new List<PerformanceCostRow>();
            var performanceCosts = _configService.GetPerformanceCosts();

            foreach (var setting in ConfigSettings.OrderBy(s => s.Key, StringComparer.OrdinalIgnoreCase))
            {
                if (!performanceCosts.TryGetValue(setting.Key, out var costs)) continue;

                var low = new List<string>();
                var medium = new List<string>();
                var high = new List<string>();
                var veryHigh = new List<string>();

                foreach (var kvp in costs)
                {
                    if (setting.Options == null || !setting.Options.Contains(kvp.Key)) continue;

                    if (kvp.Value == "low") low.Add(kvp.Key);
                    else if (kvp.Value == "medium") medium.Add(kvp.Key);
                    else if (kvp.Value == "high") high.Add(kvp.Key);
                    else if (kvp.Value == "very_high") veryHigh.Add(kvp.Key);
                }

                if (low.Count + medium.Count + high.Count + veryHigh.Count == 0) continue;

                rows.Add(new PerformanceCostRow(
                    setting.Key,
                    string.Join(", ", low),
                    string.Join(", ", medium),
                    string.Join(", ", high),
                    string.Join(", ", veryHigh)));
            }

            return rows;
        }
        

        
        private async void LaunchGame()
        {
            var game = SelectedGame;
            if (game == null) return;
            
            await _guidanceService.ShowLaunchGameGuidanceAsync();
            
            try
            {
                var launchArg = "";
                
                // Show launch options dialog for Steam games if options are defined
                if (game.Platform == "Steam" && game.Config?.launch_options != null)
                {
                    var options = game.Config.launch_options;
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
                
                // An explicit script takes precedence over Steam/Epic URIs and GameLaunchHelper.
                var startInfo = string.IsNullOrWhiteSpace(game.Config?.launch_script)
                    ? null
                    : LaunchScriptService.CreateStartInfo(
                        GamePathService.GetExecutablePath(game), game.Config.launch_script, launchArg);

                if (startInfo == null)
                {
                    startInfo = new System.Diagnostics.ProcessStartInfo();
                    switch (game.Platform)
                    {
                        case "Steam":
                            if (!SteamManifestIndex.IsValidAppId(game.SteamAppId))
                                game.SteamAppId = SteamManifestIndex.FindAppIdForPath(game.Path);
                            startInfo = SteamLaunchService.CreateStartInfo(
                                GamePathService.GetLaunchPath(game), game.SteamAppId, launchArg);
                            break;
                        case "Epic":
                            var epicAppId = GetEpicAppId(game);
                            if (!string.IsNullOrWhiteSpace(epicAppId))
                            {
                                startInfo.FileName = $"com.epicgames.launcher://apps/{Uri.EscapeDataString(epicAppId)}?action=launch&silent=true";
                                startInfo.UseShellExecute = true;
                            }
                            else
                            {
                                var epicExePath = GamePathService.GetLaunchPath(game);
                                if (!string.IsNullOrEmpty(epicExePath) && File.Exists(epicExePath))
                                {
                                    startInfo.FileName = epicExePath;
                                    startInfo.WorkingDirectory = Path.GetDirectoryName(epicExePath);
                                    startInfo.Arguments = launchArg;
                                }
                            }
                            break;
                        default:
                            var exePath = GamePathService.GetLaunchPath(game);
                            if (!string.IsNullOrEmpty(exePath) && File.Exists(exePath))
                            {
                                startInfo.FileName = exePath;
                                startInfo.WorkingDirectory = Path.GetDirectoryName(exePath);
                            }
                            break;
                    }
                }
                
                if (!string.IsNullOrEmpty(startInfo.FileName))
                {
                    using var launched = System.Diagnostics.Process.Start(startInfo);
                }
            }
            catch (Exception ex)
            {
                System.Diagnostics.Debug.WriteLine($"Game launch failed for {game.Name}: {ex.Message}");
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
        
        private static string GetEpicAppId(Game game)
        {
            return game?.EpicAppId ?? string.Empty;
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
        /// Checks for updated friendly setting names and applies them without restarting the app.
        /// </summary>
        private async Task CheckNameOverridesUpdateSilently()
        {
            try
            {
                var hasUpdate = await _updateService.CheckForNameOverridesUpdate();
                if (!hasUpdate) return;

                System.Diagnostics.Debug.WriteLine("Name overrides update available, downloading automatically...");
                var success = await _updateService.UpdateNameOverrides();
                if (!success) return;

                _configService.ReloadSettingNameOverrides();
                App.MainWindow?.DispatcherQueue?.TryEnqueue(() =>
                {
                    _configService.ApplySettingNameOverrides(ConfigSettings);

                    if (!_showCategories)
                    {
                        var sortedSettings = StandardSettings
                            .OrderBy(setting => setting.DisplayName, StringComparer.OrdinalIgnoreCase)
                            .ToList();
                        StandardSettings.Clear();
                        foreach (var setting in sortedSettings)
                            StandardSettings.Add(setting);
                    }

                    RebuildConfigCategoryGroups();
                });

                System.Diagnostics.Debug.WriteLine("Name overrides updated and reloaded successfully.");
            }
            catch (Exception ex)
            {
                System.Diagnostics.Debug.WriteLine($"Name overrides update check error: {ex.Message}");
            }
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
                    if (string.Equals(_lastPromptedAppVersion, newVersion.Version, StringComparison.OrdinalIgnoreCase))
                        return;

                    App.MainWindow?.DispatcherQueue?.TryEnqueue(async () =>
                    {
                        try
                        {
                            if (IsLoading || string.Equals(_lastPromptedAppVersion, newVersion.Version, StringComparison.OrdinalIgnoreCase))
                                return;

                            var xamlRoot = await WaitForXamlRootAsync();
                            if (xamlRoot != null)
                            {
                                _lastPromptedAppVersion = newVersion.Version;
                                await ShowUpdateDialog(newVersion);
                            }
                        }
                        catch (Exception ex)
                        {
                            Debug.WriteLine($"Update dialog display deferred/failed: {ex.Message}");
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
            var sizeMb = version.InstallerSize / (1024.0 * 1024.0);
            var infoText = new TextBlock
            {
                Text = $"Version {version.Version} is available ({sizeMb:F1} MB)\nCurrent version: {currentVersion}",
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

                var markdown = Controls.MarkdownBlockRenderer.Create(version.Changelog);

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
                var updateDir = Path.Combine(PathService.GetDataPath(), "Updates");
                Directory.CreateDirectory(updateDir);
                var tempPath = Path.Combine(updateDir, $"UltraPlusManager-Setup-{Guid.NewGuid():N}.exe");
                var success = await _updateService.DownloadInstaller(
                    version.InstallerUrl,
                    tempPath,
                    version.Sha256,
                    version.InstallerSize);

                if (success)
                {
                    var dialog = new Microsoft.UI.Xaml.Controls.ContentDialog()
                    {
                        Title = "Download Complete",
                        Content = "The installer has been downloaded and verified. The application will now close to begin installation.",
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
                    else
                    {
                        AtomicFile.SafeDelete(tempPath);
                    }
                }
                else
                {
                    var dialog = new Microsoft.UI.Xaml.Controls.ContentDialog()
                    {
                        Title = "Download Failed",
                        Content = "Failed to download or verify the installer. Please try again later.",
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
            App.MainWindow?.DispatcherQueue?.TryEnqueue(Microsoft.UI.Dispatching.DispatcherQueuePriority.Low, () =>
            {
                var appDataThumbnailsPath = Path.Combine(PathService.GetDataPath(), "Thumbnails");
                if (Directory.Exists(appDataThumbnailsPath))
                {
                    var updatedFiles = Directory.GetFiles(appDataThumbnailsPath, "*.jpg")
                        .Select(f => Path.GetFileNameWithoutExtension(f))
                        .ToHashSet(StringComparer.OrdinalIgnoreCase);
                    var gamesToUpdate = _allGames.Where(g => updatedFiles.Contains(g.Name)).ToList();

                    if (gamesToUpdate.Count > 0)
                    {
                        foreach (var game in gamesToUpdate)
                        {
                            game.ThumbnailPath = Path.Combine(appDataThumbnailsPath, $"{game.Name}.jpg");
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
            // Invalidate synchronously so immediate callers (e.g. InstallFromS3 right after
            // UpdateManifests completes) never read a stale cached manifest.
            _modVersionService.InvalidateCache(manifestName);

            App.MainWindow?.DispatcherQueue?.TryEnqueue(Microsoft.UI.Dispatching.DispatcherQueuePriority.Low, () => {
                System.Diagnostics.Debug.WriteLine($"Manifest updated: {manifestName}");
                // Check all games for available updates so green dots appear without selecting each game
                _ = CheckAllGameVersionsAsync();
                if (string.Equals(manifestName, "addons_manifest.json", StringComparison.OrdinalIgnoreCase) && SelectedGame != null)
                {
                    _ = LoadAddonsAsync();
                }
                // Notify that available versions may have changed
                OnPropertyChanged(nameof(SelectedGame));
            });
        }
        
        private void OnGamePropertyChanged(object sender, PropertyChangedEventArgs e) { }
        
        private void FilterGames()
        {
            Games.Clear();
            NotDetectedGames.Clear();
            
            if (string.IsNullOrWhiteSpace(_searchText))
            {
                foreach (var game in _allGames)
                {
                    Games.Add(game);
                }
                foreach (var gameName in _allNotDetectedGames)
                {
                    NotDetectedGames.Add(gameName);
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
                foreach (var gameName in _allNotDetectedGames.Where(gameName => MatchesNotDetectedGame(gameName, searchLower)))
                {
                    NotDetectedGames.Add(gameName);
                }
            }
        }

        private static bool MatchesNotDetectedGame(string gameName, string searchLower)
        {
            if (gameName.Contains(searchLower, StringComparison.OrdinalIgnoreCase))
                return true;
            var match = GameDatabase.SupportedGames.FirstOrDefault(g => g.Value.game_name == gameName);
            if (match.Key == null)
                return false;
            return match.Key.Contains(searchLower, StringComparison.OrdinalIgnoreCase)
                || match.Value.full_name?.Contains(searchLower, StringComparison.OrdinalIgnoreCase) == true;
        }

        private async Task LoadAvailableVersions()
        {
            var targetGame = SelectedGame;
            if (targetGame == null) return;

            try
            {
                var latestMod = (await _modVersionService.GetLast5VersionsAsync(
                    targetGame.Name, targetGame.Platform, targetGame.Config?.mod_filename_prefixes)).FirstOrDefault();
                if (latestMod != null)
                {
                    targetGame.AvailableVersion = latestMod.Version;
                    targetGame.RefreshInstalledVersionState();
                    if (ReferenceEquals(SelectedGame, targetGame))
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
        /// Coalesces concurrent requests so a manifest update arriving during an in-flight check
        /// always triggers one fresh pass instead of being dropped.
        /// </summary>
        private async Task CheckAllGameVersionsAsync()
        {
            Interlocked.Exchange(ref _versionCheckPending, 1);
            if (Interlocked.CompareExchange(ref _checkingAllVersions, 1, 0) != 0)
                return;

            var ownsLock = true;
            try
            {
                while (true)
                {
                    Interlocked.Exchange(ref _versionCheckPending, 0);
                    await RunCheckAllGameVersionsPassAsync();

                    if (Volatile.Read(ref _versionCheckPending) == 0)
                    {
                        Interlocked.Exchange(ref _checkingAllVersions, 0);
                        ownsLock = false;

                        if (Volatile.Read(ref _versionCheckPending) == 0 ||
                            Interlocked.CompareExchange(ref _checkingAllVersions, 1, 0) != 0)
                        {
                            return;
                        }
                        ownsLock = true;
                    }
                }
            }
            catch (Exception ex)
            {
                System.Diagnostics.Debug.WriteLine($"CheckAllGameVersionsAsync error: {ex.Message}");
            }
            finally
            {
                if (ownsLock)
                {
                    Volatile.Write(ref _checkingAllVersions, 0);
                }
            }
        }

        private async Task RunCheckAllGameVersionsPassAsync()
        {
            var gamesSnapshot = _allGames.ToList();
            if (gamesSnapshot.Count == 0)
                return;

            var inputs = gamesSnapshot.Select(g => (
                Game: g,
                Name: g.Name,
                Platform: g.Platform,
                Prefixes: g.Config?.mod_filename_prefixes?.ToArray(),
                AddonFileNames: g.Config?.addons?
                    .Where(a => !string.IsNullOrEmpty(a?.FileName))
                    .Select(a => a.FileName)
                    .ToArray()
            )).ToList();

            var updates = await Task.Run(async () =>
            {
                Dictionary<string, List<InstallMetadata>> addonRegistry = null;
                try { addonRegistry = _dataService.LoadData<Dictionary<string, List<InstallMetadata>>>("addon_registry.json"); }
                catch { }

                var results = new List<(Game Game, string AvailableVersion, bool? HasAddonUpdate)>(inputs.Count);

                foreach (var item in inputs)
                {
                    try
                    {
                        string availableVersion = null;
                        var latestMod = (await _modVersionService.GetLast5VersionsAsync(
                            item.Name, item.Platform, item.Prefixes).ConfigureAwait(false)).FirstOrDefault();
                        if (latestMod != null)
                        {
                            availableVersion = latestMod.Version;
                        }

                        bool? anyAddonMismatch = null;
                        if (item.AddonFileNames != null && item.AddonFileNames.Length > 0)
                        {
                            var allAvailableAddons = await _modVersionService.GetAvailableAddonsAsync(item.Name, null, 0).ConfigureAwait(false);
                            var mismatch = false;
                            foreach (var addonFileName in item.AddonFileNames)
                            {
                                string installedVersion = null;
                                if (addonRegistry != null && addonRegistry.TryGetValue(item.Name, out var installedAddons))
                                {
                                    var installed = installedAddons
                                        .Where(a => a.Ue4ssAddonName == null && a.Version != null && ModVersionService.VersionMatchesAddon(a.Version, addonFileName))
                                        .OrderByDescending(a => a.InstallDate)
                                        .FirstOrDefault();
                                    if (installed != null)
                                    {
                                        installedVersion = AddonVersionLabel.FromRegistryVersion(installed.Version);
                                    }
                                }

                                if (installedVersion == null) continue;

                                var latestAddon = allAvailableAddons.FirstOrDefault(a => ModVersionService.MatchesAddonName(a.FileName, item.Name, addonFileName));
                                if (latestAddon != null)
                                {
                                    var availAddonVersion = "v" + latestAddon.Version.TrimEnd('.');
                                    var tempAddon = new GameAddon { IsInstalled = true, InstalledVersion = installedVersion, AvailableVersion = availAddonVersion };
                                    if (tempAddon.HasVersionMismatch)
                                    {
                                        mismatch = true;
                                        break;
                                    }
                                }
                            }
                            anyAddonMismatch = mismatch;
                        }

                        results.Add((item.Game, availableVersion, anyAddonMismatch));
                    }
                    catch (Exception ex)
                    {
                        System.Diagnostics.Debug.WriteLine($"Version check error for {item.Name}: {ex.Message}");
                    }
                }

                return results;
            });

            foreach (var (game, availableVersion, hasAddonUpdate) in updates)
            {
                if (availableVersion != null)
                {
                    game.AvailableVersion = availableVersion;
                }
                if (hasAddonUpdate.HasValue)
                {
                    game.HasAddonUpdateAvailable = hasAddonUpdate.Value;
                }
            }

            if (SelectedGame != null)
            {
                OnPropertyChanged(nameof(SelectedGame));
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
                        var markdown = Controls.MarkdownBlockRenderer.Create(content);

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