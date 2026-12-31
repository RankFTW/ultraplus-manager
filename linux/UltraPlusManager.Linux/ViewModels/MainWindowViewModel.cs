using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.ComponentModel;
using System.IO;
using System.Linq;
using System.Text.Json;
using System.Threading.Tasks;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using UltraPlusManager.Linux.Models;
using UltraPlusManager.Linux.Services;
using UltraPlusManager.Linux.Views;
using UltraPlusModManager.Models;
using UltraPlusModManager.Services;

namespace UltraPlusManager.Linux.ViewModels;

public enum UninstallChoice
{
    Cancel = 0,
    JustUltraPlus = 1,
    AllWithUe4ss = 2
}

/// <summary>
/// Main view model for the application.
/// Manages game list, mod sources, configuration settings, presets, addons, and app updates.
/// </summary>
public partial class MainWindowViewModel : ViewModelBase
{
    private const string KnownSettingsFileName = "known_config_settings.json";
    private const string DefaultTransferStatus = "Processing...";
    private static readonly int[] HighlightDurations = { 5, 10, 30, 60, 120, -1 };

    private readonly IPathService _pathService;
    private readonly IGameDatabaseService _gameDatabaseService;
    private readonly ISteamDetectionService _steamDetectionService;
    private readonly IConfigService _configService;
    private readonly IPresetService _presetService;
    private readonly IManualOverrideService _manualOverrideService;
    private readonly IThumbnailService _thumbnailService;
    private readonly IModService _modService;
    private readonly IModVersionService _modVersionService;
    private readonly IAutoSaveService _autoSaveService;
    private readonly IPresetSharingService _presetSharingService;
    private readonly IUE4SSUpdateService _ue4ssUpdateService;
    private readonly IAddonService _addonService;
    private readonly IFaqService _faqService;
    private readonly IConfigCategoryService _configCategoryService;
    private readonly IUserPreferencesService _userPreferencesService;
    private readonly ILutrisDetectionService _lutrisDetectionService;
    private readonly IHeroicDetectionService _heroicDetectionService;
    private readonly IProtonDbService _protonDbService;
    private readonly IGamePresetLibraryService _presetLibraryService;
    private readonly IAppUpdateService _appUpdateService;

    private NewSettingsTracker? _newSettingsTracker;
    private bool _suppressPreferenceSaves;
    private bool _hasRestoredInitialGameSelection;
    private int _transferGeneration;
    private System.Threading.CancellationTokenSource? _transferCancellation;

    [ObservableProperty]
    private ObservableCollection<Game> _games = new();

    [ObservableProperty]
    private ObservableCollection<Game> _allGames = new();

    [ObservableProperty]
    private ObservableCollection<Game> _installedGames = new();

    [ObservableProperty]
    private ObservableCollection<Game> _notInstalledGames = new();

    [ObservableProperty]
    private ObservableCollection<ConfigSetting> _configSettings = new();

    [ObservableProperty]
    private ObservableCollection<string> _availablePresets = new();

    [ObservableProperty]
    private ObservableCollection<ModVersion> _availableModVersions = new();

    [ObservableProperty]
    private Game? _selectedGame;

    [ObservableProperty]
    private string _searchText = string.Empty;

    [ObservableProperty]
    private string _configSearchText = string.Empty;

    [ObservableProperty]
    private string? _selectedPreset;

    [ObservableProperty]
    private bool _isLoading;

    [ObservableProperty]
    private string _statusMessage = string.Empty;

    [ObservableProperty]
    private string? _installedModVersion;

    [ObservableProperty]
    private bool _isAutoSaving;

    [ObservableProperty]
    private ModVersion? _selectedModVersion;

    [ObservableProperty]
    private bool _skipUE4SS;

    [ObservableProperty]
    private ObservableCollection<GameAddon> _addons = new();

    [ObservableProperty]
    private ObservableCollection<ConfigCategoryGroup> _configCategories = new();

    [ObservableProperty]
    private bool _hideDescriptions;

    [ObservableProperty]
    private bool _useFriendlySettingNames = true;

    [ObservableProperty]
    private bool _showDefaults;

    [ObservableProperty]
    private bool _showCategories = true;

    [ObservableProperty]
    private double _fontSize = 13;

    [ObservableProperty]
    private int _highlightDurationIndex = 2; // 30 seconds default

    [ObservableProperty]
    private bool _overlayHotkeyEnabled;

    [ObservableProperty]
    private bool _isUpdatingUE4SS;

    [ObservableProperty]
    private double _ue4ssUpdateProgress;

    [ObservableProperty]
    private string _ue4ssUpdateStatus = string.Empty;

    [ObservableProperty]
    private double _transferPercent;

    [ObservableProperty]
    private bool _isTransferDeterminate;

    [ObservableProperty]
    private string _transferStatus = DefaultTransferStatus;

    [ObservableProperty]
    private bool _canCancelTransfer;

    [ObservableProperty]
    private VersionInfo? _availableAppUpdate;

    [ObservableProperty]
    private bool _isCheckingAppUpdate;

    [ObservableProperty]
    private string _appUpdateStatusText = string.Empty;

    public string[] HighlightDurationOptions { get; } =
        { "5 seconds", "10 seconds", "30 seconds", "1 minute", "2 minutes", "Always" };

    public int SettingHighlightDurationSeconds =>
        HighlightDurationIndex >= 0 && HighlightDurationIndex < HighlightDurations.Length
            ? HighlightDurations[HighlightDurationIndex]
            : 30;

    public bool HasNewSettings =>
        SelectedGame != null &&
        _newSettingsTracker != null &&
        ConfigSettings.Any(setting => _newSettingsTracker.IsNew(SelectedGame.Name, setting.Key));

    public bool HasAppUpdateAvailable => AvailableAppUpdate != null;

    public string AppUpdateBannerText => AvailableAppUpdate != null
        ? $"Update available: Ultra+ Manager v{AvailableAppUpdate.Version}"
        : string.Empty;

    public string StableLinuxDownloadUrl => _appUpdateService.StableDownloadUrl;

    /// <summary>Static FAQ content, loaded once at startup.</summary>
    public IReadOnlyList<FaqEntry> FaqEntries => _faqService.GetEntries();

    /// <summary>App version, read from the running assembly.</summary>
    public string AppVersion
    {
        get
        {
            var version = System.Reflection.Assembly.GetExecutingAssembly().GetName().Version;
            return version != null ? $"{version.Major}.{version.Minor}.{version.Build}" : "1.0.0";
        }
    }

    /// <summary>Build date, read from the running assembly's last-write time.</summary>
    public string BuildDate
    {
        get
        {
            var location = Environment.ProcessPath ?? System.Reflection.Assembly.GetExecutingAssembly().Location;
            return !string.IsNullOrEmpty(location) && File.Exists(location)
                ? File.GetLastWriteTime(location).ToString("yyyy-MM-dd")
                : DateTime.Now.ToString("yyyy-MM-dd");
        }
    }

    public event Func<Task<string?>>? RequestFolderPicker;
    public event Func<Task<string?>>? RequestManualGameLocation;
    public event Func<string, Task<int?>>? RequestGenericEngine;
    public event Func<Task<string?>>? RequestArchiveFilePicker;
    public event Func<string, Task>? ShowPresetShareCode;
    public event Func<Task<string?>>? RequestPresetImportCode;
    public event Action? RequestShowFaq;
    public event Func<Game, int?, bool, string, Task<ModSourceDialogResult?>>? RequestModSourceDialog;
    public event Func<Game, Task<UninstallChoice>>? RequestUninstallChoice;
    public event Func<string, Task<SavePresetDialogResult?>>? RequestSavePresetDialog;
    public event Func<Game, IReadOnlyList<SavedGamePreset>, Task>? RequestSavedPresetLibrary;
    public event Func<VersionInfo, Task>? RequestShowAppUpdate;
    public event Func<Task<bool>>? RequestConfirmClearCache;
    public event Func<string, Task>? RequestCopyToClipboard;

    private GenericGameService GenericGames => new(_pathService);

    public MainWindowViewModel(
        IGameDatabaseService gameDatabaseService,
        ISteamDetectionService steamDetectionService,
        IConfigService configService,
        IPresetService presetService,
        IManualOverrideService manualOverrideService,
        IThumbnailService thumbnailService,
        IModService modService,
        IModVersionService modVersionService,
        IAutoSaveService autoSaveService,
        IPresetSharingService presetSharingService,
        IUE4SSUpdateService ue4ssUpdateService,
        IAddonService addonService,
        IFaqService faqService,
        IConfigCategoryService configCategoryService,
        IUserPreferencesService userPreferencesService,
        ILutrisDetectionService lutrisDetectionService,
        IHeroicDetectionService heroicDetectionService,
        IProtonDbService protonDbService,
        IPathService? pathService = null,
        IGamePresetLibraryService? presetLibraryService = null,
        IAppUpdateService? appUpdateService = null)
    {
        _pathService = pathService ?? new PathService();
        _gameDatabaseService = gameDatabaseService;
        _steamDetectionService = steamDetectionService;
        _configService = configService;
        _presetService = presetService;
        _manualOverrideService = manualOverrideService;
        _thumbnailService = thumbnailService;
        _modService = modService;
        _modVersionService = modVersionService;
        _autoSaveService = autoSaveService;
        _presetSharingService = presetSharingService;
        _ue4ssUpdateService = ue4ssUpdateService;
        _addonService = addonService;
        _faqService = faqService;
        _configCategoryService = configCategoryService;
        _userPreferencesService = userPreferencesService;
        _lutrisDetectionService = lutrisDetectionService;
        _heroicDetectionService = heroicDetectionService;
        _protonDbService = protonDbService;
        _presetLibraryService = presetLibraryService ?? new GamePresetLibraryService(_pathService);
        _appUpdateService = appUpdateService ?? new AppUpdateService(_pathService);

        _thumbnailService.ThumbnailsUpdated += OnThumbnailsUpdated;
        _autoSaveService.SaveCompleted += OnAutoSaveCompleted;
        _autoSaveService.SaveFailed += OnAutoSaveFailed;

        _suppressPreferenceSaves = true;
        try
        {
            var preferences = _userPreferencesService.Load();
            _hideDescriptions = preferences.HideDescriptions;
            _useFriendlySettingNames = preferences.UseFriendlySettingNames;
            _showDefaults = preferences.ShowDefaults;
            _showCategories = preferences.ShowCategories;
            _fontSize = preferences.FontSize > 0 ? preferences.FontSize : 13;
            _overlayHotkeyEnabled = preferences.OverlayHotkeyEnabled;
            var normalizedDuration = SettingHighlightPolicy.NormalizeDuration(preferences.SettingHighlightDurationSeconds);
            var durationIndex = Array.IndexOf(HighlightDurations, normalizedDuration);
            _highlightDurationIndex = durationIndex >= 0 ? durationIndex : 2;
        }
        finally
        {
            _suppressPreferenceSaves = false;
        }
    }

