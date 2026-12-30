using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using UltraPlusModManager.Data;
using UltraPlusModManager.ViewModels;

#nullable enable

namespace UltraPlusModManager.Services.Initialization
{
    /// <summary>
    /// Delegate for creating MainViewModel instances.
    /// Since MainViewModel has WinUI dependencies (DispatcherQueue), it cannot be created
    /// directly in AppInitializer. This delegate allows App.xaml.cs to provide the factory.
    /// </summary>
    /// <returns>A new MainViewModel instance.</returns>
    public delegate MainViewModel MainViewModelFactory();

    /// <summary>
    /// Centralized application initialization orchestrator.
    /// Coordinates all service initialization in a defined sequence with proper
    /// error handling, loading state management, and graceful degradation.
    /// </summary>
    /// <remarks>
    /// Initialization phases:
    /// - Critical: PathService, DataPersistenceService (failure prevents startup)
    /// - Core: GameDataService, GameDatabase
    /// - Network: UpdateService, ThumbnailSyncService, manifest downloads
    /// - UI: MainViewModel creation via factory delegate
    /// </remarks>
    public class AppInitializer : IAppInitializer
    {
        private readonly InitializationConfig _config;
        private readonly InitializationLog _log;
        private readonly InitializationState _state;
        private readonly List<InitializationError> _errors;
        private readonly List<Func<CancellationToken, Task>> _failedOperations;

        private DataPersistenceService? _dataPersistenceService;
        private GameDataService? _gameDataService;
        private ConfigService? _configService;
        private UpdateService? _updateService;
        private ThumbnailSyncService? _thumbnailSyncService;
        private MainViewModel? _mainViewModel;
        private bool _isInitialized;
        private bool _isFirstTimeUser;
        private DateTime _startTime;

        /// <summary>
        /// Gets the current initialization state for UI binding.
        /// </summary>
        public InitializationState State => _state;

        /// <summary>
        /// Gets whether initialization has completed successfully.
        /// </summary>
        public bool IsInitialized => _isInitialized;

        /// <summary>
        /// Gets whether this is a first-time user launch.
        /// </summary>
        public bool IsFirstTimeUser => _isFirstTimeUser;

        /// <summary>
        /// Gets the DataPersistenceService instance after initialization.
        /// </summary>
        public DataPersistenceService? DataPersistenceService => _dataPersistenceService;

        /// <summary>
        /// Gets the GameDataService instance after initialization.
        /// </summary>
        public GameDataService? GameDataService => _gameDataService;

        /// <summary>
        /// Gets the pre-initialized ConfigService instance created off the UI thread during Core phase.
        /// </summary>
        public ConfigService? ConfigService => _configService;

        /// <summary>
        /// Gets the UpdateService instance after initialization.
        /// </summary>
        public UpdateService? UpdateService => _updateService;

        /// <summary>
        /// Gets the ThumbnailSyncService instance after initialization.
        /// </summary>
        public ThumbnailSyncService? ThumbnailSyncService => _thumbnailSyncService;

        /// <summary>
        /// Gets the MainViewModel instance after UI phase initialization.
        /// </summary>
        public MainViewModel? MainViewModel => _mainViewModel;

        /// <summary>
        /// Gets or sets the factory delegate for creating MainViewModel instances.
        /// Must be set by App.xaml.cs before calling InitializeAsync, as MainViewModel
        /// has WinUI dependencies that require creation on the UI thread.
        /// </summary>
        public MainViewModelFactory? MainViewModelFactory { get; set; }

        /// <summary>
        /// Creates a new AppInitializer with default configuration.
        /// </summary>
        public AppInitializer() : this(InitializationConfig.Default)
        {
        }

        /// <summary>
        /// Creates a new AppInitializer with the specified configuration.
        /// </summary>
        /// <param name="config">The initialization configuration.</param>
        public AppInitializer(InitializationConfig config)
        {
            _config = config ?? throw new ArgumentNullException(nameof(config));
            _log = new InitializationLog();
            _state = new InitializationState();
            _errors = new List<InitializationError>();
            _failedOperations = new List<Func<CancellationToken, Task>>();
            _isInitialized = false;
            _isFirstTimeUser = false;
        }

