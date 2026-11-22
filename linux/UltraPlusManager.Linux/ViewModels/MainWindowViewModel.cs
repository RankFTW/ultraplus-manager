using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Linq;
using System.Threading.Tasks;
using System.Windows.Input;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using UltraPlusManager.Linux.Models;
using UltraPlusManager.Linux.Services;
using UltraPlusModManager.Services;

namespace UltraPlusManager.Linux.ViewModels;

/// <summary>
/// Main view model for the application.
/// Manages game list, configuration settings, and presets.
/// </summary>
public partial class MainWindowViewModel : ViewModelBase
{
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
    private ObservableCollection<GameAddon> _addons = new();

    [ObservableProperty]
    private ObservableCollection<ConfigCategoryGroup> _configCategories = new();

    [ObservableProperty]
    private bool _hideDescriptions;

    [ObservableProperty]
    private double _fontSize = 13;

    [ObservableProperty]
    private bool _overlayHotkeyEnabled;

    [ObservableProperty]
    private bool _isUpdatingUE4SS;

    [ObservableProperty]
    private double _ue4ssUpdateProgress;

    [ObservableProperty]
    private string _ue4ssUpdateStatus = string.Empty;

    private const string DefaultTransferStatus = "Processing...";
    private int _transferGeneration;
    private System.Threading.CancellationTokenSource? _transferCancellation;

    /// <summary>Download/extraction percentage shown by the loading indicators.</summary>
    [ObservableProperty]
    private double _transferPercent;

    /// <summary>False until a download or extraction with a known size reports progress.</summary>
    [ObservableProperty]
    private bool _isTransferDeterminate;

    [ObservableProperty]
    private string _transferStatus = DefaultTransferStatus;

    /// <summary>
    /// True while a download or extraction can still be cancelled (and rolled back). Withdrawn
    /// once extraction completes, since the remaining install steps are quick.
    /// </summary>
    [ObservableProperty]
    private bool _canCancelTransfer;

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
    public string BuildDate =>
        System.IO.File.GetLastWriteTime(System.Reflection.Assembly.GetExecutingAssembly().Location).ToString("yyyy-MM-dd");
    
    /// <summary>
    /// Event raised when a folder picker dialog should be shown.
    /// The view subscribes to this to show the native dialog.
    /// </summary>
    public event Func<Task<string?>>? RequestFolderPicker;
    public event Func<Task<string?>>? RequestManualGameLocation;
    public event Func<string, Task<int?>>? RequestGenericEngine;

    private GenericGameService GenericGames => new(new PathService());

    /// <summary>
    /// Event raised when a file picker dialog should be shown for mod archives (ZIP or 7z).
    /// The view subscribes to this to show the native dialog.
    /// </summary>
    public event Func<Task<string?>>? RequestArchiveFilePicker;

    /// <summary>
    /// Event raised once a preset has been shared, so the view can display the code
    /// to the user (e.g. in a dialog with a copy-to-clipboard button).
    /// </summary>
    public event Func<string, Task>? ShowPresetShareCode;

    /// <summary>
    /// Event raised to prompt the user for a preset share code to import.
    /// The view subscribes to this to show an input dialog; returns null if cancelled.
    /// </summary>
    public event Func<Task<string?>>? RequestPresetImportCode;

