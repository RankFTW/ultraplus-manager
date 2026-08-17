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

            // Set up the MainViewModel factory - must be created on UI thread
            // Since OnLaunched runs on the UI thread, we can create MainViewModel directly
            // The factory will be called from Task.Run, but we need to marshal back to UI thread
            _initializer.MainViewModelFactory = () =>
            {
                // Create MainViewModel directly - the caller (AppInitializer) handles this
                // being called from a background thread by using the result on the UI thread
                return new MainViewModel();
            };

            // Show loading window during initialization
            _loadingWindow = new LoadingWindow(_initializer.State);
            _loadingWindow.RetryRequested += OnRetryRequested;
            _loadingWindow.CancelRequested += OnCancelRequested;
            _loadingWindow.Activate();

            try
            {
                // Run initialization
                var result = await _initializer.InitializeAsync(_initializationCts.Token);

                if (result.Success)
                {
                    // Apply saved theme
                    var dataService = _initializer.DataPersistenceService ?? new DataPersistenceService();
                    var themeService = new ThemeService(dataService);
                    themeService.ApplyTheme();

                    // Make the initializer's MainViewModel available to MainPage
                    if (_initializer.MainViewModel != null)
                    {
                        SharedViewModel = _initializer.MainViewModel;
                    }

                    // Create and show main window
                    MainWindow = new MainWindow();
                    MainWindow.Activate();

                    // Close loading window
                    _loadingWindow.Close();
                    _loadingWindow = null;
                    
                    // Trigger background initialization tasks (update checks, etc.)
                    // This runs after the UI is visible and doesn't block startup
                    if (_initializer.MainViewModel != null)
                    {
                        _ = _initializer.MainViewModel.InitializeAsync();
                    }
                }
                else
                {
                    // Show error details in loading window
                    var errorDetails = _initializer.Log.ToFormattedString();
                    _loadingWindow.SetErrorDetails(errorDetails);

                    // Save diagnostic log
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
                _initializer.State.SetError($"Unexpected error: {ex.Message}");
                _loadingWindow?.SetErrorDetails($"Exception: {ex}\n\nStack Trace:\n{ex.StackTrace}");

                await SaveDiagnosticLogAsync();
            }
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
                    // Apply saved theme
                    var dataService = _initializer.DataPersistenceService ?? new DataPersistenceService();
                    var themeService = new ThemeService(dataService);
                    themeService.ApplyTheme();

                    // Make the initializer's MainViewModel available to MainPage
                    if (_initializer.MainViewModel != null)
                    {
                        SharedViewModel = _initializer.MainViewModel;
                    }

                    // Create and show main window
                    MainWindow = new MainWindow();
                    MainWindow.Activate();

                    // Close loading window
                    _loadingWindow.Close();
                    _loadingWindow = null;
                    
                    // Trigger background initialization tasks (update checks, etc.)
                    if (_initializer.MainViewModel != null)
                    {
                        _ = _initializer.MainViewModel.InitializeAsync();
                    }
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
