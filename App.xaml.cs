using System;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using UltraPlusModManager.Services;
using UltraPlusModManager.Services.Initialization;
using UltraPlusModManager.ViewModels;
using UltraPlusModManager.Views;

namespace UltraPlusModManager
{
    public partial class App : Application
    {
        private AppInitializer? _initializer;
        private CancellationTokenSource? _initializationCts;
        private LoadingWindow? _loadingWindow;

        public App()
        {
            this.InitializeComponent();
        }

        protected override async void OnLaunched(LaunchActivatedEventArgs args)
        {
            // Create cancellation token source for initialization
            _initializationCts = new CancellationTokenSource();

            // Create the initializer
            _initializer = new AppInitializer();

            // Set up the MainViewModel factory - runs on UI thread in AppInitializer.CreateMainViewModelAsync
            // and reuses the services initialized during startup rather than discarding them.
            // Defer initial game detection so MainWindow paints frame 1 immediately without a black screen.
            _initializer.MainViewModelFactory = () => new MainViewModel(
                _initializer.DataPersistenceService,
                _initializer.UpdateService,
                _initializer.ThumbnailSyncService,
                _initializer.ConfigService,
                deferInitialRefresh: true);

            try
            {
                // Run fast local initialization (Critical + Core + lightweight ViewModel).
                // Only show LoadingWindow if initialization takes longer than 200 ms or fails,
                // eliminating splash-window flicker on normal launches.
                var initTask = _initializer.InitializeAsync(_initializationCts.Token);
                var completedInTime = await Task.WhenAny(initTask, Task.Delay(200)) == initTask;
                if (!completedInTime)
                {
                    EnsureLoadingWindowVisible();
                }

                var result = await initTask;

                if (result.Success)
                {
                    CompleteLaunch();
                }
                else
                {
                    EnsureLoadingWindowVisible();
                    var errorDetails = _initializer.Log.ToFormattedString();
                    _loadingWindow!.SetErrorDetails(errorDetails);
                    await SaveDiagnosticLogAsync();
                }
            }
            catch (OperationCanceledException)
            {
                // User cancelled - close the app
                _loadingWindow?.Close();
                Current.Exit();
            }
            catch (Exception ex)
            {
                // Unexpected error - show in loading window
                EnsureLoadingWindowVisible();
                _initializer.State.SetError($"Unexpected error: {ex.Message}");
                _loadingWindow?.SetErrorDetails($"Exception: {ex}\n\nStack Trace:\n{ex.StackTrace}");

                await SaveDiagnosticLogAsync();
            }
        }

        private void EnsureLoadingWindowVisible()
        {
            if (_loadingWindow != null || _initializer == null) return;

            _loadingWindow = new LoadingWindow(_initializer.State);
            _loadingWindow.RetryRequested += OnRetryRequested;
            _loadingWindow.CancelRequested += OnCancelRequested;
            _loadingWindow.Activate();
        }

        private async void OnRetryRequested(object? sender, EventArgs e)
        {
            if (_initializer == null || _loadingWindow == null)
                return;

            // Reset the initializer and try again
            _initializer.Reset();
            _initializationCts?.Dispose();
            _initializationCts = new CancellationTokenSource();

            try
            {
                var result = await _initializer.InitializeAsync(_initializationCts.Token);

                if (result.Success)
                {
                    CompleteLaunch();
                }
                else
                {
                    // Update error details
                    var errorDetails = _initializer.Log.ToFormattedString();
                    _loadingWindow.SetErrorDetails(errorDetails);
                }
            }
            catch (OperationCanceledException)
            {
                // User cancelled during retry
                _loadingWindow?.Close();
                Current.Exit();
            }
            catch (Exception ex)
            {
                _initializer.State.SetError($"Retry failed: {ex.Message}");
                _loadingWindow?.SetErrorDetails($"Exception: {ex}\n\nStack Trace:\n{ex.StackTrace}");
            }
        }

        private void CompleteLaunch()
        {
            if (_initializer == null) return;

            if (_initializer.MainViewModel != null)
            {
                SharedViewModel = _initializer.MainViewModel;
            }

            MainWindow = new MainWindow();
            MainWindow.Activate();

            if (_loadingWindow != null)
            {
                var loadingToClose = _loadingWindow;
                _loadingWindow = null;
                loadingToClose.RetryRequested -= OnRetryRequested;
                loadingToClose.CancelRequested -= OnCancelRequested;

                if (MainWindow.Content is FrameworkElement rootElement && !rootElement.IsLoaded)
                {
                    RoutedEventHandler? onLoaded = null;
                    onLoaded = (_, _) =>
                    {
                        rootElement.Loaded -= onLoaded;
                        loadingToClose.Close();
                    };
                    rootElement.Loaded += onLoaded;
                }
                else
                {
                    loadingToClose.Close();
                }
            }

            _initializationCts?.Dispose();
            _initializationCts = null;

            if (_initializer.MainViewModel != null)
            {
                var vm = _initializer.MainViewModel;
                var init = _initializer;
                // Prioritize initial game list + config load before starting background HTTP/TLS tasks
                // so ThreadPool and I/O aren't starved before the first content renders.
                _ = StartPostLaunchWorkAsync(vm, init);
            }
        }

        private static async Task StartPostLaunchWorkAsync(MainViewModel vm, AppInitializer init)
        {
            var refreshTask = vm.RefreshGamesAsync(reloadGameData: false);
            await Task.WhenAny(refreshTask, Task.Delay(500));

            _ = init.RunDeferredNetworkSyncAsync();
            _ = vm.InitializeAsync();
        }

        private void OnCancelRequested(object? sender, EventArgs e)
        {
            // Cancel initialization and exit
            _initializationCts?.Cancel();
            _loadingWindow?.Close();
            Current.Exit();
        }

        private async Task SaveDiagnosticLogAsync()
        {
            if (_initializer == null)
                return;

            try
            {
                var logPath = System.IO.Path.Combine(
                    PathService.GetDataPath(),
                    $"initialization_log_{DateTime.Now:yyyyMMdd_HHmmss}.txt");
                await _initializer.Log.SaveToFileAsync(logPath);
            }
            catch
            {
                // Ignore log save failures
            }
        }

        public static Window? MainWindow { get; private set; }
        public static MainViewModel? SharedViewModel { get; set; }
    }
}