    /// <summary>
    /// Parameterless constructor for design-time and unit-test support.
    /// </summary>
    public MainWindowViewModel() : this(
        new GameDatabaseService(new PathService()),
        new SteamDetectionService(new PathService(), new ManualOverrideService(new PathService())),
        new ConfigService(new PathService()),
        new PresetService(),
        new ManualOverrideService(new PathService()),
        new ThumbnailService(new PathService()),
        new ModService(new PathService(), new ModVersionService(new PathService())),
        new ModVersionService(new PathService()),
        new AutoSaveService(new ConfigService(new PathService())),
        new PresetSharingService(),
        new UE4SSUpdateService(new PathService()),
        new AddonService(new PathService()),
        new FaqService(new PathService()),
        new ConfigCategoryService(new PathService()),
        new UserPreferencesService(new PathService()),
        new LutrisDetectionService(new PathService()),
        new HeroicDetectionService(new PathService()),
        new ProtonDbService())
    {
    }

    private void DispatchToUi(Action action)
    {
        if (Avalonia.Application.Current != null)
            Avalonia.Threading.Dispatcher.UIThread.Post(action);
        else
            action();
    }

    private Task DispatchToUiAsync(Action action)
    {
        if (Avalonia.Application.Current != null)
            return Avalonia.Threading.Dispatcher.UIThread.InvokeAsync(action).GetTask();
        action();
        return Task.CompletedTask;
    }

    private void OnAutoSaveCompleted(object? sender, AutoSaveEventArgs e)
    {
        DispatchToUi(() =>
        {
            IsAutoSaving = false;
            StatusMessage = "Configuration saved";
        });
    }

    private void OnAutoSaveFailed(object? sender, AutoSaveEventArgs e)
    {
        DispatchToUi(() =>
        {
            IsAutoSaving = false;
            StatusMessage = $"Auto-save failed: {e.Error?.Message ?? "Unknown error"}";
        });
    }

    private void OnThumbnailsUpdated()
    {
        DispatchToUi(() =>
        {
            foreach (var game in AllGames)
            {
                game.RefreshThumbnailPath(_thumbnailService.GetThumbnailPath(game.Name));
            }
        });
    }

    partial void OnSearchTextChanged(string value) => FilterGames();

    partial void OnConfigSearchTextChanged(string value) => RebuildConfigCategories();

    partial void OnHideDescriptionsChanged(bool value)
    {
        SavePreferences();
        if (SelectedGame != null)
            LoadGameConfig(SelectedGame);
    }

    partial void OnUseFriendlySettingNamesChanged(bool value)
    {
        SavePreferences();
        foreach (var setting in ConfigSettings)
            setting.UseFriendlyName = value;
    }

    partial void OnShowDefaultsChanged(bool value)
    {
        SavePreferences();
        foreach (var setting in ConfigSettings)
            setting.ShowDefault = value;
    }

    partial void OnShowCategoriesChanged(bool value)
    {
        SavePreferences();
        RebuildConfigCategories();
    }

    partial void OnFontSizeChanged(double value) => SavePreferences();

    partial void OnOverlayHotkeyEnabledChanged(bool value) => SavePreferences();

    partial void OnSkipUE4SSChanged(bool value)
    {
        if (_suppressPreferenceSaves || SelectedGame == null || string.IsNullOrWhiteSpace(SelectedGame.Name) || SelectedGame.IsRootOnlyMod)
            return;

        SavePreferences(p => p.SetSkipUE4SS(SelectedGame.Name, value));
    }

    partial void OnHighlightDurationIndexChanged(int value)
    {
        SavePreferences();
        var duration = SettingHighlightDurationSeconds;
        foreach (var setting in ConfigSettings)
            setting.ConfigureHighlighting(duration);
    }

    partial void OnAvailableAppUpdateChanged(VersionInfo? value)
    {
        OnPropertyChanged(nameof(HasAppUpdateAvailable));
        OnPropertyChanged(nameof(AppUpdateBannerText));
    }

    private void SavePreferences(Action<UserPreferences>? mutate = null)
    {
        if (_suppressPreferenceSaves) return;

        // Reload first so GenericModOverrides and any other persisted keys are never overwritten.
        var preferences = _userPreferencesService.Load();
        preferences.HideDescriptions = HideDescriptions;
        preferences.UseFriendlySettingNames = UseFriendlySettingNames;
        preferences.ShowDefaults = ShowDefaults;
        preferences.ShowCategories = ShowCategories;
        preferences.FontSize = FontSize;
        preferences.OverlayHotkeyEnabled = OverlayHotkeyEnabled;
        preferences.SettingHighlightDurationSeconds = SettingHighlightDurationSeconds;
        if (SelectedGame != null && !string.IsNullOrWhiteSpace(SelectedGame.Name))
            preferences.LastSelectedGameKey = SelectedGame.Name;

        mutate?.Invoke(preferences);
        _userPreferencesService.Save(preferences);
    }

    /// <summary>
    /// Clears cached downloads and cloud metadata while preserving user preferences,
    /// saved presets, manual game overrides, generic games, and mod install records.
    /// </summary>
    [RelayCommand]
    private async Task ClearCacheAsync()
    {
        if (RequestConfirmClearCache != null)
        {
            var confirmed = await RequestConfirmClearCache.Invoke();
            if (!confirmed) return;
        }

        try
        {
            var dataPath = _pathService.GetDataPath();
            var cacheFiles = new[]
            {
                "gamedata.json",
                "mods_manifest.json",
                "addons_manifest.json",
                "description_overrides.json",
                "name_overrides.json",
                "ui_categories.json",
                "faq.json",
                "ue4ss_cache.json"
            };
            foreach (var file in cacheFiles)
            {
                AtomicFile.SafeDelete(Path.Combine(dataPath, file));
            }

            var cacheDirs = new[] { "Thumbnails", "ue4ss_cache", "Updates" };
            foreach (var dirName in cacheDirs)
            {
                var dir = Path.Combine(dataPath, dirName);
                if (Directory.Exists(dir))
                {
                    try { Directory.Delete(dir, recursive: true); } catch { }
                }
            }

            StatusMessage = "Cached downloads and metadata cleared. Preferences, saved presets, manual games, and install records were preserved.";
        }
        catch (Exception ex)
        {
            StatusMessage = $"Failed to clear cache: {ex.Message}";
        }
    }

    /// <summary>
    /// Checks for a newer Linux release silently at startup and shows the update window if found.
    /// </summary>
    public async Task CheckAppUpdateSilentlyAsync()
    {
        try
        {
            var newVersion = await _appUpdateService.CheckForAppUpdateAsync();
            if (newVersion != null)
            {
                await DispatchToUiAsync(() =>
                {
                    AvailableAppUpdate = newVersion;
                    AppUpdateStatusText = $"Update available: v{newVersion.Version}";
                });

                if (RequestShowAppUpdate != null)
                {
                    await DispatchToUiAsync(() => { _ = RequestShowAppUpdate.Invoke(newVersion); });
                }
            }
        }
        catch (Exception ex)
        {
            System.Diagnostics.Debug.WriteLine($"Silent app update check failed: {ex.Message}");
        }
    }

    [RelayCommand]
    private async Task CheckAppUpdateAsync()
    {
        if (IsCheckingAppUpdate) return;
        IsCheckingAppUpdate = true;
        AppUpdateStatusText = "Checking for updates...";

        try
        {
            var newVersion = await _appUpdateService.CheckForAppUpdateAsync();
            if (newVersion != null)
            {
                AvailableAppUpdate = newVersion;
                AppUpdateStatusText = $"Update available: v{newVersion.Version}";
                StatusMessage = $"Ultra+ Manager v{newVersion.Version} is available.";
                if (RequestShowAppUpdate != null)
                    await RequestShowAppUpdate.Invoke(newVersion);
            }
            else
            {
                AvailableAppUpdate = null;
                AppUpdateStatusText = $"You are running the latest version (v{AppVersion}).";
                StatusMessage = AppUpdateStatusText;
            }
        }
        catch (Exception ex)
        {
            AppUpdateStatusText = $"Update check failed: {ex.Message}";
            StatusMessage = AppUpdateStatusText;
        }
        finally
        {
            IsCheckingAppUpdate = false;
        }
    }

    [RelayCommand]
    private async Task OpenAppUpdateDialogAsync()
    {
        if (AvailableAppUpdate != null && RequestShowAppUpdate != null)
            await RequestShowAppUpdate.Invoke(AvailableAppUpdate);
    }

    [RelayCommand]
    private async Task CopyStableLinuxLinkAsync()
    {
        if (RequestCopyToClipboard != null)
        {
            await RequestCopyToClipboard.Invoke(StableLinuxDownloadUrl);
            StatusMessage = "Copied stable Linux download link to clipboard";
        }
    }