        /// <summary>
        /// Executes the full initialization sequence through all phases.
        /// </summary>
        /// <param name="cancellationToken">Token to cancel the initialization process.</param>
        /// <returns>An InitializationResult containing success status and any errors.</returns>
        public async Task<InitializationResult> InitializeAsync(CancellationToken cancellationToken = default)
        {
            _startTime = DateTime.Now;
            _log.AddEntry(InitializationPhase.NotStarted, "Initialization started");

            try
            {
                // Phase 1: Critical
                if (!await ExecuteCriticalPhaseAsync(cancellationToken))
                {
                    return CreateFailureResult();
                }

                // Phase 2: Core
                if (!await ExecuteCorePhaseAsync(cancellationToken))
                {
                    // Core phase failures are not critical - we can continue with degraded functionality
                    _log.AddEntry(InitializationPhase.Core, "Core phase completed with errors", LogLevel.Warning);
                }

                // Phase 3: Network
                if (!await ExecuteNetworkPhaseAsync(cancellationToken))
                {
                    // Network phase failures are not critical - we continue in offline mode
                    _log.AddEntry(InitializationPhase.Network, "Network phase completed with errors - operating in offline mode", LogLevel.Warning);
                }

                // Phase 4: UI
                if (!await ExecuteUIPhaseAsync(cancellationToken))
                {
                    return CreateFailureResult();
                }

                // Mark initialization as complete
                _state.CurrentPhase = InitializationPhase.Complete;
                _state.ProgressPercentage = 100;
                _state.StatusMessage = "Initialization complete";
                _isInitialized = true;

                // Mark first-time initialization complete by ensuring preferences file exists
                MarkFirstTimeInitializationComplete();

                _log.AddEntry(InitializationPhase.Complete, "Initialization completed successfully");
                _log.MarkComplete();

                return CreateSuccessResult();
            }
            catch (OperationCanceledException)
            {
                _state.CurrentPhase = InitializationPhase.Failed;
                _state.SetError("Initialization was cancelled");
                _log.AddEntry(_state.CurrentPhase, "Initialization cancelled by user", LogLevel.Warning);
                _log.MarkComplete();
                throw;
            }
            catch (Exception ex)
            {
                _state.SetError($"Unexpected error during initialization: {ex.Message}");
                _log.AddEntry(InitializationPhase.Failed, $"Unexpected error: {ex.Message}", LogLevel.Error);
                _log.MarkComplete();
                return CreateFailureResult();
            }
        }

        /// <summary>
        /// Executes the Critical phase: PathService and DataPersistenceService.
        /// </summary>
        private async Task<bool> ExecuteCriticalPhaseAsync(CancellationToken cancellationToken)
        {
            _state.CurrentPhase = InitializationPhase.Critical;
            _state.StatusMessage = "Initializing critical services...";
            _state.ProgressPercentage = 0;
            _log.AddEntry(InitializationPhase.Critical, "Starting Critical phase");

            // Initialize PathService
            if (!await InitializePathServiceAsync(cancellationToken))
            {
                _state.SetError("Failed to initialize path service. Cannot continue.");
                return false;
            }
            _state.ProgressPercentage = 10;

            // Initialize DataPersistenceService
            if (!await InitializeDataPersistenceServiceAsync(cancellationToken))
            {
                _state.SetError("Failed to initialize data persistence service. Cannot continue.");
                return false;
            }
            _state.ProgressPercentage = 20;

            // Detect first-time user
            DetectFirstTimeUser();

            _log.AddEntry(InitializationPhase.Critical, "Critical phase completed successfully");
            return true;
        }

        /// <summary>
        /// Initializes the PathService.
        /// </summary>
        private async Task<bool> InitializePathServiceAsync(CancellationToken cancellationToken)
        {
            try
            {
                cancellationToken.ThrowIfCancellationRequested();

                _state.StatusMessage = "Initializing paths...";
                _log.AddEntry(InitializationPhase.Critical, "Initializing PathService");

                // PathService is static, so we just need to ensure the data path is accessible
                await Task.Run(() =>
                {
                    var dataPath = PathService.GetDataPath();
                    if (!Directory.Exists(dataPath))
                    {
                        throw new DirectoryNotFoundException($"Data path does not exist and could not be created: {dataPath}");
                    }
                }, cancellationToken);

                _log.AddEntry(InitializationPhase.Critical, "PathService initialized successfully");
                return true;
            }
            catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
            {
                _log.AddEntry(InitializationPhase.Critical, "PathService initialization cancelled", LogLevel.Warning);
                throw;
            }
            catch (Exception ex)
            {
                _log.AddEntry(InitializationPhase.Critical, $"PathService failed: {ex.Message}", LogLevel.Error);
                _errors.Add(new InitializationError
                {
                    Phase = InitializationPhase.Critical,
                    ServiceName = nameof(PathService),
                    Message = ex.Message,
                    Exception = ex,
                    IsCritical = true
                });
                return false;
            }
        }