    /// <summary>
    /// Event raised to show the FAQ dialog. The view subscribes to this to show the window.
    /// </summary>
    public event Action? RequestShowFaq;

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
        IProtonDbService protonDbService)
    {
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

        // Subscribe to thumbnail updates
        _thumbnailService.ThumbnailsUpdated += OnThumbnailsUpdated;

        // Subscribe to auto-save events
        _autoSaveService.SaveCompleted += OnAutoSaveCompleted;
        _autoSaveService.SaveFailed += OnAutoSaveFailed;

        var preferences = _userPreferencesService.Load();
        _hideDescriptions = preferences.HideDescriptions;
        _fontSize = preferences.FontSize > 0 ? preferences.FontSize : 13;
        _overlayHotkeyEnabled = preferences.OverlayHotkeyEnabled;
    }

    /// <summary>
    /// Parameterless constructor for design-time support.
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
    
    private void OnAutoSaveCompleted(object? sender, AutoSaveEventArgs e)
    {
        Avalonia.Threading.Dispatcher.UIThread.Post(() =>
        {
            IsAutoSaving = false;
            StatusMessage = "Configuration saved";
        });
    }
    
    private void OnAutoSaveFailed(object? sender, AutoSaveEventArgs e)
    {
        Avalonia.Threading.Dispatcher.UIThread.Post(() =>
        {
            IsAutoSaving = false;
            StatusMessage = $"Auto-save failed: {e.Error?.Message ?? "Unknown error"}";
        });
    }
    
    private void OnThumbnailsUpdated()
    {
        // Refresh thumbnail paths for all games
        Avalonia.Threading.Dispatcher.UIThread.Post(() =>
        {
            foreach (var game in AllGames)
            {
                game.ThumbnailPath = _thumbnailService.GetThumbnailPath(game.Name);
            }
        });
    }

    partial void OnSearchTextChanged(string value)
    {
        FilterGames();
    }

    partial void OnHideDescriptionsChanged(bool value)
    {
        SavePreferences();
        // Descriptions are stripped from settings at load time (see LoadGameConfig), so
        // applying the new preference just needs a reload rather than any live re-binding.
        if (SelectedGame != null)
            LoadGameConfig(SelectedGame);
    }

    partial void OnFontSizeChanged(double value) => SavePreferences();

    partial void OnOverlayHotkeyEnabledChanged(bool value) => SavePreferences();

    private void SavePreferences()
    {
        _userPreferencesService.Save(new UserPreferences
        {
            HideDescriptions = HideDescriptions,
            FontSize = FontSize,
            OverlayHotkeyEnabled = OverlayHotkeyEnabled
        });
    }

    /// <summary>
    /// Wipes the entire Data folder (manual game overrides, install/addon registries,
    /// preferences, cached gamedata.json, thumbnails) and recreates it empty. Destructive -
    /// matches the Windows app's ClearCache, which really does clear everything despite its
    /// "manual games and preferences" description.
    /// </summary>
    [RelayCommand]
    private void ClearCache()
    {
        try
        {
            var dataPath = new PathService().GetDataPath();
            if (System.IO.Directory.Exists(dataPath))
            {
                System.IO.Directory.Delete(dataPath, recursive: true);
                System.IO.Directory.CreateDirectory(dataPath);
            }
            StatusMessage = "All cached data has been cleared. Restart the app to fully re-detect games.";
        }
        catch (Exception ex)
        {
            StatusMessage = $"Failed to clear cache: {ex.Message}";
        }
    }

    /// <summary>
    /// Updates UE4SS.dll to the latest experimental build for every installed game with
    /// UltraPlus installed via UE4SS (games with a resolvable UE4SS config path).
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

    partial void OnSelectedGameChanged(Game? value)
    {
        // Cancel any pending auto-save when game changes
        _autoSaveService.CancelPendingSave();
        IsAutoSaving = false;
        
        if (value != null)
        {
            LoadGameConfig(value);
            LoadPresets(value);
            LoadModVersionsAsync(value);
            UpdateInstalledModVersion(value);
            _ = LoadAddonsAsync(value);
        }
        else
        {
            // Unsubscribe from settings before clearing
            UnsubscribeFromSettingChanges();
            ConfigSettings.Clear();
            ConfigCategories.Clear();
            AvailablePresets.Clear();
            AvailableModVersions.Clear();
            Addons.Clear();
            SelectedPreset = null;
            InstalledModVersion = null;
        }
        ApplyPresetCommand.NotifyCanExecuteChanged();
        InstallModCommand.NotifyCanExecuteChanged();
        InstallFromFileCommand.NotifyCanExecuteChanged();
        UninstallModCommand.NotifyCanExecuteChanged();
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

    /// <summary>
    /// Loads configuration for the selected game.
    /// </summary>
    private void LoadGameConfig(Game game)
    {
        // Unsubscribe from existing settings before clearing
        UnsubscribeFromSettingChanges();
        
        ConfigSettings.Clear();

        var configPath = _configService.GetConfigPath(game);
        if (configPath == null) return;

        var settings = _configService.LoadConfig(configPath);
        foreach (var setting in settings)
        {
            if (HideDescriptions)
                setting.Description = null;
            ConfigSettings.Add(setting);
        }

        // Subscribe to changes on all settings for auto-save
        SubscribeToSettingChanges();

        RebuildConfigCategories();
    }

    private static readonly string[] DefaultExpandedCategories = { "System", "U+ Custom" };

    /// <summary>
    /// Groups the currently loaded ConfigSettings into display categories, expanding
    /// the most commonly-used ones by default.
    /// </summary>
    private void RebuildConfigCategories()
    {
        ConfigCategories.Clear();
        foreach (var group in _configCategoryService.CategorizeSettings(ConfigSettings))
        {
            group.IsExpanded = DefaultExpandedCategories.Contains(group.Name);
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
        if (!System.IO.File.Exists(defaultPath))
        {
            StatusMessage = "No default configuration found to restore";
            return;
        }

        try
        {
            System.IO.File.Copy(defaultPath, configPath, overwrite: true);
            LoadGameConfig(SelectedGame);
            StatusMessage = "Configuration reset to defaults";
        }
        catch (Exception ex)
        {
            StatusMessage = $"Failed to reset configuration: {ex.Message}";
        }
    }
    
    // Display/apply order for the built-in quality presets. Shared by the wizard.
    private static readonly string[] QualityPresetOrder =
    {
        "low", "low_raytracing", "medium", "medium_raytracing", "high", "high_raytracing",
        "veryhigh", "veryhigh_raytracing", "epic", "epic_raytracing"
    };

    /// <summary>
    /// Returns the presets the configuration wizard can offer for the selected game:
    /// whether a recommended baseline exists, the ordered list of built-in quality presets,
    /// and every remaining preset that can optionally be applied after quality.
    /// </summary>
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

    /// <summary>
    /// Returns staged clones of the live settings in the given display category (e.g.
    /// "U+ Custom" or "Postprocessing"), in display order. Editing the clones does not affect
    /// the live config until the changed values are applied via
    /// <see cref="ApplyWizardConfiguration"/>.
    ///
    /// Sourced from ConfigCategories (the groups CategorizeSettings actually built for the
    /// config panel) rather than filtering ConfigSettings by ConfigSetting.Category directly:
    /// that raw field comes from whatever taxonomy the game's parser_friendly_settings.ini
    /// happens to use, which doesn't reliably match ui_categories.json's display category
    /// names - CategorizeSettings already did the real key-by-key matching against
    /// ui_categories.json, so reusing its output is what keeps the wizard's tabs consistent
    /// with what the config panel actually shows.
    /// </summary>
    public List<ConfigSetting> GetWizardCategorySettings(string category)
    {
        if (string.IsNullOrEmpty(category))
            return new List<ConfigSetting>();

        var group = ConfigCategories.FirstOrDefault(g => string.Equals(g.Name, category, StringComparison.OrdinalIgnoreCase));
        return group?.Settings.Select(s => s.Clone()).ToList() ?? new List<ConfigSetting>();
    }

    /// <summary>
    /// Returns true when the selected game's config exposes a setting with the given key.
    /// </summary>
    public bool HasSetting(string key)
    {
        if (string.IsNullOrEmpty(key))
            return false;

        return ConfigSettings.Any(s => string.Equals(s.Key, key, StringComparison.OrdinalIgnoreCase));
    }

    /// <summary>
    /// Finds the FAQ entry whose question contains the given text (case-insensitive), or null.
    /// </summary>
    public FaqEntry? FindFaqEntry(string questionContains)
    {
        if (string.IsNullOrEmpty(questionContains))
            return null;

        return _faqService.GetEntries()
            .FirstOrDefault(f => f.Question.Contains(questionContains, StringComparison.OrdinalIgnoreCase));
    }

    /// <summary>
    /// Returns true when the selected game has a saved default config file that the wizard
    /// (or the Reset to Defaults button) can restore.
    /// </summary>
    public bool CanResetToDefaults()
    {
        if (SelectedGame?.HasUltraPlus != true) return false;
        var configPath = _configService.GetConfigPath(SelectedGame);
        if (configPath == null) return false;

        var defaultPath = configPath.Replace(".ini", ".default");
        return System.IO.File.Exists(defaultPath);
    }

    private string? GetSelectedGameConfigDir()
    {
        if (SelectedGame == null) return null;
        var configPath = _configService.GetConfigPath(SelectedGame);
        return string.IsNullOrEmpty(configPath) ? null : System.IO.Path.GetDirectoryName(configPath);
    }

    /// <summary>
    /// Applies the configuration wizard's selections: when requested, resets to saved defaults
    /// first, then the chosen presets (defaults, then quality, then any additional presets), and
    /// finally any individual setting overrides the user changed in the wizard tabs - so overrides
    /// always take precedence over whatever the presets set. Saves once at the end.
    /// </summary>
    public void ApplyWizardConfiguration(bool resetFirst, IReadOnlyList<string> presetNames, IReadOnlyDictionary<string, string> overrides)
    {
        if (SelectedGame?.HasUltraPlus != true) return;

        var configPath = _configService.GetConfigPath(SelectedGame);
        if (configPath == null) return;

        var hasPresets = presetNames != null && presetNames.Count > 0;
        var hasOverrides = overrides != null && overrides.Count > 0;
        if (!resetFirst && !hasPresets && !hasOverrides) return;

        // Reset first: this rewrites the config file and reloads ConfigSettings, so it has to
        // run before the preset/override block below, which operates on the reloaded collection.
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

            // Overrides are applied after presets so the user's individual tweaks take precedence.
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
        }
        finally
        {
            SubscribeToSettingChanges();
        }
    }

    /// <summary>
    /// Subscribes to PropertyChanged on each ConfigSetting for auto-save.
    /// </summary>
    private void SubscribeToSettingChanges()
    {
        foreach (var setting in ConfigSettings)
        {
            setting.PropertyChanged += OnSettingPropertyChanged;
        }
    }
    
    /// <summary>
    /// Unsubscribes from PropertyChanged on all ConfigSettings.
    /// </summary>
    private void UnsubscribeFromSettingChanges()
    {
        foreach (var setting in ConfigSettings)
        {
            setting.PropertyChanged -= OnSettingPropertyChanged;
        }
    }
    
    /// <summary>
    /// Handles PropertyChanged events from ConfigSettings to trigger auto-save.
    /// </summary>
    private void OnSettingPropertyChanged(object? sender, PropertyChangedEventArgs e)
    {
        // Only trigger auto-save when the Value property changes
        if (e.PropertyName != nameof(ConfigSetting.Value))
            return;
            
        if (SelectedGame == null)
            return;
            
        var configPath = _configService.GetConfigPath(SelectedGame);
        if (string.IsNullOrEmpty(configPath))
            return;
            
        // Schedule auto-save with debounce
        IsAutoSaving = true;
        _autoSaveService.ScheduleSave(configPath, ConfigSettings.ToList());
    }

    /// <summary>
    /// Loads available presets for the selected game.
    /// </summary>
    private void LoadPresets(Game game)
    {
        AvailablePresets.Clear();
        SelectedPreset = null;

        var configPath = _configService.GetConfigPath(game);
        if (configPath == null) return;

        var configDir = System.IO.Path.GetDirectoryName(configPath);
        if (configDir == null) return;

        var presets = _presetService.GetAvailablePresets(configDir);
        foreach (var preset in presets)
        {
            AvailablePresets.Add(preset);
        }
    }

    /// <summary>
    /// Loads the selected game's configured addons, enriched with install/version state.
    /// </summary>
    private async Task LoadAddonsAsync(Game game)
    {
        var addons = await _addonService.GetAddonsAsync(game);
        if (SelectedGame != game) return; // selection changed while awaiting

        Addons.Clear();
        foreach (var addon in addons)
        {
            Addons.Add(addon);
        }
    }

    /// <summary>
    /// Installs the latest version of an addon for the selected game.
    /// </summary>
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

    /// <summary>
    /// Resets the loading indicators and returns a reporter that drives them plus the token the
    /// Cancel button trips. Reports belonging to an earlier transfer are dropped, since Progress
    /// posts them asynchronously.
    /// </summary>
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

    /// <summary>Cancels the running download or extraction; the service rolls the install back.</summary>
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

    /// <summary>
    /// Uninstalls an addon from the selected game.
    /// </summary>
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
    /// Refreshes the game list from database and detects installed games.
    /// </summary>
    [RelayCommand]
    private async Task RefreshGamesAsync()
    {
        IsLoading = true;
        StatusMessage = "Refreshing games...";

        try
        {
            await Task.Run(async () =>
            {
                var gameData = _gameDatabaseService.LoadLocalDatabase() ?? new GameData();
                gameData.SupportedGames ??= new();

                // Detect installed games on background thread. Steam runs first since it's
                // the primary/most common source; Lutris and Heroic only fill in games Steam
                // didn't already find (see FillInInstalledGames), so a game installed through
                // more than one source consistently resolves to the same one.
                var allGames = _steamDetectionService.DetectInstalledGames(gameData);
                _lutrisDetectionService.FillInInstalledGames(allGames, gameData);
                _heroicDetectionService.FillInInstalledGames(allGames, gameData);
                string? genericError = null;
                try
                {
                    foreach (var generic in GenericGames.LoadGames())
                    {
                        if (!allGames.Any(game => game.IsInstalled &&
                            System.IO.Path.GetFullPath(System.IO.Path.Combine(game.Path, game.Config?.ue_game_path ?? "")) == generic.Path))
                            allGames.Add(generic);
                    }
                }
                catch (Exception ex) { genericError = $" Could not load manual games: {ex.Message}"; }
                var installedCount = allGames.Count(g => g.IsInstalled);
                
                // Set thumbnail paths for all games
                foreach (var game in allGames)
                {
                    game.ThumbnailPath = _thumbnailService.GetThumbnailPath(game.Name);
                }

                // Update UI on main thread. Awaited (InvokeAsync, not Post) so the outer
                // Task.Run doesn't return until InstalledGames/AllGames are actually
                // populated - the thumbnail sync and ProtonDB fetch kicked off right after
                // this read those collections from a background thread, and Post alone
                // would let them race ahead of the population and see empty collections.
                await Avalonia.Threading.Dispatcher.UIThread.InvokeAsync(() =>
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

                    StatusMessage = $"Found {installedCount} installed games ({allGames.Count} total){genericError}";
                });
            });

            // Sync missing thumbnails in background (don't block UI)
            _ = Task.Run(async () =>
            {
                try
                {
                    await _thumbnailService.SyncMissingThumbnailsAsync(AllGames);
                }
                catch (Exception ex)
                {
                    Console.WriteLine($"Thumbnail sync error: {ex.Message}");
                }
            });

            // Fetch ProtonDB ratings for installed games in the background (don't block UI).
            // Each Game raises PropertyChanged as its rating arrives, so the badge in
            // MainWindow.axaml appears incrementally rather than all at once.
            _ = Task.Run(async () =>
            {
                try
                {
                    await LoadProtonDbRatingsAsync();
                }
                catch (Exception ex)
                {
                    Console.WriteLine($"ProtonDB rating fetch error: {ex.Message}");
                }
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

    /// <summary>
    /// Fetches ProtonDB compatibility ratings for every installed game that has a
    /// resolved Steam AppID and doesn't already have a rating loaded. Sequential rather
    /// than parallel since ProtonDbService caches by AppID and this only needs to run
    /// once per game per session - there's no latency benefit worth hammering ProtonDB for.
    /// </summary>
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

            Avalonia.Threading.Dispatcher.UIThread.Post(() => game.ProtonDbTier = tier);
        }
    }

    /// <summary>
    /// Opens a game's ProtonDB page in the default browser, for compatibility reports
    /// and tips on running it under Proton.
    /// </summary>
    [RelayCommand]
    private void OpenProtonDb(Game? game)
    {
        if (string.IsNullOrEmpty(game?.SteamAppId))
            return;

        var url = _protonDbService.GetProtonDbUrl(game.SteamAppId);
        try
        {
            System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo
            {
                FileName = url,
                UseShellExecute = true
            });
        }
        catch (Exception ex)
        {
            Console.WriteLine($"Failed to open ProtonDB URL: {ex.Message}");
        }
    }

    /// <summary>
    /// Syncs the game database from CloudFront.
    /// </summary>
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
                // Sync failed, try local data
                StatusMessage = "Cloud sync failed, using local data...";
                await RefreshGamesAsync();
            }
        }
        catch (Exception ex)
        {
            StatusMessage = $"Sync error: {ex.Message}";
            // Try to load local data anyway
            await RefreshGamesAsync();
        }
        finally
        {
            IsLoading = false;
        }
    }

    /// <summary>
    /// Saves current configuration settings.
    /// </summary>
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

    /// <summary>
    /// Applies the selected preset.
    /// </summary>
    [RelayCommand(CanExecute = nameof(CanApplyPreset))]
    private void ApplyPreset()
    {
        Console.WriteLine($"ApplyPreset called. SelectedGame: {SelectedGame?.DisplayName}, SelectedPreset: {SelectedPreset}");
        
        if (SelectedGame == null || string.IsNullOrEmpty(SelectedPreset)) 
        {
            StatusMessage = "No preset selected";
            return;
        }

        var configPath = _configService.GetConfigPath(SelectedGame);
        if (configPath == null) 
        {
            StatusMessage = "No config path found";
            return;
        }

        var configDir = System.IO.Path.GetDirectoryName(configPath);
        if (configDir == null) return;

        Console.WriteLine($"Applying preset '{SelectedPreset}' from {configDir}");
        
        // Get preset values
        var presetPath = System.IO.Path.Combine(configDir, $"preset_{SelectedPreset}.ini");
        if (!System.IO.File.Exists(presetPath))
        {
            StatusMessage = $"Preset file not found: {presetPath}";
            return;
        }
        
        try
        {
            var presetValues = IniParser.ParseFile(presetPath);
            var appliedCount = 0;
            
            // Apply preset values directly to ConfigSettings
            foreach (var kvp in presetValues)
            {
                var setting = ConfigSettings.FirstOrDefault(s => s.Key == kvp.Key);
                if (setting != null)
                {
                    // Validate against options if present
                    if (setting.Options == null || setting.Options.Length == 0 || setting.Options.Contains(kvp.Value))
                    {
                        Console.WriteLine($"Setting {kvp.Key} = {kvp.Value}");
                        setting.Value = kvp.Value;
                        appliedCount++;
                    }
                }
            }
            
            StatusMessage = $"Applied preset: {SelectedPreset} ({appliedCount} settings)";
        }
        catch (Exception ex)
        {
            StatusMessage = $"Failed to apply preset: {ex.Message}";
        }
    }
    
    private bool CanApplyPreset() => SelectedGame != null && !string.IsNullOrEmpty(SelectedPreset);

    partial void OnSelectedPresetChanged(string? value)
    {
        ApplyPresetCommand.NotifyCanExecuteChanged();
        
        // Apply preset immediately when selected (Requirement 12.3)
        // The auto-save mechanism will handle saving the changes
        if (!string.IsNullOrEmpty(value) && SelectedGame != null)
        {
            ApplyPreset();
        }
    }

    /// <summary>
    /// Saves current settings as a new preset.
    /// </summary>
    [RelayCommand]
    private async Task SavePresetAsync(string presetName)
    {
        if (SelectedGame == null || string.IsNullOrEmpty(presetName)) return;

        var configPath = _configService.GetConfigPath(SelectedGame);
        if (configPath == null) return;

        var configDir = System.IO.Path.GetDirectoryName(configPath);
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

    /// <summary>
    /// Deletes the selected preset (if custom).
    /// </summary>
    [RelayCommand]
    private void DeletePreset()
    {
        if (SelectedGame == null || string.IsNullOrEmpty(SelectedPreset)) return;

        var configPath = _configService.GetConfigPath(SelectedGame);
        if (configPath == null) return;

        var configDir = System.IO.Path.GetDirectoryName(configPath);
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

    /// <summary>
    /// Shows the FAQ dialog.
    /// </summary>
    [RelayCommand]
    private void ShowFaq()
    {
        RequestShowFaq?.Invoke();
    }

    /// <summary>
    /// Uploads the current config settings as a shareable preset and shows the resulting code.
    /// </summary>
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

    /// <summary>
    /// Prompts for a share code and applies the imported settings to the current game.
    /// </summary>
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
    /// Adds a game from an executable or installation folder.
    /// </summary>
    [RelayCommand]
    private async Task AddManualGameAsync()
    {
        if (RequestManualGameLocation == null) return;
        try
        {
            var selection = await RequestManualGameLocation();
            if (string.IsNullOrEmpty(selection)) return;
            var layout = await Task.Run(() => GenericGameService.Detect(selection));
            var existing = AllGames.FirstOrDefault(game => game.IsInstalled &&
                (game.Path == layout.ProjectPath ||
                 System.IO.Path.GetFullPath(System.IO.Path.Combine(game.Path, game.Config?.ue_game_path ?? "")) == layout.ProjectPath));
            if (existing != null)
            {
                SelectedGame = existing;
                StatusMessage = "This game is already in your list.";
                return;
            }
            var database = _gameDatabaseService.LoadLocalDatabase();
            var match = database?.SupportedGames == null ? null : GenericGameService.FindSupported(layout, database.SupportedGames);
            string key;
            if (match.HasValue)
            {
                var config = match.Value.Value;
                var root = UltraPlusModManager.Services.GameExecutableResolver.InferInstallRootFromExecutable(
                    new UltraPlusModManager.Services.GameExecutableSearchOptions
                    {
                        ExplicitExecutablePath = layout.ExecutablePath,
                        ConfiguredExecutablePath = config.exe_path,
                        UnrealProjectPath = config.ue_game_path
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

    /// <summary>
    /// Opens a folder picker to manually set a game's install path.
    /// </summary>
    [RelayCommand]
    private async Task SelectGamePathAsync(Game? game)
    {
        if (game == null) return;
        
        StatusMessage = $"Select install folder for {game.DisplayName}...";
        
        // Request folder picker from the view
        var selectedPath = RequestFolderPicker != null 
            ? await RequestFolderPicker.Invoke() 
            : null;
        
        if (string.IsNullOrEmpty(selectedPath))
        {
            StatusMessage = "Folder selection cancelled";
            return;
        }
        
        // Validate the folder exists
        if (!System.IO.Directory.Exists(selectedPath))
        {
            StatusMessage = "Selected folder does not exist";
            return;
        }

        if (GenericGameService.IsGeneric(game))
        {
            try
            {
                var layout = await Task.Run(() => GenericGameService.Detect(selectedPath));
                var engine = game.Config?.mod_filename_prefixes?.FirstOrDefault() == "UE4_Generic" ? 4 : 5;
                GenericGames.Save(game, layout, engine);
                await RefreshGamesAsync();
                SelectedGame = AllGames.FirstOrDefault(candidate => candidate.Name == game.Name);
            }
            catch (Exception ex) { StatusMessage = $"Unable to change game folder: {ex.Message}"; }
            return;
        }
        
        // Save the override
        _manualOverrideService.SaveOverride(game.Name, selectedPath);
        StatusMessage = $"Set manual path for {game.DisplayName}";
        
        // Refresh the game list
        await RefreshGamesAsync();
    }

    /// <summary>
    /// Removes a manual path override for a game.
    /// </summary>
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
        else _manualOverrideService.RemoveOverride(game.Name);
        StatusMessage = $"Removed manual override for {game.DisplayName}";
        
        // Refresh the game list to re-detect
        await RefreshGamesAsync();
    }

    /// <summary>
    /// Loads available mod versions for the selected game.
    /// </summary>
    private async void LoadModVersionsAsync(Game game)
    {
        AvailableModVersions.Clear();

        if (!game.IsInstalled || string.IsNullOrEmpty(game.Name))
        {
            return;
        }

        try
        {
            var versions = await _modVersionService.GetLast5VersionsAsync(
                game.Name,
                game.Platform,
                game.Config?.mod_filename_prefixes?.FirstOrDefault());

            Avalonia.Threading.Dispatcher.UIThread.Post(() =>
            {
                AvailableModVersions.Clear();
                foreach (var version in versions)
                {
                    AvailableModVersions.Add(version);
                }
            });
        }
        catch (Exception ex)
        {
            Console.WriteLine($"Failed to load mod versions: {ex.Message}");
        }
    }

    /// <summary>
    /// Updates the installed mod version display for the selected game.
    /// </summary>
    private void UpdateInstalledModVersion(Game game)
    {
        if (!game.IsInstalled)
        {
            InstalledModVersion = null;
            return;
        }

        InstalledModVersion = _modService.GetInstalledVersion(game);
    }

    /// <summary>
    /// Installs a mod for the selected game.
    /// If a version is selected in the dropdown, installs that version.
    /// Otherwise installs the latest version.
    /// </summary>
    [RelayCommand(CanExecute = nameof(CanInstallMod))]
    private async Task InstallModAsync()
    {
        if (SelectedGame == null || !SelectedGame.IsInstalled)
        {
            StatusMessage = "No installed game selected";
            return;
        }

        IsLoading = true;

        try
        {
            bool success;
            var (progress, cancellationToken) = StartTransfer();

            // If a specific version is selected, install that version
            if (SelectedModVersion != null)
            {
                StatusMessage = $"Installing v{SelectedModVersion.Version} for {SelectedGame.DisplayName}...";
                success = await _modService.InstallModVersionAsync(SelectedGame, SelectedModVersion, progress, cancellationToken);
            }
            else if (AvailableModVersions.Count > 0)
            {
                // Install the latest version (first in the list)
                var latestVersion = AvailableModVersions.First();
                StatusMessage = $"Installing v{latestVersion.Version} for {SelectedGame.DisplayName}...";
                success = await _modService.InstallModVersionAsync(SelectedGame, latestVersion, progress, cancellationToken);
            }
            else
            {
                // Fall back to InstallFromS3Async which fetches versions itself
                StatusMessage = $"Installing mod for {SelectedGame.DisplayName}...";
                success = await _modService.InstallFromS3Async(SelectedGame, progress, cancellationToken);
            }

            if (success)
            {
                // Update game's HasUltraPlus status
                SelectedGame.HasUltraPlus = true;
                
                // Refresh the installed version display
                UpdateInstalledModVersion(SelectedGame);
                
                // Reload config settings since mod was installed
                LoadGameConfig(SelectedGame);
                LoadPresets(SelectedGame);
                
                StatusMessage = $"Successfully installed mod for {SelectedGame.DisplayName}" +
                    (string.IsNullOrEmpty(_modService.LastInstallWarning) ? "" : ". Warning: " + _modService.LastInstallWarning);
                _ = UpdateUE4SSInBackgroundAsync(SelectedGame, _modService.LastInstallWarning);
            }
            else
            {
                StatusMessage = WasTransferCancelled
                    ? $"Cancelled installing mod for {SelectedGame.DisplayName}"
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
        }
    }

    /// <summary>
    /// Installs a mod from a local ZIP or 7z file.
    /// Opens a file picker to select the archive.
    /// </summary>
    [RelayCommand(CanExecute = nameof(CanInstallMod))]
    private async Task InstallFromFileAsync()
    {
        if (SelectedGame == null || !SelectedGame.IsInstalled)
        {
            StatusMessage = "No installed game selected";
            return;
        }

        // Request file picker from the view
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
            var success = await _modService.InstallFromFileAsync(SelectedGame, selectedPath, progress, cancellationToken);

            if (success)
            {
                // Update game's HasUltraPlus status
                SelectedGame.HasUltraPlus = true;
                
                // Refresh the installed version display
                UpdateInstalledModVersion(SelectedGame);
                
                // Reload config settings since mod was installed
                LoadGameConfig(SelectedGame);
                LoadPresets(SelectedGame);
                
                StatusMessage = $"Successfully installed mod for {SelectedGame.DisplayName}" +
                    (string.IsNullOrEmpty(_modService.LastInstallWarning) ? "" : ". Warning: " + _modService.LastInstallWarning);
                _ = UpdateUE4SSInBackgroundAsync(SelectedGame, _modService.LastInstallWarning);
            }
            else
            {
                StatusMessage = WasTransferCancelled
                    ? $"Cancelled installing mod for {SelectedGame.DisplayName}"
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
        }
    }

    /// <summary>
    /// Updates UE4SS.dll to the latest release after a successful mod install.
    /// Runs invisibly in the background; failures are silent by design since this
    /// is a best-effort convenience, not part of the install itself.
    /// </summary>
    private async Task UpdateUE4SSInBackgroundAsync(Game game, string? installWarning)
    {
        try
        {
            var result = await _ue4ssUpdateService.UpdateGameAsync(game);
            if (result.Success)
            {
                Avalonia.Threading.Dispatcher.UIThread.Post(() =>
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

    /// <summary>
    /// Uninstalls the mod from the selected game.
    /// Removes tracked files using the install registry.
    /// </summary>
    [RelayCommand(CanExecute = nameof(CanUninstallMod))]
    private async Task UninstallModAsync()
    {
        if (SelectedGame == null)
        {
            StatusMessage = "No game selected";
            return;
        }

        IsLoading = true;
        StatusMessage = $"Uninstalling mod from {SelectedGame.DisplayName}...";

        try
        {
            var success = await _modService.UninstallModAsync(SelectedGame);

            if (success)
            {
                // Update game's HasUltraPlus status
                SelectedGame.HasUltraPlus = false;
                
                // Clear the installed version display
                InstalledModVersion = null;
                
                // Clear config settings since mod was uninstalled
                ConfigSettings.Clear();
                AvailablePresets.Clear();
                SelectedPreset = null;
                
                StatusMessage = $"Successfully uninstalled mod from {SelectedGame.DisplayName}";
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
        }
    }

    private bool CanUninstallMod() => SelectedGame != null && SelectedGame.HasUltraPlus && !IsLoading;

    /// <summary>
    /// Refreshes the configuration from disk for the selected game.
    /// Handles case where config file no longer exists.
    /// Checks if mod installation status has changed.
    /// Requirements: 13.1, 13.2, 13.4, 13.5
    /// </summary>
    [RelayCommand]
    private void RefreshConfig()
    {
        if (SelectedGame == null)
        {
            return;
        }

        // Cancel any pending auto-save before refreshing
        _autoSaveService.CancelPendingSave();
        IsAutoSaving = false;

        // Check if mod installation status has changed (Requirement 13.5)
        var previousHasUltraPlus = SelectedGame.HasUltraPlus;
        var currentHasUltraPlus = CheckModInstallationStatus(SelectedGame);
        
        if (previousHasUltraPlus != currentHasUltraPlus)
        {
            SelectedGame.HasUltraPlus = currentHasUltraPlus;
            
            // Update installed version display
            UpdateInstalledModVersion(SelectedGame);
            
            // Notify commands that can execute state may have changed
            InstallModCommand.NotifyCanExecuteChanged();
            InstallFromFileCommand.NotifyCanExecuteChanged();
            UninstallModCommand.NotifyCanExecuteChanged();
        }

        // Get the config path for the selected game
        var configPath = _configService.GetConfigPath(SelectedGame);

        // Handle case where config file no longer exists (Requirement 13.4)
        if (string.IsNullOrEmpty(configPath) || !System.IO.File.Exists(configPath))
        {
            // Unsubscribe from existing settings before clearing
            UnsubscribeFromSettingChanges();
            
            // Clear settings and update UI
            ConfigSettings.Clear();
            AvailablePresets.Clear();
            SelectedPreset = null;
            
            // Update status message if mod was uninstalled externally
            if (previousHasUltraPlus && !currentHasUltraPlus)
            {
                StatusMessage = $"Mod was uninstalled externally for {SelectedGame.DisplayName}";
            }
            
            return;
        }

        // Reload config from disk (Requirements 13.1, 13.2)
        ReloadConfigFromDisk(configPath);
        
        // Reload presets in case they changed
        LoadPresets(SelectedGame);
        
        // Update installed version display
        UpdateInstalledModVersion(SelectedGame);
    }

    /// <summary>
    /// Reloads configuration settings from disk and updates the ConfigSettings collection.
    /// Preserves the existing collection structure and updates values in place.
    /// </summary>
    private void ReloadConfigFromDisk(string configPath)
    {
        try
        {
            // Load fresh settings from disk
            var freshSettings = _configService.LoadConfig(configPath);

            // Unsubscribe from existing settings before updating
            UnsubscribeFromSettingChanges();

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

            // Re-subscribe to setting changes for auto-save
            SubscribeToSettingChanges();
        }
        catch (Exception ex)
        {
            StatusMessage = $"Failed to reload config: {ex.Message}";
            Console.WriteLine($"ReloadConfigFromDisk error: {ex.Message}");
        }
    }

    /// <summary>
    /// Checks if a mod is currently installed for the given game.
    /// Looks for the config file or version file to determine installation status.
    /// </summary>
    private bool CheckModInstallationStatus(Game game)
    {
        if (game == null || string.IsNullOrEmpty(game.Path))
        {
            return false;
        }

        // Check if config file exists
        var configPath = _configService.GetConfigPath(game);
        if (!string.IsNullOrEmpty(configPath) && System.IO.File.Exists(configPath))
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

    /// <summary>
    /// Called when the window gains focus to refresh configuration.
    /// Requirements: 13.1, 13.3, 13.5
    /// </summary>
    public void OnWindowActivated()
    {
        // Call RefreshConfig to reload config from disk and re-check HasUltraPlus status
        // RefreshConfig() handles:
        // - Reloading configuration from disk (Requirement 13.1, 13.2)
        // - Checking if mod installation status has changed (Requirement 13.5)
        // - Handling case where config file no longer exists (Requirement 13.4)
        RefreshConfig();
    }
}