    /// <summary>
    /// Updates UE4SS.dll to the latest experimental build for every installed game with
    /// UltraPlus installed via UE4SS.
    /// </summary>
    [RelayCommand]
    private async Task UpdateAllUE4SSAsync()
    {
        if (IsUpdatingUE4SS) return;

        var ue4ssGames = InstalledGames
            .Where(g => g.HasUltraPlus && _configService.GetConfigPath(g) != null)
            .ToList();

        if (ue4ssGames.Count == 0)
        {
            StatusMessage = "No games with UE4SS were detected.";
            return;
        }

        IsUpdatingUE4SS = true;
        Ue4ssUpdateProgress = 0;
        Ue4ssUpdateStatus = "Fetching latest UE4SS build...";

        try
        {
            var succeeded = 0;
            var failed = new List<string>();

            for (var i = 0; i < ue4ssGames.Count; i++)
            {
                var game = ue4ssGames[i];
                Ue4ssUpdateStatus = $"Updating {game.DisplayName} ({i + 1}/{ue4ssGames.Count})...";

                var result = await _ue4ssUpdateService.UpdateGameAsync(game);
                if (result.Success) succeeded++;
                else failed.Add($"{game.DisplayName}: {result.Message}");

                Ue4ssUpdateProgress = (double)(i + 1) / ue4ssGames.Count * 100;
            }

            var summary = $"Updated UE4SS for {succeeded} of {ue4ssGames.Count} game(s).";
            if (failed.Count > 0)
                summary += $" Failed: {string.Join("; ", failed)}";
            StatusMessage = summary;
        }
        catch (Exception ex)
        {
            StatusMessage = $"UE4SS update failed: {ex.Message}";
        }
        finally
        {
            IsUpdatingUE4SS = false;
            Ue4ssUpdateProgress = 0;
            Ue4ssUpdateStatus = string.Empty;
        }
    }

    [RelayCommand]
    private async Task UpdateSelectedGameUE4SSAsync()
    {
        if (SelectedGame == null || !SelectedGame.HasUltraPlus || IsLoading) return;
        IsLoading = true;
        StatusMessage = $"Updating UE4SS for {SelectedGame.DisplayName}...";
        try
        {
            var result = await _ue4ssUpdateService.UpdateGameAsync(SelectedGame);
            StatusMessage = result.Success
                ? $"Updated UE4SS for {SelectedGame.DisplayName}: {result.Message}"
                : $"UE4SS update failed: {result.Message}";
        }
        catch (Exception ex)
        {
            StatusMessage = $"UE4SS update failed: {ex.Message}";
        }
        finally
        {
            IsLoading = false;
        }
    }

    partial void OnSelectedGameChanged(Game? value)
    {
        _autoSaveService.CancelPendingSave();
        IsAutoSaving = false;

        if (value != null)
        {
            var previousSuppress = _suppressPreferenceSaves;
            _suppressPreferenceSaves = true;
            try
            {
                SkipUE4SS = _userPreferencesService.Load().GetSkipUE4SS(value.Name);
            }
            finally
            {
                _suppressPreferenceSaves = previousSuppress;
            }

            SavePreferences(p => p.LastSelectedGameKey = value.Name);
            LoadGameConfig(value);
            LoadPresets(value);
            LoadModVersionsAsync(value);
            UpdateInstalledModVersion(value);
            _ = LoadAddonsAsync(value);
        }
        else
        {
            var previousSuppress = _suppressPreferenceSaves;
            _suppressPreferenceSaves = true;
            try
            {
                SkipUE4SS = false;
            }
            finally
            {
                _suppressPreferenceSaves = previousSuppress;
            }

            UnsubscribeFromSettingChanges();
            ConfigSettings.Clear();
            ConfigCategories.Clear();
            AvailablePresets.Clear();
            AvailableModVersions.Clear();
            Addons.Clear();
            SelectedPreset = null;
            InstalledModVersion = null;
            OnPropertyChanged(nameof(HasNewSettings));
        }

        ApplyPresetCommand.NotifyCanExecuteChanged();
        InstallModCommand.NotifyCanExecuteChanged();
        InstallFromFileCommand.NotifyCanExecuteChanged();
        UninstallModCommand.NotifyCanExecuteChanged();
        ChangeModSourceCommand.NotifyCanExecuteChanged();
    }

    /// <summary>
    /// Filters games based on search text.
    /// </summary>
    private void FilterGames()
    {
        InstalledGames.Clear();
        NotInstalledGames.Clear();

        var filtered = string.IsNullOrWhiteSpace(SearchText)
            ? AllGames
            : AllGames.Where(g =>
                g.DisplayName?.Contains(SearchText, StringComparison.OrdinalIgnoreCase) == true ||
                g.Name?.Contains(SearchText, StringComparison.OrdinalIgnoreCase) == true);

        foreach (var game in filtered.OrderBy(g => g.DisplayName))
        {
            if (game.IsInstalled)
                InstalledGames.Add(game);
            else
                NotInstalledGames.Add(game);
        }
    }

    private void ObserveKnownSettings(Game game)
    {
        _newSettingsTracker ??= new NewSettingsTracker(LoadKnownSettings());
        if (_newSettingsTracker.Observe(game.Name, ConfigSettings.Select(s => s.Key)))
        {
            SaveKnownSettings(_newSettingsTracker.KnownSettings);
        }
        OnPropertyChanged(nameof(HasNewSettings));
    }

    private Dictionary<string, HashSet<string>> LoadKnownSettings()
    {
        try
        {
            var path = Path.Combine(_pathService.GetDataPath(), KnownSettingsFileName);
            if (File.Exists(path))
            {
                var parsed = JsonSerializer.Deserialize<Dictionary<string, HashSet<string>>>(File.ReadAllText(path));
                if (parsed != null) return parsed;
            }
        }
        catch { }
        return new Dictionary<string, HashSet<string>>(StringComparer.OrdinalIgnoreCase);
    }

    private void SaveKnownSettings(Dictionary<string, HashSet<string>> known)
    {
        try
        {
            var path = Path.Combine(_pathService.GetDataPath(), KnownSettingsFileName);
            AtomicFile.WriteAllText(path, JsonSerializer.Serialize(known, new JsonSerializerOptions { WriteIndented = true }));
        }
        catch { }
    }

    [RelayCommand]
    private void DismissNewSettings()
    {
        if (SelectedGame == null || _newSettingsTracker == null) return;
        _newSettingsTracker.Dismiss(SelectedGame.Name);
        OnPropertyChanged(nameof(HasNewSettings));
        RebuildConfigCategories();
    }

    [RelayCommand]
    private void ExpandAllCategories()
    {
        foreach (var group in ConfigCategories)
            group.IsExpanded = true;
    }

    [RelayCommand]
    private void CollapseAllCategories()
    {
        foreach (var group in ConfigCategories)
            group.IsExpanded = false;
    }

    /// <summary>
    /// Loads configuration for the selected game.
    /// </summary>
    private void LoadGameConfig(Game game)
    {
        UnsubscribeFromSettingChanges();
        ConfigSettings.Clear();

        var configPath = _configService.GetConfigPath(game);
        if (configPath == null)
        {
            ConfigCategories.Clear();
            OnPropertyChanged(nameof(HasNewSettings));
            return;
        }

        var highlightDuration = SettingHighlightDurationSeconds;
        var settings = _configService.LoadConfig(configPath);
        foreach (var setting in settings)
        {
            if (HideDescriptions)
                setting.Description = null;
            setting.UseFriendlyName = UseFriendlySettingNames;
            setting.ShowDefault = ShowDefaults;
            setting.ConfigureHighlighting(highlightDuration);
            ConfigSettings.Add(setting);
        }

        ObserveKnownSettings(game);
        SubscribeToSettingChanges();
        RebuildConfigCategories();
    }

    private static readonly string[] DefaultExpandedCategories = { "New Settings", "System", "U+ Custom" };

    /// <summary>
    /// Groups the currently loaded ConfigSettings into display categories, prepending a
    /// temporary "New Settings" section for newly introduced keys and honoring ConfigSearchText.
    /// </summary>
    private void RebuildConfigCategories()
    {
        ConfigCategories.Clear();

        var query = ConfigSearchText?.Trim() ?? string.Empty;
        var hasQuery = !string.IsNullOrEmpty(query);
        var filteredSettings = hasQuery
            ? ConfigSettings.Where(s =>
                s.Key.Contains(query, StringComparison.OrdinalIgnoreCase) ||
                s.DisplayName.Contains(query, StringComparison.OrdinalIgnoreCase) ||
                (s.Description?.Contains(query, StringComparison.OrdinalIgnoreCase) == true) ||
                (s.Category?.Contains(query, StringComparison.OrdinalIgnoreCase) == true) ||
                (s.Value?.Contains(query, StringComparison.OrdinalIgnoreCase) == true)).ToList()
            : ConfigSettings.ToList();

        if (SelectedGame != null && _newSettingsTracker != null)
        {
            var newSettings = filteredSettings
                .Where(s => _newSettingsTracker.IsNew(SelectedGame.Name, s.Key))
                .ToList();
            if (newSettings.Count > 0)
            {
                var newGroup = new ConfigCategoryGroup { Name = "New Settings", IsExpanded = true };
                foreach (var setting in newSettings)
                    newGroup.Settings.Add(setting);
                ConfigCategories.Add(newGroup);
            }
        }

        var remaining = SelectedGame != null && _newSettingsTracker != null
            ? filteredSettings.Where(s => !_newSettingsTracker.IsNew(SelectedGame.Name, s.Key)).ToList()
            : filteredSettings;

        if (!ShowCategories)
        {
            if (remaining.Count > 0)
            {
                var flat = new ConfigCategoryGroup { Name = "All Settings", IsExpanded = true };
                foreach (var setting in remaining.OrderBy(s => s.DisplayName, StringComparer.OrdinalIgnoreCase))
                    flat.Settings.Add(setting);
                ConfigCategories.Add(flat);
            }
            return;
        }

        foreach (var group in _configCategoryService.CategorizeSettings(remaining))
        {
            group.IsExpanded = hasQuery || DefaultExpandedCategories.Contains(group.Name);
            ConfigCategories.Add(group);
        }
    }