        /// <summary>
        /// Initializes the DataPersistenceService.
        /// </summary>
        private async Task<bool> InitializeDataPersistenceServiceAsync(CancellationToken cancellationToken)
        {
            try
            {
                cancellationToken.ThrowIfCancellationRequested();

                _state.StatusMessage = "Initializing data persistence...";
                _log.AddEntry(InitializationPhase.Critical, "Initializing DataPersistenceService");

                // DataPersistenceService constructor creates the data directory
                await Task.Run(() =>
                {
                    _dataPersistenceService = new DataPersistenceService();
                }, cancellationToken);

                _log.AddEntry(InitializationPhase.Critical, "DataPersistenceService initialized successfully");
                return true;
            }
            catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
            {
                _log.AddEntry(InitializationPhase.Critical, "DataPersistenceService initialization cancelled", LogLevel.Warning);
                throw;
            }
            catch (Exception ex)
            {
                _log.AddEntry(InitializationPhase.Critical, $"DataPersistenceService failed: {ex.Message}", LogLevel.Error);
                _errors.Add(new InitializationError
                {
                    Phase = InitializationPhase.Critical,
                    ServiceName = nameof(DataPersistenceService),
                    Message = ex.Message,
                    Exception = ex,
                    IsCritical = true
                });
                return false;
            }
        }

        /// <summary>
        /// Detects whether this is a first-time user by checking for preferences file.
        /// </summary>
        private void DetectFirstTimeUser()
        {
            try
            {
                var preferencesPath = Path.Combine(PathService.GetDataPath(), "preferences.json");
                _isFirstTimeUser = !File.Exists(preferencesPath);
                _log.AddEntry(InitializationPhase.Critical, 
                    $"First-time user detection: {(_isFirstTimeUser ? "Yes" : "No")}");
            }
            catch (Exception ex)
            {
                _log.AddEntry(InitializationPhase.Critical, 
                    $"Error detecting first-time user: {ex.Message}", LogLevel.Warning);
                _isFirstTimeUser = true; // Assume first-time if we can't check
            }
        }

        /// <summary>
        /// Executes the Core phase: GameDataService and GameDatabase.
        /// </summary>
        private async Task<bool> ExecuteCorePhaseAsync(CancellationToken cancellationToken)
        {
            _state.CurrentPhase = InitializationPhase.Core;
            _state.StatusMessage = "Loading game data...";
            _log.AddEntry(InitializationPhase.Core, "Starting Core phase");

            bool allSucceeded = true;

            // Load GameDataService and pre-warm ConfigService (4 JSON files) concurrently off the UI thread.
            var gameDataTask = InitializeGameDataServiceAsync(cancellationToken);
            var configServiceTask = Task.Run(() =>
            {
                try
                {
                    _configService = new ConfigService();
                }
                catch (Exception ex)
                {
                    _log.AddEntry(InitializationPhase.Core, $"ConfigService pre-init warning: {ex.Message}", LogLevel.Warning);
                }
            }, cancellationToken);

            if (!await gameDataTask)
            {
                allSucceeded = false;
            }
            await configServiceTask;
            _state.ProgressPercentage = 35;

            // Initialize GameDatabase (static class that uses GameDataService)
            if (!await InitializeGameDatabaseAsync(cancellationToken))
            {
                allSucceeded = false;
            }
            _state.ProgressPercentage = 50;

            if (allSucceeded)
            {
                _log.AddEntry(InitializationPhase.Core, "Core phase completed successfully");
            }
            else
            {
                _log.AddEntry(InitializationPhase.Core, "Core phase completed with some failures", LogLevel.Warning);
            }

            return allSucceeded;
        }

