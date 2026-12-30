using Avalonia;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Data.Core;
using Avalonia.Data.Core.Plugins;
using System.Linq;
using Avalonia.Markup.Xaml;
using UltraPlusManager.Linux.Services;
using UltraPlusManager.Linux.ViewModels;
using UltraPlusManager.Linux.Views;

namespace UltraPlusManager.Linux;

public partial class App : Application
{
    // Services
    private IPathService? _pathService;
    private IGameDatabaseService? _gameDatabaseService;
    private ISteamDetectionService? _steamDetectionService;
    private IConfigService? _configService;
    private IPresetService? _presetService;
    private IManualOverrideService? _manualOverrideService;
    private IThumbnailService? _thumbnailService;
    private IModService? _modService;
    private IModVersionService? _modVersionService;
    private IAutoSaveService? _autoSaveService;
    private IPresetSharingService? _presetSharingService;
    private IUE4SSUpdateService? _ue4ssUpdateService;
    private IAddonService? _addonService;
    private IFaqService? _faqService;
    private IConfigCategoryService? _configCategoryService;
    private ISettingNameOverrideService? _nameOverrideService;
    private IDescriptionOverrideService? _descriptionOverrideService;
    private IUserPreferencesService? _userPreferencesService;
    private ILutrisDetectionService? _lutrisDetectionService;
    private IHeroicDetectionService? _heroicDetectionService;
    private IProtonDbService? _protonDbService;
    private IGamePresetLibraryService? _presetLibraryService;
    private IAppUpdateService? _appUpdateService;

    public override void Initialize()
    {
        AvaloniaXamlLoader.Load(this);

        // Initialize services
        _pathService = new PathService();
        _manualOverrideService = new ManualOverrideService(_pathService);
        _gameDatabaseService = new GameDatabaseService(_pathService);
        _steamDetectionService = new SteamDetectionService(_pathService, _manualOverrideService);
        _nameOverrideService = new SettingNameOverrideService(_pathService);
        _descriptionOverrideService = new DescriptionOverrideService(_pathService);
        _configService = new ConfigService(_pathService, _nameOverrideService, _descriptionOverrideService);
        _presetService = new PresetService();
        _thumbnailService = new ThumbnailService(_pathService);
        _modVersionService = new ModVersionService(_pathService);
        _modService = new ModService(_pathService, _modVersionService);
        _autoSaveService = new AutoSaveService(_configService);
        _presetSharingService = new PresetSharingService();
        _ue4ssUpdateService = new UE4SSUpdateService(_pathService);
        _addonService = new AddonService(_pathService);
        _faqService = new FaqService(_pathService);
        _configCategoryService = new ConfigCategoryService(_pathService);
        _userPreferencesService = new UserPreferencesService(_pathService);
        _lutrisDetectionService = new LutrisDetectionService(_pathService);
        _heroicDetectionService = new HeroicDetectionService(_pathService);
        _protonDbService = new ProtonDbService();
        _presetLibraryService = new GamePresetLibraryService(_pathService);
        _appUpdateService = new AppUpdateService(_pathService);
    }

    public override void OnFrameworkInitializationCompleted()
    {
        if (ApplicationLifetime is IClassicDesktopStyleApplicationLifetime desktop)
        {
            // Avoid duplicate validations from both Avalonia and the CommunityToolkit. 
            DisableAvaloniaDataAnnotationValidation();
            
            // Create ViewModel with injected services
            var viewModel = new MainWindowViewModel(
                _gameDatabaseService!,
                _steamDetectionService!,
                _configService!,
                _presetService!,
                _manualOverrideService!,
                _thumbnailService!,
                _modService!,
                _modVersionService!,
                _autoSaveService!,
                _presetSharingService!,
                _ue4ssUpdateService!,
                _addonService!,
                _faqService!,
                _configCategoryService!,
                _userPreferencesService!,
                _lutrisDetectionService!,
                _heroicDetectionService!,
                _protonDbService!,
                _pathService!,
                _presetLibraryService!,
                _appUpdateService!);
            
            desktop.MainWindow = new MainWindow
            {
                DataContext = viewModel,
            };

            // Trigger initial database sync and game detection
            _ = InitializeAsync(viewModel);

            // Always listen for --toggle-overlay requests from a fresh process invocation
            // (see OverlayHotkeyService) - whether a request actually shows the overlay is
            // gated on the OverlayHotkeyEnabled preference inside the callback, not here.
            var overlayHotkeyService = new OverlayHotkeyService();
            overlayHotkeyService.StartListening(() =>
            {
                if (!viewModel.OverlayHotkeyEnabled) return;
                Avalonia.Threading.Dispatcher.UIThread.Post(() => Views.OverlayWindow.ToggleFor(viewModel));
            });
            desktop.Exit += (_, _) => overlayHotkeyService.StopListening();
        }

        base.OnFrameworkInitializationCompleted();
    }

    private async System.Threading.Tasks.Task InitializeAsync(MainWindowViewModel viewModel)
    {
        try
        {
            // First try to sync from cloud
            await viewModel.SyncDatabaseCommand.ExecuteAsync(null);
        }
        catch
        {
            // Sync failed, try to load local data
            try
            {
                await viewModel.RefreshGamesCommand.ExecuteAsync(null);
            }
            catch
            {
                viewModel.StatusMessage = "No game data available. Check network connection.";
            }
        }

        // Refresh the remaining CloudFront-backed content (description/name overrides,
        // UI categories, FAQ). Each already has cache-or-embedded data loaded at
        // construction time, so a failure here just means staying on that data.
        _ = _descriptionOverrideService?.SyncFromCloudAsync();
        _ = _nameOverrideService?.SyncFromCloudAsync();
        _ = _configCategoryService?.SyncFromCloudAsync();
        _ = _faqService?.SyncFromCloudAsync();
        _ = viewModel.CheckAppUpdateSilentlyAsync();
    }

    private void DisableAvaloniaDataAnnotationValidation()
    {
        // Get an array of plugins to remove
        var dataValidationPluginsToRemove =
            BindingPlugins.DataValidators.OfType<DataAnnotationsValidationPlugin>().ToArray();

        // remove each entry found
        foreach (var plugin in dataValidationPluginsToRemove)
        {
            BindingPlugins.DataValidators.Remove(plugin);
        }
    }
}