    /// <summary>
    /// Restores the selected game's config to its shipped defaults by copying the
    /// .default backup over the live config, then reloading through the normal pipeline.
    /// </summary>
    [RelayCommand]
    private void ResetToDefaults()
    {
        if (SelectedGame == null) return;

        var configPath = _configService.GetConfigPath(SelectedGame);
        if (configPath == null) return;

        var defaultPath = configPath.Replace(".ini", ".default");
        if (!File.Exists(defaultPath))
        {
            StatusMessage = "No default configuration found to restore";
            return;
        }

        try
        {
            var oldValues = SnapshotSettingValues();
            File.Copy(defaultPath, configPath, overwrite: true);
            LoadGameConfig(SelectedGame);
            HighlightChanges(oldValues);
            StatusMessage = "Configuration reset to defaults";
        }
        catch (Exception ex)
        {
            StatusMessage = $"Failed to reset configuration: {ex.Message}";
        }
    }

    private Dictionary<string, string> SnapshotSettingValues() =>
        ConfigSettings.ToDictionary(s => s.Key, s => s.Value, StringComparer.OrdinalIgnoreCase);

    private void HighlightChanges(IDictionary<string, string> oldValues)
    {
        foreach (var setting in ConfigSettings)
        {
            if (oldValues.TryGetValue(setting.Key, out var oldValue) && oldValue != setting.Value)
                setting.HighlightChange();
        }
    }

    private static readonly string[] QualityPresetOrder =
    {
        "low", "low_raytracing", "medium", "medium_raytracing", "high", "high_raytracing",
        "veryhigh", "veryhigh_raytracing", "epic", "epic_raytracing"
    };

    public (bool HasDefaults, List<string> QualityPresets, List<string> OtherPresets) GetWizardPresets()
    {
        var configDir = GetSelectedGameConfigDir();
        if (SelectedGame?.HasUltraPlus != true || configDir == null)
            return (false, new List<string>(), new List<string>());

        var presets = _presetService.GetAvailablePresets(configDir)
            .Select(PresetNameAlias.ToDisplayName)
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .ToList();

        var hasDefaults = presets.Any(p => p.Equals(PresetNameAlias.RecommendedDisplayName, StringComparison.OrdinalIgnoreCase));
        var qualityPresets = presets
            .Where(p => QualityPresetOrder.Contains(p.ToLowerInvariant()))
            .OrderBy(p => Array.IndexOf(QualityPresetOrder, p.ToLowerInvariant()))
            .ToList();
        var otherPresets = presets
            .Where(p => !p.Equals(PresetNameAlias.RecommendedDisplayName, StringComparison.OrdinalIgnoreCase)
                && !QualityPresetOrder.Contains(p.ToLowerInvariant()))
            .OrderBy(p => p, StringComparer.OrdinalIgnoreCase)
            .ToList();

        return (hasDefaults, qualityPresets, otherPresets);
    }

    public List<ConfigSetting> GetWizardCategorySettings(string category)
    {
        if (string.IsNullOrEmpty(category))
            return new List<ConfigSetting>();

        var group = ConfigCategories.FirstOrDefault(g => string.Equals(g.Name, category, StringComparison.OrdinalIgnoreCase));
        return group?.Settings.Select(s => s.Clone()).ToList() ?? new List<ConfigSetting>();
    }

    public bool HasSetting(string key)
    {
        if (string.IsNullOrEmpty(key))
            return false;

        return ConfigSettings.Any(s => string.Equals(s.Key, key, StringComparison.OrdinalIgnoreCase));
    }

    public FaqEntry? FindFaqEntry(string questionContains)
    {
        if (string.IsNullOrEmpty(questionContains))
            return null;

        return _faqService.GetEntries()
            .FirstOrDefault(f => f.Question.Contains(questionContains, StringComparison.OrdinalIgnoreCase));
    }

    public bool CanResetToDefaults()
    {
        if (SelectedGame?.HasUltraPlus != true) return false;
        var configPath = _configService.GetConfigPath(SelectedGame);
        if (configPath == null) return false;

        var defaultPath = configPath.Replace(".ini", ".default");
        return File.Exists(defaultPath);
    }

    private string? GetSelectedGameConfigDir()
    {
        if (SelectedGame == null) return null;
        var configPath = _configService.GetConfigPath(SelectedGame);
        return string.IsNullOrEmpty(configPath) ? null : Path.GetDirectoryName(configPath);
    }

    public void ApplyWizardConfiguration(bool resetFirst, IReadOnlyList<string> presetNames, IReadOnlyDictionary<string, string> overrides)
    {
        if (SelectedGame?.HasUltraPlus != true) return;

        var configPath = _configService.GetConfigPath(SelectedGame);
        if (configPath == null) return;

        var hasPresets = presetNames != null && presetNames.Count > 0;
        var hasOverrides = overrides != null && overrides.Count > 0;
        if (!resetFirst && !hasPresets && !hasOverrides) return;

        var oldValues = SnapshotSettingValues();

        if (resetFirst)
        {
            ResetToDefaults();
        }

        var configDir = GetSelectedGameConfigDir();
        if (string.IsNullOrEmpty(configDir)) return;

        UnsubscribeFromSettingChanges();
        try
        {
            var changed = false;

            if (hasPresets)
            {
                foreach (var presetName in presetNames!)
                {
                    if (string.IsNullOrEmpty(presetName)) continue;
                    var storageName = PresetNameAlias.ToStorageName(presetName);
                    if (_presetService.ApplyPreset(configDir, storageName, ConfigSettings.ToList()))
                        changed = true;
                }
            }

            if (hasOverrides)
            {
                foreach (var kvp in overrides!)
                {
                    if (_configService.UpdateSettingValue(ConfigSettings.ToList(), kvp.Key, kvp.Value))
                        changed = true;
                }
            }

            if (changed)
            {
                _ = _configService.SaveConfigAsync(configPath, ConfigSettings.ToList());
                StatusMessage = "Wizard configuration applied";
            }

            if (changed || resetFirst)
            {
                HighlightChanges(oldValues);
            }
        }
        finally
        {
            SubscribeToSettingChanges();
        }
    }

    private void SubscribeToSettingChanges()
    {
        foreach (var setting in ConfigSettings)
        {
            setting.PropertyChanged += OnSettingPropertyChanged;
        }
    }

    private void UnsubscribeFromSettingChanges()
    {
        foreach (var setting in ConfigSettings)
        {
            setting.PropertyChanged -= OnSettingPropertyChanged;
        }
    }