        /// <summary>
        /// Initializes the GameDataService using the safe initialization pattern.
        /// </summary>
        private async Task<bool> InitializeGameDataServiceAsync(CancellationToken cancellationToken)
        {
            try
            {
                _state.StatusMessage = "Loading game configurations...";
                _log.AddEntry(InitializationPhase.Core, "Initializing GameDataService");

                _gameDataService = new GameDataService();

                using var timeoutCts = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
                timeoutCts.CancelAfter(_config.NetworkTimeout);

                await _gameDataService.InitializeAsync(timeoutCts.Token);
                GameDatabase.UseService(_gameDataService);

                _log.AddEntry(InitializationPhase.Core, 
                    $"GameDataService initialized successfully (version: {_gameDataService.Version})");
                return true;
            }
            catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
            {
                _log.AddEntry(InitializationPhase.Core, "GameDataService initialization cancelled", LogLevel.Warning);
                throw;
            }
            catch (OperationCanceledException)
            {
                _log.AddEntry(InitializationPhase.Core, "GameDataService initialization timed out", LogLevel.Warning);
                _errors.Add(new InitializationError
                {
                    Phase = InitializationPhase.Core,
                    ServiceName = nameof(GameDataService),
                    Message = "Initialization timed out",
                    Exception = null,
                    IsCritical = false
                });
                return false;
            }
            catch (Exception ex)
            {
                _log.AddEntry(InitializationPhase.Core, $"GameDataService failed: {ex.Message}", LogLevel.Error);
                _errors.Add(new InitializationError
                {
                    Phase = InitializationPhase.Core,
                    ServiceName = nameof(GameDataService),
                    Message = ex.Message,
                    Exception = ex,
                    IsCritical = false
                });
                return false;
            }
        }

        /// <summary>
        /// Initializes the GameDatabase static class.
        /// </summary>
        private async Task<bool> InitializeGameDatabaseAsync(CancellationToken cancellationToken)
        {
            try
            {
                cancellationToken.ThrowIfCancellationRequested();

                _state.StatusMessage = "Initializing game database...";
                _log.AddEntry(InitializationPhase.Core, "Initializing GameDatabase");

                // GameDatabase is a static class that internally creates its own GameDataService
                // We trigger initialization by accessing SupportedGames
                await Task.Run(() =>
                {
                    var games = GameDatabase.SupportedGames;
                    _log.AddEntry(InitializationPhase.Core, 
                        $"GameDatabase loaded {games.Count} supported games");
                }, cancellationToken);

                _log.AddEntry(InitializationPhase.Core, "GameDatabase initialized successfully");
                return true;
            }
            catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
            {
                _log.AddEntry(InitializationPhase.Core, "GameDatabase initialization cancelled", LogLevel.Warning);
                throw;
            }
            catch (Exception ex)
            {
                _log.AddEntry(InitializationPhase.Core, $"GameDatabase failed: {ex.Message}", LogLevel.Error);
                _errors.Add(new InitializationError
                {
                    Phase = InitializationPhase.Core,
                    ServiceName = nameof(GameDatabase),
                    Message = ex.Message,
                    Exception = ex,
                    IsCritical = false
                });
                return false;
            }
        }

        /// <summary>
        /// Executes the Network phase setup: initializes UpdateService and ThumbnailSyncService
        /// locally without blocking startup on HTTP requests. Call <see cref="RunDeferredNetworkSyncAsync"/>
        /// after MainWindow is visible to fetch manifests and missing thumbnails in the background.
        /// </summary>
        private async Task<bool> ExecuteNetworkPhaseAsync(CancellationToken cancellationToken)
        {
            _state.CurrentPhase = InitializationPhase.Network;
            _state.StatusMessage = "Preparing background services...";
            _log.AddEntry(InitializationPhase.Network, "Starting Network phase (local setup)");

            bool allSucceeded = true;

            if (!await InitializeUpdateServiceAsync(cancellationToken))
            {
                allSucceeded = false;
            }
            _state.ProgressPercentage = 60;

            if (!await InitializeThumbnailSyncServiceAsync(cancellationToken))
            {
                allSucceeded = false;
            }
            _state.ProgressPercentage = 75;

            _log.AddEntry(InitializationPhase.Network,
                allSucceeded
                    ? "Network services ready (sync deferred to background)"
                    : "Network service setup completed with warnings");

            // Network phase failures are not critical - we can continue with cached/embedded data
            return true;
        }

        /// <summary>
        /// Runs manifest updates and missing thumbnail downloads concurrently in the background
        /// after the main window has already painted.
        /// </summary>
        public async Task RunDeferredNetworkSyncAsync(CancellationToken cancellationToken = default)
        {
            var tasks = new List<Task>();

            if (_updateService != null && _updateService.IsInitialized)
            {
                tasks.Add(Task.Run(async () =>
                {
                    try
                    {
                        var ok = await UpdateManifestsAsync(cancellationToken);
                        if (!ok)
                            _state.IsOfflineMode = true;
                    }
                    catch (OperationCanceledException) { }
                    catch (Exception ex)
                    {
                        _log.AddEntry(InitializationPhase.Network, $"Deferred manifest update failed: {ex.Message}", LogLevel.Warning);
                    }
                }, cancellationToken));
            }

            if (_thumbnailSyncService != null && _thumbnailSyncService.IsInitialized)
            {
                tasks.Add(Task.Run(async () =>
                {
                    try
                    {
                        await SyncThumbnailsAsync(cancellationToken);
                    }
                    catch (OperationCanceledException) { }
                    catch (Exception ex)
                    {
                        _log.AddEntry(InitializationPhase.Network, $"Deferred thumbnail sync failed: {ex.Message}", LogLevel.Warning);
                    }
                }, cancellationToken));
            }

            if (tasks.Count > 0)
            {
                await Task.WhenAll(tasks);
            }
        }

        /// <summary>
        /// Initializes the UpdateService.
        /// </summary>
        private async Task<bool> InitializeUpdateServiceAsync(CancellationToken cancellationToken)
        {
            try
            {
                _state.StatusMessage = "Initializing update service...";
                _log.AddEntry(InitializationPhase.Network, "Initializing UpdateService");

                _updateService = new UpdateService();

                using var timeoutCts = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
                timeoutCts.CancelAfter(_config.NetworkTimeout);

                await _updateService.InitializeAsync(timeoutCts.Token);

                _log.AddEntry(InitializationPhase.Network, "UpdateService initialized successfully");
                return true;
            }
            catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
            {
                _log.AddEntry(InitializationPhase.Network, "UpdateService initialization cancelled", LogLevel.Warning);
                throw;
            }
            catch (OperationCanceledException)
            {
                _log.AddEntry(InitializationPhase.Network, "UpdateService initialization timed out", LogLevel.Warning);
                _errors.Add(new InitializationError
                {
                    Phase = InitializationPhase.Network,
                    ServiceName = nameof(UpdateService),
                    Message = "Initialization timed out",
                    Exception = null,
                    IsCritical = false
                });
                return false;
            }
            catch (Exception ex)
            {
                _log.AddEntry(InitializationPhase.Network, $"UpdateService failed: {ex.Message}", LogLevel.Error);
                _errors.Add(new InitializationError
                {
                    Phase = InitializationPhase.Network,
                    ServiceName = nameof(UpdateService),
                    Message = ex.Message,
                    Exception = ex,
                    IsCritical = false
                });
                return false;
            }
        }