    private void OnSettingPropertyChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName != nameof(ConfigSetting.Value))
            return;

        if (SelectedGame == null)
            return;

        if (sender is ConfigSetting changedSetting)
            changedSetting.HighlightChange();

        var configPath = _configService.GetConfigPath(SelectedGame);
        if (string.IsNullOrEmpty(configPath))
            return;

        IsAutoSaving = true;
        _autoSaveService.ScheduleSave(configPath, ConfigSettings.ToList());
    }

    /// <summary>
    /// Loads available presets for the selected game (shipped INI presets + durable library presets).
    /// </summary>
    private void LoadPresets(Game game)
    {
        AvailablePresets.Clear();
        SelectedPreset = null;

        var installedPresets = new List<string>();
        var configPath = _configService.GetConfigPath(game);
        if (configPath != null)
        {
            var configDir = Path.GetDirectoryName(configPath);
            if (configDir != null)
            {
                installedPresets = _presetService.GetAvailablePresets(configDir)
                    .Select(PresetNameAlias.ToDisplayName)
                    .Distinct(StringComparer.OrdinalIgnoreCase)
                    .ToList();
            }
        }

        foreach (var preset in _presetLibraryService.GetAvailablePresetNames(game.Name, installedPresets))
        {
            AvailablePresets.Add(preset);
        }
    }

    private async Task LoadAddonsAsync(Game game)
    {
        var addons = await _addonService.GetAddonsAsync(game);
        if (SelectedGame != game) return;

        Addons.Clear();
        foreach (var addon in addons)
        {
            Addons.Add(addon);
        }
    }

    [RelayCommand]
    private async Task InstallAddonAsync(GameAddon? addon)
    {
        if (SelectedGame == null || addon == null) return;

        IsLoading = true;
        StatusMessage = $"Installing addon {addon.Name}...";
        try
        {
            var (progress, cancellationToken) = StartTransfer();
            var success = await _addonService.InstallAddonAsync(SelectedGame, addon, progress, cancellationToken);
            StatusMessage = success
                ? $"Installed addon {addon.Name}"
                : WasTransferCancelled
                    ? $"Cancelled installing addon {addon.Name}"
                    : $"Failed to install addon {addon.Name}";
        }
        finally
        {
            EndTransfer();
            IsLoading = false;
        }

        await LoadAddonsAsync(SelectedGame);
    }

    private (IProgress<ArchiveTransferProgress> Progress, System.Threading.CancellationToken CancellationToken) StartTransfer()
    {
        EndTransfer();
        var generation = _transferGeneration;
        _transferCancellation = new System.Threading.CancellationTokenSource();
        CanCancelTransfer = true;

        var progress = new Progress<ArchiveTransferProgress>(report =>
        {
            if (generation != _transferGeneration || WasTransferCancelled) return;
            IsTransferDeterminate = report.IsDeterminate;
            TransferPercent = report.Percent;

            if (report.Stage == ArchiveTransferStage.Extracting &&
                report.IsDeterminate &&
                report.CompletedBytes >= report.TotalBytes)
            {
                CanCancelTransfer = false;
                TransferStatus = "Finishing...";
                return;
            }

            TransferStatus = report.Describe();
        });

        return (progress, _transferCancellation.Token);
    }

    private bool WasTransferCancelled => _transferCancellation?.IsCancellationRequested == true;

    [RelayCommand]
    private void CancelTransfer()
    {
        if (!CanCancelTransfer || _transferCancellation == null) return;
        CanCancelTransfer = false;
        TransferStatus = "Cancelling...";
        _transferCancellation.Cancel();
    }

    private void EndTransfer()
    {
        _transferGeneration++;
        _transferCancellation?.Dispose();
        _transferCancellation = null;
        CanCancelTransfer = false;
        IsTransferDeterminate = false;
        TransferPercent = 0;
        TransferStatus = DefaultTransferStatus;
    }

    [RelayCommand]
    private async Task UninstallAddonAsync(GameAddon? addon)
    {
        if (SelectedGame == null || addon == null) return;

        var success = await _addonService.UninstallAddonAsync(SelectedGame, addon);
        StatusMessage = success
            ? $"Uninstalled addon {addon.Name}"
            : $"Failed to uninstall addon {addon.Name}";

        await LoadAddonsAsync(SelectedGame);
    }

    /// <summary>
    /// Refreshes the game list from database, detects installed games, and applies generic mod overrides.
    /// </summary>
    [RelayCommand]
    private async Task RefreshGamesAsync()
    {
        IsLoading = true;
        StatusMessage = "Refreshing games...";
        var previouslySelectedKey = SelectedGame?.Name;

        try
        {
            await Task.Run(async () =>
            {
                var gameData = _gameDatabaseService.LoadLocalDatabase() ?? new GameData();
                gameData.SupportedGames ??= new();

                var allGames = _steamDetectionService.DetectInstalledGames(gameData);
                _lutrisDetectionService.FillInInstalledGames(allGames, gameData);
                _heroicDetectionService.FillInInstalledGames(allGames, gameData);

                var preferences = _userPreferencesService.Load();
                GenericGameService.ApplyGenericModOverrides(allGames, preferences.GenericModOverrides);

                string? genericError = null;
                try
                {
                    foreach (var generic in GenericGames.LoadGames())
                    {
                        if (!allGames.Any(game => game.IsInstalled &&
                            Path.GetFullPath(Path.Combine(game.Path, game.Config?.ue_game_path ?? "")) == generic.Path))
                            allGames.Add(generic);
                    }
                }
                catch (Exception ex) { genericError = $" Could not load manual games: {ex.Message}"; }

                var installedCount = allGames.Count(g => g.IsInstalled);

                foreach (var game in allGames)
                {
                    game.ThumbnailPath = _thumbnailService.GetThumbnailPath(game.Name);
                    if (game.IsInstalled && game.HasUltraPlus)
                        game.InstalledVersion = _modService.GetInstalledVersion(game);
                }

                await DispatchToUiAsync(() =>
                {
                    AllGames.Clear();
                    Games.Clear();
                    InstalledGames.Clear();
                    NotInstalledGames.Clear();

                    foreach (var game in allGames.OrderBy(g => g.DisplayName))
                    {
                        AllGames.Add(game);
                        Games.Add(game);

                        if (game.IsInstalled)
                            InstalledGames.Add(game);
                        else
                            NotInstalledGames.Add(game);
                    }

                    if (!string.IsNullOrEmpty(previouslySelectedKey))
                    {
                        SelectedGame = AllGames.FirstOrDefault(g => g.Name == previouslySelectedKey);
                    }
                    else if (!_hasRestoredInitialGameSelection)
                    {
                        _hasRestoredInitialGameSelection = true;
                        var remembered = !string.IsNullOrWhiteSpace(preferences.LastSelectedGameKey)
                            ? InstalledGames.FirstOrDefault(g => g.Name == preferences.LastSelectedGameKey)
                            : null;
                        SelectedGame = remembered ?? InstalledGames.FirstOrDefault();
                    }

                    StatusMessage = $"Found {installedCount} installed games ({allGames.Count} total){genericError}";
                });
            });

            var gamesSnapshot = AllGames.ToList();
            _ = Task.Run(async () =>
            {
                try { await _thumbnailService.SyncMissingThumbnailsAsync(gamesSnapshot); }
                catch (Exception ex) { Console.WriteLine($"Thumbnail sync error: {ex.Message}"); }
            });

            _ = Task.Run(async () =>
            {
                try { await LoadProtonDbRatingsAsync(); }
                catch (Exception ex) { Console.WriteLine($"ProtonDB rating fetch error: {ex.Message}"); }
            });

            _ = Task.Run(async () =>
            {
                try { await RefreshAvailableModVersionsForInstalledGamesAsync(); }
                catch (Exception ex) { Console.WriteLine($"Mod version check error: {ex.Message}"); }
            });
        }
        catch (Exception ex)
        {
            StatusMessage = $"Error: {ex.Message}";
        }
        finally
        {
            IsLoading = false;
        }
    }

    private async Task RefreshAvailableModVersionsForInstalledGamesAsync()
    {
        var targets = InstalledGames.Where(g => g.HasUltraPlus).ToList();
        foreach (var game in targets)
        {
            var versions = await _modVersionService.GetLast5VersionsAsync(
                game.Name,
                game.Platform,
                game.Config?.mod_filename_prefixes?.FirstOrDefault());
            var latest = versions.FirstOrDefault()?.Version;
            if (!string.IsNullOrEmpty(latest))
            {
                DispatchToUi(() => game.AvailableVersion = latest);
            }
        }
    }

    private async Task LoadProtonDbRatingsAsync()
    {
        var targets = InstalledGames
            .Where(g => !string.IsNullOrEmpty(g.SteamAppId) && string.IsNullOrEmpty(g.ProtonDbTier))
            .ToList();

        foreach (var game in targets)
        {
            var tier = await _protonDbService.GetTierAsync(game.SteamAppId!);
            if (string.IsNullOrEmpty(tier))
                continue;

            DispatchToUi(() => game.ProtonDbTier = tier);
        }
    }

    [RelayCommand]
    private void OpenProtonDb(Game? game)
    {
        if (string.IsNullOrEmpty(game?.SteamAppId))
            return;

        OpenExternalTarget(_protonDbService.GetProtonDbUrl(game.SteamAppId));
    }

    [RelayCommand]
    private void OpenUrl(string? url)
    {
        if (string.IsNullOrWhiteSpace(url)) return;
        if (!Uri.TryCreate(url, UriKind.Absolute, out var uri) ||
            (!uri.Scheme.Equals("https", StringComparison.OrdinalIgnoreCase) &&
             !uri.Scheme.Equals("http", StringComparison.OrdinalIgnoreCase)))
            return;

        OpenExternalTarget(url);
    }

    [RelayCommand]
    private void LaunchGame()
    {
        if (SelectedGame == null) return;
        if (!string.IsNullOrWhiteSpace(SelectedGame.SteamAppId))
        {
            OpenExternalTarget($"steam://rungameid/{SelectedGame.SteamAppId}");
            StatusMessage = $"Launching {SelectedGame.DisplayName} via Steam...";
            return;
        }

        StatusMessage = "Direct launch is available for Steam games. Launch non-Steam games through Lutris, Heroic, or your Proton runner.";
    }

    [RelayCommand]
    private void OpenGameFolder()
    {
        if (SelectedGame == null || string.IsNullOrWhiteSpace(SelectedGame.Path) || !Directory.Exists(SelectedGame.Path))
        {
            StatusMessage = "Game folder not found.";
            return;
        }

        OpenExternalTarget(SelectedGame.Path);
    }

    [RelayCommand]
    private void OpenUE4SSFolder()
    {
        if (SelectedGame == null) return;
        var ue4ssPath = UE4SSUpdateService.ResolveUE4SSPath(SelectedGame);
        if (string.IsNullOrWhiteSpace(ue4ssPath) || !Directory.Exists(ue4ssPath))
        {
            StatusMessage = "UE4SS folder not found for this game.";
            return;
        }

        OpenExternalTarget(ue4ssPath);
    }

    [RelayCommand]
    private async Task CopyUE4SSLogAsync()
    {
        if (SelectedGame == null || RequestCopyToClipboard == null) return;
        var ue4ssPath = UE4SSUpdateService.ResolveUE4SSPath(SelectedGame);
        var logPath = ue4ssPath != null ? Path.Combine(ue4ssPath, "UE4SS.log") : null;
        if (string.IsNullOrEmpty(logPath) || !File.Exists(logPath))
        {
            StatusMessage = "UE4SS.log not found. Launch the game at least once to generate it.";
            return;
        }

        try
        {
            await using var stream = new FileStream(logPath, FileMode.Open, FileAccess.Read, FileShare.ReadWrite);
            using var reader = new StreamReader(stream);
            var content = await reader.ReadToEndAsync();
            await RequestCopyToClipboard.Invoke(content);
            StatusMessage = "Copied UE4SS.log to clipboard";
        }
        catch (Exception ex)
        {
            StatusMessage = $"Failed to copy UE4SS.log: {ex.Message}";
        }
    }

    private void OpenExternalTarget(string target)
    {
        try
        {
            System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo
            {
                FileName = target,
                UseShellExecute = true
            });
        }
        catch (Exception ex)
        {
            StatusMessage = $"Could not open {target}: {ex.Message}";
        }
    }

    [RelayCommand]
    private async Task SyncDatabaseAsync()
    {
        IsLoading = true;
        StatusMessage = "Syncing database...";

        try
        {
            var success = await _gameDatabaseService.SyncFromCloudAsync();
            if (success)
            {
                StatusMessage = "Database synced successfully";
                await RefreshGamesAsync();
            }
            else
            {
                StatusMessage = "Cloud sync failed, using local data...";
                await RefreshGamesAsync();
            }
        }
        catch (Exception ex)
        {
            StatusMessage = $"Sync error: {ex.Message}";
            await RefreshGamesAsync();
        }
        finally
        {
            IsLoading = false;
        }
    }

    [RelayCommand]
    private async Task SaveConfigAsync()
    {
        if (SelectedGame == null) return;

        var configPath = _configService.GetConfigPath(SelectedGame);
        if (configPath == null)
        {
            StatusMessage = "No config file found";
            return;
        }

        try
        {
            await _configService.SaveConfigAsync(configPath, ConfigSettings.ToList());
            StatusMessage = "Configuration saved";
        }
        catch (Exception ex)
        {
            StatusMessage = $"Save error: {ex.Message}";
        }
    }

    [RelayCommand(CanExecute = nameof(CanApplyPreset))]
    private void ApplyPreset()
    {
        if (SelectedGame == null || string.IsNullOrEmpty(SelectedPreset))
        {
            StatusMessage = "No preset selected";
            return;
        }

        // First check durable saved preset library
        var savedPreset = _presetLibraryService.GetPreset(SelectedGame.Name, SelectedPreset);
        if (savedPreset != null)
        {
            ApplySavedPresetValues(savedPreset);
            return;
        }

        var configPath = _configService.GetConfigPath(SelectedGame);
        if (configPath == null)
        {
            StatusMessage = "No config path found";
            return;
        }

        var configDir = Path.GetDirectoryName(configPath);
        if (configDir == null) return;

        var storageName = PresetNameAlias.ToStorageName(SelectedPreset);
        var presetPath = Path.Combine(configDir, $"preset_{storageName}.ini");
        if (!File.Exists(presetPath))
        {
            StatusMessage = $"Preset file not found: {presetPath}";
            return;
        }

        try
        {
            var oldValues = SnapshotSettingValues();
            var presetValues = IniParser.ParseFile(presetPath);
            var appliedCount = 0;

            foreach (var kvp in presetValues)
            {
                var setting = ConfigSettings.FirstOrDefault(s => s.Key == kvp.Key);
                if (setting != null)
                {
                    if (setting.Options == null || setting.Options.Length == 0 || setting.Options.Contains(kvp.Value))
                    {
                        setting.Value = kvp.Value;
                        appliedCount++;
                    }
                }
            }

            HighlightChanges(oldValues);
            StatusMessage = $"Applied preset: {SelectedPreset} ({appliedCount} settings)";
        }
        catch (Exception ex)
        {
            StatusMessage = $"Failed to apply preset: {ex.Message}";
        }
    }

    private void ApplySavedPresetValues(SavedGamePreset savedPreset)
    {
        var oldValues = SnapshotSettingValues();
        var appliedCount = 0;
        foreach (var kvp in savedPreset.Settings)
        {
            var setting = ConfigSettings.FirstOrDefault(s =>
                string.Equals(s.Key, kvp.Key, StringComparison.OrdinalIgnoreCase));
            if (setting == null) continue;
            if (setting.Options != null && setting.Options.Length > 0 && !setting.Options.Contains(kvp.Value))
                continue;

            setting.Value = kvp.Value;
            appliedCount++;
        }

        HighlightChanges(oldValues);
        StatusMessage = $"Applied saved preset '{savedPreset.Name}' ({appliedCount} settings)";
    }

    public async Task<bool> RestoreSavedPresetAsync(SavedGamePreset preset)
    {
        if (SelectedGame == null || preset == null) return false;
        ApplySavedPresetValues(preset);
        var configPath = _configService.GetConfigPath(SelectedGame);
        if (!string.IsNullOrEmpty(configPath))
            await _configService.SaveConfigAsync(configPath, ConfigSettings.ToList());
        return true;
    }

    public Task<bool> DeleteSavedPresetAsync(SavedGamePreset preset)
    {
        if (preset == null) return Task.FromResult(false);
        var deleted = _presetLibraryService.DeletePreset(preset.GameKey, preset.Name);
        if (deleted && SelectedGame != null &&
            string.Equals(SelectedGame.Name, preset.GameKey, StringComparison.OrdinalIgnoreCase))
        {
            LoadPresets(SelectedGame);
            StatusMessage = $"Deleted saved preset '{preset.Name}'";
        }
        return Task.FromResult(deleted);
    }

    private bool CanApplyPreset() => SelectedGame != null && !string.IsNullOrEmpty(SelectedPreset);

    partial void OnSelectedPresetChanged(string? value)
    {
        ApplyPresetCommand.NotifyCanExecuteChanged();
        if (!string.IsNullOrEmpty(value) && SelectedGame != null)
        {
            ApplyPreset();
        }
    }

    [RelayCommand]
    private async Task OpenSavePresetDialogAsync()
    {
        if (SelectedGame == null || ConfigSettings.Count == 0 || RequestSavePresetDialog == null)
        {
            StatusMessage = "Load a game with Ultra+ configuration before saving a preset.";
            return;
        }

        var result = await RequestSavePresetDialog.Invoke(SelectedGame.DisplayName);
        if (result == null) return;

        try
        {
            var snapshot = ConfigSettings.ToDictionary(s => s.Key, s => s.Value, StringComparer.OrdinalIgnoreCase);
            _presetLibraryService.SavePreset(
                SelectedGame.Name,
                SelectedGame.DisplayName,
                result.Name,
                result.Description,
                snapshot);
            LoadPresets(SelectedGame);
            StatusMessage = $"Saved preset '{result.Name}' to library";
        }
        catch (Exception ex)
        {
            StatusMessage = $"Failed to save preset: {ex.Message}";
        }
    }

    [RelayCommand]
    private async Task OpenPresetLibraryAsync()
    {
        if (SelectedGame == null || RequestSavedPresetLibrary == null) return;
        var presets = _presetLibraryService.GetAllPresets();
        await RequestSavedPresetLibrary.Invoke(SelectedGame, presets);
    }

    [RelayCommand]
    private async Task SavePresetAsync(string presetName)
    {
        if (SelectedGame == null || string.IsNullOrEmpty(presetName)) return;

        var configPath = _configService.GetConfigPath(SelectedGame);
        if (configPath == null) return;

        var configDir = Path.GetDirectoryName(configPath);
        if (configDir == null) return;

        var success = await _presetService.SavePresetAsync(configDir, presetName, ConfigSettings.ToList());
        if (success)
        {
            StatusMessage = $"Saved preset: {presetName}";
            LoadPresets(SelectedGame);
        }
        else
        {
            StatusMessage = "Failed to save preset";
        }
    }

    [RelayCommand]
    private void DeletePreset()
    {
        if (SelectedGame == null || string.IsNullOrEmpty(SelectedPreset)) return;

        if (_presetLibraryService.DeletePreset(SelectedGame.Name, SelectedPreset))
        {
            StatusMessage = $"Deleted saved preset: {SelectedPreset}";
            LoadPresets(SelectedGame);
            return;
        }

        var configPath = _configService.GetConfigPath(SelectedGame);
        if (configPath == null) return;

        var configDir = Path.GetDirectoryName(configPath);
        if (configDir == null) return;

        var success = _presetService.DeletePreset(configDir, SelectedPreset);
        if (success)
        {
            StatusMessage = $"Deleted preset: {SelectedPreset}";
            LoadPresets(SelectedGame);
        }
        else
        {
            StatusMessage = "Cannot delete built-in preset";
        }
    }

    [RelayCommand]
    private void ShowFaq() => RequestShowFaq?.Invoke();

    [RelayCommand]
    private async Task SharePresetAsync()
    {
        if (SelectedGame == null || ConfigSettings.Count == 0) return;

        try
        {
            StatusMessage = "Sharing preset...";
            var code = await _presetSharingService.SharePresetAsync(ConfigSettings.ToList(), SelectedGame.Name);
            StatusMessage = $"Preset shared: {code}";

            if (ShowPresetShareCode != null)
                await ShowPresetShareCode.Invoke(code);
        }
        catch (Exception ex)
        {
            StatusMessage = $"Failed to share preset: {ex.Message}";
        }
    }

    [RelayCommand]
    private async Task ImportPresetAsync()
    {
        if (SelectedGame == null) return;

        var code = RequestPresetImportCode != null
            ? await RequestPresetImportCode.Invoke()
            : null;
        if (string.IsNullOrWhiteSpace(code)) return;

        try
        {
            StatusMessage = "Importing preset...";
            var imported = await _presetSharingService.ImportPresetAsync(code.Trim());

            var oldValues = SnapshotSettingValues();
            var appliedCount = 0;
            foreach (var kvp in imported)
            {
                var setting = ConfigSettings.FirstOrDefault(s => s.Key == kvp.Key);
                if (setting == null) continue;
                if (setting.Options != null && setting.Options.Length > 0 && !setting.Options.Contains(kvp.Value))
                    continue;

                setting.Value = kvp.Value;
                appliedCount++;
            }

            if (appliedCount > 0)
                HighlightChanges(oldValues);

            StatusMessage = appliedCount > 0
                ? $"Imported preset: {appliedCount} setting(s) applied"
                : "Imported preset had no matching settings for this game";
        }
        catch (Exception ex)
        {
            StatusMessage = $"Failed to import preset: {ex.Message}";
        }
    }

    /// <summary>
    /// Switches a game's mod source between Automatic (game-specific), UE4 Generic, and UE5 Generic.
    /// Mirrors Windows MainViewModel.ChangeModSource.
    /// </summary>
    [RelayCommand(CanExecute = nameof(CanChangeModSource))]
    private async Task ChangeModSourceAsync(Game? requestedGame = null)
    {
        var game = requestedGame ?? SelectedGame;
        if (game == null || !game.IsInstalled || IsLoading || RequestModSourceDialog == null) return;

        var isManualGeneric = GenericGameService.IsGeneric(game);
        var preferences = _userPreferencesService.Load();
        preferences.GenericModOverrides ??= new Dictionary<string, GenericModOverride>();
        preferences.GenericModOverrides.TryGetValue(game.Name, out var currentOverride);

        int? currentGenericEngine = isManualGeneric
            ? GenericGameService.GetConfiguredEngineVersion(game) ?? 5
            : currentOverride?.EngineVersion;

        var initialExecutable = currentOverride?.ExecutablePath;
        if (string.IsNullOrWhiteSpace(initialExecutable))
            initialExecutable = GenericGameService.ResolveExecutablePath(game) ?? game.Path;

        var choice = await RequestModSourceDialog.Invoke(game, currentGenericEngine, isManualGeneric, initialExecutable);
        if (choice == null) return;

        IsLoading = true;
        try
        {
            UnsupportedGameLayout? validatedLayout = null;
            GenericModOverride? newOverride = null;

            if (choice.EngineVersion.HasValue)
            {
                if (string.IsNullOrWhiteSpace(choice.ExecutablePath))
                    throw new InvalidOperationException("Select the game's executable or install folder before switching to a generic mod.");

                validatedLayout = await Task.Run(() => GenericGameService.Detect(choice.ExecutablePath));
                newOverride = new GenericModOverride
                {
                    EngineVersion = choice.EngineVersion.Value,
                    ExecutablePath = validatedLayout.ExecutablePath
                };
            }

            // Uninstall any tracked mod before switching sources (after validating target layout!).
            if (game.HasUltraPlus && _modService.IsModInstalled(game.Name))
            {
                StatusMessage = $"Removing previous mod for {game.DisplayName}...";
                var uninstalled = await _modService.UninstallModAsync(game, choice.DeleteUE4SS);
                if (!uninstalled)
                    throw new InvalidOperationException("Failed to remove the previous mod before switching sources.");
            }

            if (isManualGeneric)
            {
                if (validatedLayout == null || !choice.EngineVersion.HasValue)
                    throw new InvalidOperationException("Manual generic games require Unreal Engine 4 or 5.");

                GenericGames.Save(game, validatedLayout, choice.EngineVersion.Value);
            }
            else
            {
                SavePreferences(p =>
                {
                    p.GenericModOverrides ??= new Dictionary<string, GenericModOverride>();
                    if (newOverride == null)
                        p.GenericModOverrides.Remove(game.Name);
                    else
                        p.GenericModOverrides[game.Name] = newOverride;
                });
            }

            var targetKey = game.Name;
            IsLoading = false;
            await RefreshGamesAsync();

            var refreshed = AllGames.FirstOrDefault(g => g.Name == targetKey);
            if (refreshed == null)
            {
                StatusMessage = "Mod source updated, but the game could not be re-detected automatically.";
                return;
            }

            SelectedGame = refreshed;
            SelectedModVersion = null;

            // Install latest mod from the newly chosen source
            await InstallModAsync();
        }
        catch (Exception ex)
        {
            StatusMessage = $"Mod source change failed: {ex.Message}";
        }
        finally
        {
            IsLoading = false;
            ChangeModSourceCommand.NotifyCanExecuteChanged();
        }
    }

    private bool CanChangeModSource(Game? requestedGame = null)
    {
        var game = requestedGame ?? SelectedGame;
        return game != null && game.IsInstalled && !IsLoading;
    }

    /// <summary>
    /// Adds a game from an executable or installation folder (supports executable_directory
    /// games, standard supported games, and arbitrary UE4/UE5 unsupported games).
    /// </summary>
    [RelayCommand]
    private async Task AddManualGameAsync()
    {
        if (RequestManualGameLocation == null) return;
        try
        {
            var selection = await RequestManualGameLocation();
            if (string.IsNullOrEmpty(selection)) return;

            var database = _gameDatabaseService.LoadLocalDatabase();

            // Check supported games that declare executable_directory outside Binaries/Win*
            var customDirMatch = GenericGameService.TryFindExecutableDirectoryMatch(selection, database?.SupportedGames);
            if (customDirMatch.HasValue)
            {
                var (matchedKey, matchedConfig, installRoot) = customDirMatch.Value;
                var existingCustom = AllGames.FirstOrDefault(g => g.IsInstalled && g.Name == matchedKey);
                if (existingCustom != null)
                {
                    SelectedGame = existingCustom;
                    StatusMessage = "This game is already in your list.";
                    return;
                }

                _manualOverrideService.SaveOverride(matchedKey, installRoot);
                await RefreshGamesAsync();
                SelectedGame = AllGames.FirstOrDefault(game => game.Name == matchedKey);
                StatusMessage = $"Added {matchedConfig.FullName ?? matchedConfig.GameName ?? matchedKey}";
                return;
            }

            var layout = await Task.Run(() => GenericGameService.Detect(selection));
            var existing = AllGames.FirstOrDefault(game => game.IsInstalled &&
                (game.Path == layout.ProjectPath ||
                 Path.GetFullPath(Path.Combine(game.Path, game.Config?.ue_game_path ?? "")) == layout.ProjectPath));
            if (existing != null)
            {
                SelectedGame = existing;
                StatusMessage = "This game is already in your list.";
                return;
            }

            var match = database?.SupportedGames == null ? null : GenericGameService.FindSupported(layout, database.SupportedGames);
            string key;
            if (match.HasValue)
            {
                var config = match.Value.Value;
                var root = GameExecutableResolver.InferInstallRootFromExecutable(
                    new GameExecutableSearchOptions
                    {
                        ExplicitExecutablePath = layout.ExecutablePath,
                        ConfiguredExecutablePath = config.exe_path ?? string.Empty,
                        UnrealProjectPath = config.ue_game_path ?? string.Empty
                    });
                key = match.Value.Key;
                _manualOverrideService.SaveOverride(key, root);
            }
            else
            {
                if (RequestGenericEngine == null) return;
                var engine = await RequestGenericEngine(layout.DisplayName);
                if (!engine.HasValue) return;
                var game = GenericGameService.Create(layout, engine.Value);
                GenericGames.Save(game, layout, engine.Value);
                key = game.Name;
            }

            await RefreshGamesAsync();
            SelectedGame = AllGames.FirstOrDefault(game => game.Name == key);
            StatusMessage = $"Added {layout.DisplayName}";
        }
        catch (Exception ex) { StatusMessage = $"Unable to add game: {ex.Message}"; }
    }

    [RelayCommand]
    private async Task SelectGamePathAsync(Game? game)
    {
        if (game == null) return;

        StatusMessage = $"Select install folder for {game.DisplayName}...";

        var selectedPath = RequestFolderPicker != null
            ? await RequestFolderPicker.Invoke()
            : null;

        if (string.IsNullOrEmpty(selectedPath))
        {
            StatusMessage = "Folder selection cancelled";
            return;
        }

        if (!Directory.Exists(selectedPath))
        {
            StatusMessage = "Selected folder does not exist";
            return;
        }

        if (GenericGameService.IsGeneric(game))
        {
            try
            {
                var layout = await Task.Run(() => GenericGameService.Detect(selectedPath));
                var engine = GenericGameService.GetConfiguredEngineVersion(game) ?? 5;
                GenericGames.Save(game, layout, engine);
                await RefreshGamesAsync();
                SelectedGame = AllGames.FirstOrDefault(candidate => candidate.Name == game.Name);
            }
            catch (Exception ex) { StatusMessage = $"Unable to change game folder: {ex.Message}"; }
            return;
        }

        _manualOverrideService.SaveOverride(game.Name, selectedPath);
        StatusMessage = $"Set manual path for {game.DisplayName}";
        await RefreshGamesAsync();
    }

    [RelayCommand]
    private async Task RemoveOverrideAsync(Game? game)
    {
        if (game == null || !game.HasManualOverride) return;

        if (GenericGameService.IsGeneric(game))
        {
            try { GenericGames.Remove(game.Name); }
            catch (Exception ex) { StatusMessage = $"Unable to remove game: {ex.Message}"; return; }
            if (SelectedGame == game) SelectedGame = null;
        }
        else
        {
            _manualOverrideService.RemoveOverride(game.Name);
        }

        StatusMessage = $"Removed manual override for {game.DisplayName}";
        await RefreshGamesAsync();
    }

    private async void LoadModVersionsAsync(Game game)
    {
        AvailableModVersions.Clear();

        if (!game.IsInstalled || string.IsNullOrEmpty(game.Name))
            return;

        try
        {
            var versions = await _modVersionService.GetLast5VersionsAsync(
                game.Name,
                game.Platform,
                game.Config?.mod_filename_prefixes?.FirstOrDefault());

            DispatchToUi(() =>
            {
                if (SelectedGame != game) return;
                AvailableModVersions.Clear();
                foreach (var version in versions)
                {
                    AvailableModVersions.Add(version);
                }
                game.AvailableVersion = versions.FirstOrDefault()?.Version;
            });
        }
        catch (Exception ex)
        {
            Console.WriteLine($"Failed to load mod versions: {ex.Message}");
        }
    }

    private void UpdateInstalledModVersion(Game game)
    {
        if (!game.IsInstalled)
        {
            InstalledModVersion = null;
            return;
        }

        var version = _modService.GetInstalledVersion(game);
        InstalledModVersion = version;
        game.InstalledVersion = version;
    }

    [RelayCommand(CanExecute = nameof(CanInstallMod))]
    private async Task InstallModAsync()
    {
        if (SelectedGame == null || !SelectedGame.IsInstalled)
        {
            StatusMessage = "No installed game selected";
            return;
        }

        if (SelectedGame.HasModSourceError)
        {
            StatusMessage = SelectedGame.ModSourceError!;
            return;
        }

        IsLoading = true;

        try
        {
            bool success;
            var (progress, cancellationToken) = StartTransfer();
            var skipUe4ss = SkipUE4SS && !SelectedGame.IsRootOnlyMod;

            if (SelectedModVersion != null)
            {
                StatusMessage = $"Installing v{SelectedModVersion.Version} for {SelectedGame.DisplayName}...";
                success = await _modService.InstallModVersionAsync(SelectedGame, SelectedModVersion, progress, cancellationToken, skipUe4ss);
            }
            else if (AvailableModVersions.Count > 0)
            {
                var latestVersion = AvailableModVersions.First();
                StatusMessage = $"Installing v{latestVersion.Version} for {SelectedGame.DisplayName}...";
                success = await _modService.InstallModVersionAsync(SelectedGame, latestVersion, progress, cancellationToken, skipUe4ss);
            }
            else
            {
                StatusMessage = $"Installing mod for {SelectedGame.DisplayName}...";
                success = await _modService.InstallFromS3Async(SelectedGame, progress, cancellationToken, skipUe4ss);
            }

            if (success)
            {
                SelectedGame.HasUltraPlus = true;
                UpdateInstalledModVersion(SelectedGame);
                LoadGameConfig(SelectedGame);
                LoadPresets(SelectedGame);

                StatusMessage = $"Successfully installed mod for {SelectedGame.DisplayName}" +
                    (string.IsNullOrEmpty(_modService.LastInstallWarning) ? "" : ". Warning: " + _modService.LastInstallWarning);
                if (!skipUe4ss)
                    _ = UpdateUE4SSInBackgroundAsync(SelectedGame, _modService.LastInstallWarning);
            }
            else
            {
                StatusMessage = WasTransferCancelled
                    ? $"Cancelled installing mod for {SelectedGame.DisplayName}"
                    : !string.IsNullOrWhiteSpace(_modService.LastInstallError)
                        ? $"Install failed: {_modService.LastInstallError}"
                        : $"Failed to install mod for {SelectedGame.DisplayName}";
            }
        }
        catch (Exception ex)
        {
            StatusMessage = $"Install error: {ex.Message}";
        }
        finally
        {
            EndTransfer();
            IsLoading = false;
            InstallModCommand.NotifyCanExecuteChanged();
            InstallFromFileCommand.NotifyCanExecuteChanged();
            UninstallModCommand.NotifyCanExecuteChanged();
            ChangeModSourceCommand.NotifyCanExecuteChanged();
        }
    }

    [RelayCommand(CanExecute = nameof(CanInstallMod))]
    private async Task InstallFromFileAsync()
    {
        if (SelectedGame == null || !SelectedGame.IsInstalled)
        {
            StatusMessage = "No installed game selected";
            return;
        }

        if (SelectedGame.HasModSourceError)
        {
            StatusMessage = SelectedGame.ModSourceError!;
            return;
        }

        var selectedPath = RequestArchiveFilePicker != null
            ? await RequestArchiveFilePicker.Invoke()
            : null;

        if (string.IsNullOrEmpty(selectedPath))
        {
            StatusMessage = "File selection cancelled";
            return;
        }

        IsLoading = true;
        StatusMessage = $"Installing mod from file for {SelectedGame.DisplayName}...";

        try
        {
            var (progress, cancellationToken) = StartTransfer();
            var skipUe4ss = SkipUE4SS && !SelectedGame.IsRootOnlyMod;
            var success = await _modService.InstallFromFileAsync(SelectedGame, selectedPath, progress, cancellationToken, skipUe4ss);

            if (success)
            {
                SelectedGame.HasUltraPlus = true;
                UpdateInstalledModVersion(SelectedGame);
                LoadGameConfig(SelectedGame);
                LoadPresets(SelectedGame);

                StatusMessage = $"Successfully installed mod for {SelectedGame.DisplayName}" +
                    (string.IsNullOrEmpty(_modService.LastInstallWarning) ? "" : ". Warning: " + _modService.LastInstallWarning);
                if (!skipUe4ss)
                    _ = UpdateUE4SSInBackgroundAsync(SelectedGame, _modService.LastInstallWarning);
            }
            else
            {
                StatusMessage = WasTransferCancelled
                    ? $"Cancelled installing mod for {SelectedGame.DisplayName}"
                    : !string.IsNullOrWhiteSpace(_modService.LastInstallError)
                        ? $"Install failed: {_modService.LastInstallError}"
                        : $"Failed to install mod for {SelectedGame.DisplayName}";
            }
        }
        catch (Exception ex)
        {
            StatusMessage = $"Install error: {ex.Message}";
        }
        finally
        {
            EndTransfer();
            IsLoading = false;
            InstallModCommand.NotifyCanExecuteChanged();
            InstallFromFileCommand.NotifyCanExecuteChanged();
            UninstallModCommand.NotifyCanExecuteChanged();
            ChangeModSourceCommand.NotifyCanExecuteChanged();
        }
    }

    private async Task UpdateUE4SSInBackgroundAsync(Game game, string? installWarning)
    {
        try
        {
            var result = await _ue4ssUpdateService.UpdateGameAsync(game);
            if (result.Success)
            {
                DispatchToUi(() =>
                {
                    StatusMessage = $"Successfully installed mod for {game.DisplayName} (UE4SS updated)" +
                        (string.IsNullOrEmpty(installWarning) ? "" : ". Warning: " + installWarning);
                });
            }
        }
        catch
        {
            // Best-effort background update; failures are silent by design.
        }
    }

    private bool CanInstallMod() => SelectedGame != null && SelectedGame.IsInstalled && !IsLoading;

    [RelayCommand(CanExecute = nameof(CanUninstallMod))]
    private async Task UninstallModAsync()
    {
        if (SelectedGame == null)
        {
            StatusMessage = "No game selected";
            return;
        }

        var deleteUe4ss = true;
        if (RequestUninstallChoice != null)
        {
            var choice = await RequestUninstallChoice.Invoke(SelectedGame);
            if (choice == UninstallChoice.Cancel) return;
            deleteUe4ss = choice == UninstallChoice.AllWithUe4ss;
        }

        IsLoading = true;
        StatusMessage = $"Uninstalling mod from {SelectedGame.DisplayName}...";

        try
        {
            var success = await _modService.UninstallModAsync(SelectedGame, deleteUe4ss);

            if (success)
            {
                SelectedGame.HasUltraPlus = false;
                SelectedGame.InstalledVersion = null;
                InstalledModVersion = null;
                ConfigSettings.Clear();
                ConfigCategories.Clear();
                LoadPresets(SelectedGame);
                OnPropertyChanged(nameof(HasNewSettings));

                StatusMessage = deleteUe4ss
                    ? $"Successfully uninstalled mod from {SelectedGame.DisplayName}"
                    : $"Successfully uninstalled Ultra+ from {SelectedGame.DisplayName} (kept UE4SS)";
            }
            else
            {
                StatusMessage = $"Failed to uninstall mod from {SelectedGame.DisplayName}";
            }
        }
        catch (Exception ex)
        {
            StatusMessage = $"Uninstall error: {ex.Message}";
        }
        finally
        {
            IsLoading = false;
            InstallModCommand.NotifyCanExecuteChanged();
            InstallFromFileCommand.NotifyCanExecuteChanged();
            UninstallModCommand.NotifyCanExecuteChanged();
            ChangeModSourceCommand.NotifyCanExecuteChanged();
        }
    }

    private bool CanUninstallMod() => SelectedGame != null && SelectedGame.HasUltraPlus && !IsLoading;

    [RelayCommand]
    private void RefreshConfig()
    {
        if (SelectedGame == null) return;

        _autoSaveService.CancelPendingSave();
        IsAutoSaving = false;

        var previousHasUltraPlus = SelectedGame.HasUltraPlus;
        var currentHasUltraPlus = CheckModInstallationStatus(SelectedGame);

        if (previousHasUltraPlus != currentHasUltraPlus)
        {
            SelectedGame.HasUltraPlus = currentHasUltraPlus;
            UpdateInstalledModVersion(SelectedGame);

            InstallModCommand.NotifyCanExecuteChanged();
            InstallFromFileCommand.NotifyCanExecuteChanged();
            UninstallModCommand.NotifyCanExecuteChanged();
        }

        var configPath = _configService.GetConfigPath(SelectedGame);

        if (string.IsNullOrEmpty(configPath) || !File.Exists(configPath))
        {
            UnsubscribeFromSettingChanges();
            ConfigSettings.Clear();
            ConfigCategories.Clear();
            LoadPresets(SelectedGame);
            OnPropertyChanged(nameof(HasNewSettings));

            if (previousHasUltraPlus && !currentHasUltraPlus)
            {
                StatusMessage = $"Mod was uninstalled externally for {SelectedGame.DisplayName}";
            }

            return;
        }

        ReloadConfigFromDisk(configPath);
        LoadPresets(SelectedGame);
        UpdateInstalledModVersion(SelectedGame);
    }

    private void ReloadConfigFromDisk(string configPath)
    {
        try
        {
            var freshSettings = _configService.LoadConfig(configPath);
            UnsubscribeFromSettingChanges();

            var highlightDuration = SettingHighlightDurationSeconds;
            var structureChanged = false;

            foreach (var freshSetting in freshSettings)
            {
                var existingSetting = ConfigSettings.FirstOrDefault(s => s.Key == freshSetting.Key);
                if (existingSetting != null)
                {
                    if (existingSetting.Value != freshSetting.Value)
                        existingSetting.Value = freshSetting.Value;
                }
                else
                {
                    if (HideDescriptions)
                        freshSetting.Description = null;
                    freshSetting.UseFriendlyName = UseFriendlySettingNames;
                    freshSetting.ShowDefault = ShowDefaults;
                    freshSetting.ConfigureHighlighting(highlightDuration);
                    ConfigSettings.Add(freshSetting);
                    structureChanged = true;
                }
            }

            var keysToRemove = ConfigSettings
                .Where(s => !freshSettings.Any(f => f.Key == s.Key))
                .ToList();

            foreach (var setting in keysToRemove)
            {
                ConfigSettings.Remove(setting);
                structureChanged = true;
            }

            if (structureChanged && SelectedGame != null)
            {
                ObserveKnownSettings(SelectedGame);
                RebuildConfigCategories();
            }

            SubscribeToSettingChanges();
        }
        catch (Exception ex)
        {
            StatusMessage = $"Failed to reload config: {ex.Message}";
            Console.WriteLine($"ReloadConfigFromDisk error: {ex.Message}");
        }
    }

    private bool CheckModInstallationStatus(Game game)
    {
        if (game == null || string.IsNullOrEmpty(game.Path))
            return false;

        var configPath = _configService.GetConfigPath(game);
        if (!string.IsNullOrEmpty(configPath) && File.Exists(configPath))
            return true;

        if (_modService.IsModInstalled(game.Name))
            return true;

        return false;
    }

    public void OnWindowActivated() => RefreshConfig();
}