        /// <summary>
        /// Updates manifests from the server with timeout handling and graceful degradation.
        /// </summary>
        private async Task<bool> UpdateManifestsAsync(CancellationToken cancellationToken)
        {
            try
            {
                _state.StatusMessage = "Downloading latest manifests...";
                _log.AddEntry(InitializationPhase.Network, "Updating manifests");

                using var timeoutCts = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
                timeoutCts.CancelAfter(_config.NetworkTimeout);

                var success = await _updateService!.UpdateManifests(timeoutCts.Token);

                if (success)
                {
                    _log.AddEntry(InitializationPhase.Network, "Manifests updated successfully");
                }
                else
                {
                    _log.AddEntry(InitializationPhase.Network, "Manifest update returned false - using cached manifests", LogLevel.Warning);
                    // Queue for retry
                    _failedOperations.Add(async ct => await _updateService.UpdateManifests(ct));
                }

                return success;
            }
            catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
            {
                _log.AddEntry(InitializationPhase.Network, "Manifest update cancelled", LogLevel.Warning);
                throw;
            }
            catch (OperationCanceledException)
            {
                _log.AddEntry(InitializationPhase.Network, "Manifest update timed out - using cached manifests", LogLevel.Warning);
                _errors.Add(new InitializationError
                {
                    Phase = InitializationPhase.Network,
                    ServiceName = "ManifestUpdate",
                    Message = "Request timed out after 10 seconds",
                    Exception = null,
                    IsCritical = false
                });
                // Queue for retry
                _failedOperations.Add(async ct => await _updateService!.UpdateManifests(ct));
                return false;
            }
            catch (Exception ex)
            {
                _log.AddEntry(InitializationPhase.Network, $"Manifest update failed: {ex.Message} - using cached manifests", LogLevel.Warning);
                _errors.Add(new InitializationError
                {
                    Phase = InitializationPhase.Network,
                    ServiceName = "ManifestUpdate",
                    Message = ex.Message,
                    Exception = ex,
                    IsCritical = false
                });
                // Queue for retry
                _failedOperations.Add(async ct => await _updateService!.UpdateManifests(ct));
                return false;
            }
        }

        /// <summary>
        /// Initializes the ThumbnailSyncService.
        /// </summary>
        private async Task<bool> InitializeThumbnailSyncServiceAsync(CancellationToken cancellationToken)
        {
            try
            {
                _state.StatusMessage = "Initializing thumbnail service...";
                _log.AddEntry(InitializationPhase.Network, "Initializing ThumbnailSyncService");

                _thumbnailSyncService = new ThumbnailSyncService();

                using var timeoutCts = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
                timeoutCts.CancelAfter(_config.NetworkTimeout);

                await _thumbnailSyncService.InitializeAsync(timeoutCts.Token);

                _log.AddEntry(InitializationPhase.Network, "ThumbnailSyncService initialized successfully");
                return true;
            }
            catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
            {
                _log.AddEntry(InitializationPhase.Network, "ThumbnailSyncService initialization cancelled", LogLevel.Warning);
                throw;
            }
            catch (OperationCanceledException)
            {
                _log.AddEntry(InitializationPhase.Network, "ThumbnailSyncService initialization timed out", LogLevel.Warning);
                _errors.Add(new InitializationError
                {
                    Phase = InitializationPhase.Network,
                    ServiceName = nameof(ThumbnailSyncService),
                    Message = "Initialization timed out",
                    Exception = null,
                    IsCritical = false
                });
                return false;
            }
            catch (Exception ex)
            {
                _log.AddEntry(InitializationPhase.Network, $"ThumbnailSyncService failed: {ex.Message}", LogLevel.Error);
                _errors.Add(new InitializationError
                {
                    Phase = InitializationPhase.Network,
                    ServiceName = nameof(ThumbnailSyncService),
                    Message = ex.Message,
                    Exception = ex,
                    IsCritical = false
                });
                return false;
            }
        }

        /// <summary>
        /// Syncs missing thumbnails for all supported games.
        /// </summary>
        private async Task<bool> SyncThumbnailsAsync(CancellationToken cancellationToken)
        {
            try
            {
                _state.StatusMessage = "Syncing game thumbnails...";
                _log.AddEntry(InitializationPhase.Network, "Syncing thumbnails");

                // Get the list of games from GameDatabase
                var games = GameDatabase.SupportedGames.Values
                    .Select(config => new Models.Game { Name = config.game_name })
                    .ToList();

                if (games.Count == 0)
                {
                    _log.AddEntry(InitializationPhase.Network, "No games to sync thumbnails for");
                    return true;
                }

                using var timeoutCts = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
                // Allow more time for thumbnail sync as it may download multiple files
                timeoutCts.CancelAfter(TimeSpan.FromSeconds(30));

                var synced = await _thumbnailSyncService!.SyncMissingThumbnailsAsync(games, timeoutCts.Token);

                if (synced)
                {
                    _log.AddEntry(InitializationPhase.Network, "Thumbnails synced successfully");
                }
                else
                {
                    _log.AddEntry(InitializationPhase.Network, "No thumbnails needed syncing or sync completed with no changes");
                }

                return true;
            }
            catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
            {
                _log.AddEntry(InitializationPhase.Network, "Thumbnail sync cancelled", LogLevel.Warning);
                throw;
            }
            catch (OperationCanceledException)
            {
                _log.AddEntry(InitializationPhase.Network, "Thumbnail sync timed out - continuing with existing thumbnails", LogLevel.Warning);
                // Queue for retry - capture the games list
                var gamesToSync = GameDatabase.SupportedGames.Values
                    .Select(config => new Models.Game { Name = config.game_name })
                    .ToList();
                _failedOperations.Add(async ct => await _thumbnailSyncService!.SyncMissingThumbnailsAsync(gamesToSync, ct));
                return false;
            }
            catch (Exception ex)
            {
                _log.AddEntry(InitializationPhase.Network, $"Thumbnail sync failed: {ex.Message} - continuing with existing thumbnails", LogLevel.Warning);
                _errors.Add(new InitializationError
                {
                    Phase = InitializationPhase.Network,
                    ServiceName = "ThumbnailSync",
                    Message = ex.Message,
                    Exception = ex,
                    IsCritical = false
                });
                // Queue for retry
                var gamesToSync = GameDatabase.SupportedGames.Values
                    .Select(config => new Models.Game { Name = config.game_name })
                    .ToList();
                _failedOperations.Add(async ct => await _thumbnailSyncService!.SyncMissingThumbnailsAsync(gamesToSync, ct));
                return false;
            }
        }

        /// <summary>
        /// Executes the UI phase: MainViewModel creation.
        /// UI phase failures are critical - the app cannot function without the MainViewModel.
        /// </summary>
        private async Task<bool> ExecuteUIPhaseAsync(CancellationToken cancellationToken)
        {
            _state.CurrentPhase = InitializationPhase.UI;
            _state.StatusMessage = "Preparing user interface...";
            _state.ProgressPercentage = 75;
            _log.AddEntry(InitializationPhase.UI, "Starting UI phase");

            // Create MainViewModel
            if (!await CreateMainViewModelAsync(cancellationToken))
            {
                _state.SetError("Failed to create main view model. Cannot continue.");
                return false;
            }
            _state.ProgressPercentage = 90;

            _log.AddEntry(InitializationPhase.UI, "UI phase completed successfully");
            return true;
        }

        /// <summary>
        /// Creates the MainViewModel using the factory delegate.
        /// Since MainViewModel has WinUI dependencies (DispatcherQueue, DispatcherTimer),
        /// it must be created via a factory provided by App.xaml.cs.
        /// </summary>
        private async Task<bool> CreateMainViewModelAsync(CancellationToken cancellationToken)
        {
            try
            {
                cancellationToken.ThrowIfCancellationRequested();

                _state.StatusMessage = "Creating main view model...";
                _log.AddEntry(InitializationPhase.UI, "Creating MainViewModel");

                if (MainViewModelFactory == null)
                {
                    _log.AddEntry(InitializationPhase.UI, "MainViewModelFactory not set - skipping MainViewModel creation", LogLevel.Warning);
                    // This is not a failure - the factory may not be set in test scenarios
                    // or when the caller wants to create the MainViewModel themselves
                    return true;
                }

                // MainViewModel must be created on the UI thread due to DispatcherTimer dependency.
                // The factory is called directly (not in Task.Run) because the caller (App.xaml.cs)
                // is already on the UI thread when InitializeAsync is awaited.
                // We use await Task.Yield() to ensure we're not blocking the UI thread during
                // the async initialization flow.
                await Task.Yield();
                
                _mainViewModel = MainViewModelFactory();

                if (_mainViewModel == null)
                {
                    _log.AddEntry(InitializationPhase.UI, "MainViewModelFactory returned null", LogLevel.Error);
                    _errors.Add(new InitializationError
                    {
                        Phase = InitializationPhase.UI,
                        ServiceName = nameof(MainViewModel),
                        Message = "Factory returned null MainViewModel",
                        Exception = null,
                        IsCritical = true
                    });
                    return false;
                }

                _log.AddEntry(InitializationPhase.UI, "MainViewModel created successfully");
                return true;
            }
            catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
            {
                _log.AddEntry(InitializationPhase.UI, "MainViewModel creation cancelled", LogLevel.Warning);
                throw;
            }
            catch (Exception ex)
            {
                _log.AddEntry(InitializationPhase.UI, $"MainViewModel creation failed: {ex.Message}", LogLevel.Error);
                _errors.Add(new InitializationError
                {
                    Phase = InitializationPhase.UI,
                    ServiceName = nameof(MainViewModel),
                    Message = ex.Message,
                    Exception = ex,
                    IsCritical = true
                });
                return false;
            }
        }

        /// <summary>
        /// Marks first-time initialization as complete by ensuring the preferences file exists.
        /// This ensures subsequent launches will not be detected as first-time users.
        /// </summary>
        private void MarkFirstTimeInitializationComplete()
        {
            if (!_isFirstTimeUser)
            {
                return;
            }

            try
            {
                var preferencesPath = Path.Combine(PathService.GetDataPath(), "preferences.json");
                
                // If preferences file doesn't exist, create a default one
                if (!File.Exists(preferencesPath))
                {
                    // Use DataPersistenceService to create default preferences
                    if (_dataPersistenceService != null)
                    {
                        var defaultPreferences = new Models.UserPreferences();
                        _dataPersistenceService.SaveData("preferences.json", defaultPreferences);
                        _log.AddEntry(InitializationPhase.UI, "Created default preferences file for first-time user");
                    }
                    else
                    {
                        _log.AddEntry(InitializationPhase.UI, "Cannot create preferences file - DataPersistenceService not available", LogLevel.Warning);
                    }
                }

                _log.AddEntry(InitializationPhase.Complete, "First-time initialization marked as complete");
            }
            catch (Exception ex)
            {
                _log.AddEntry(InitializationPhase.Complete, $"Error marking first-time initialization complete: {ex.Message}", LogLevel.Warning);
                // This is not a critical error - the app can still function
            }
        }

        /// <summary>
        /// Retries any operations that failed during the initial initialization.
        /// </summary>
        public async Task RetryFailedOperationsAsync()
        {
            if (_failedOperations.Count == 0)
            {
                _log.AddEntry(_state.CurrentPhase, "No failed operations to retry");
                return;
            }

            _log.AddEntry(_state.CurrentPhase, $"Retrying {_failedOperations.Count} failed operations");

            var operationsToRetry = new List<Func<CancellationToken, Task>>(_failedOperations);
            _failedOperations.Clear();

            foreach (var operation in operationsToRetry)
            {
                try
                {
                    using var cts = new CancellationTokenSource(_config.NetworkTimeout);
                    await operation(cts.Token);
                }
                catch (Exception ex)
                {
                    _log.AddEntry(_state.CurrentPhase, $"Retry failed: {ex.Message}", LogLevel.Warning);
                    _failedOperations.Add(operation);
                }
            }
        }

        /// <summary>
        /// Resets the initializer state for a fresh initialization attempt.
        /// </summary>
        public void Reset()
        {
            _state.Reset();
            _errors.Clear();
            _failedOperations.Clear();
            _isInitialized = false;
            _dataPersistenceService = null;
            _gameDataService = null;
            _configService = null;
            _updateService = null;
            _thumbnailSyncService = null;
            _mainViewModel = null;
            _log.AddEntry(InitializationPhase.NotStarted, "Initializer reset");
        }

        /// <summary>
        /// Creates a success result with timing information.
        /// </summary>
        private InitializationResult CreateSuccessResult()
        {
            return new InitializationResult
            {
                Success = true,
                IsOfflineMode = _state.IsOfflineMode,
                Errors = new List<InitializationError>(_errors),
                Duration = DateTime.Now - _startTime
            };
        }

        /// <summary>
        /// Creates a failure result with timing information.
        /// </summary>
        private InitializationResult CreateFailureResult()
        {
            _state.CurrentPhase = InitializationPhase.Failed;
            _log.MarkComplete();

            return new InitializationResult
            {
                Success = false,
                IsOfflineMode = _state.IsOfflineMode,
                Errors = new List<InitializationError>(_errors),
                Duration = DateTime.Now - _startTime
            };
        }

        /// <summary>
        /// Gets the initialization log for diagnostics.
        /// </summary>
        public InitializationLog Log => _log;
    }
}
