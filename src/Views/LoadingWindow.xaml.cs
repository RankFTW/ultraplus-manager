using System;
using System.ComponentModel;
using System.Runtime.CompilerServices;
using Microsoft.UI.Dispatching;
using Microsoft.UI.Xaml;
using UltraPlusModManager.Services.Initialization;
using Windows.ApplicationModel.DataTransfer;
using WinRT.Interop;

namespace UltraPlusModManager.Views
{
    /// <summary>
    /// Loading window displayed during application initialization.
    /// Binds to InitializationState to show progress, status messages, and phase information.
    /// Includes timeout warning, retry functionality, and error details with copy-to-clipboard.
    /// </summary>
    public sealed partial class LoadingWindow : Window, INotifyPropertyChanged
    {
        private readonly DispatcherTimer _timeoutTimer;
        private readonly TimeSpan _timeoutDuration = TimeSpan.FromSeconds(30);
        private bool _isTimeoutWarningVisible;
        private bool _hasAppliedDpiAwareSize;
        private string _errorDetails = string.Empty;

        /// <summary>
        /// Gets the initialization state that this window is bound to.
        /// </summary>
        public InitializationState State { get; }

        /// <summary>
        /// Gets or sets the detailed error information for display and clipboard copy.
        /// </summary>
        public string ErrorDetails
        {
            get => _errorDetails;
            set
            {
                if (_errorDetails != value)
                {
                    _errorDetails = value ?? string.Empty;
                    OnPropertyChanged();
                }
            }
        }

        /// <summary>
        /// Gets whether the timeout warning banner is visible.
        /// </summary>
        public bool IsTimeoutWarningVisible
        {
            get => _isTimeoutWarningVisible;
            private set
            {
                if (_isTimeoutWarningVisible != value)
                {
                    _isTimeoutWarningVisible = value;
                    OnPropertyChanged();
                    UpdateTimeoutWarningVisibility();
                }
            }
        }

        /// <summary>
        /// Event raised when the user requests to retry initialization.
        /// </summary>
        public event EventHandler? RetryRequested;

        /// <summary>
        /// Event raised when the user requests to cancel initialization.
        /// </summary>
        public event EventHandler? CancelRequested;

        /// <summary>
        /// Event for property change notifications.
        /// </summary>
        public event PropertyChangedEventHandler? PropertyChanged;

        /// <summary>
        /// Creates a new LoadingWindow bound to the specified initialization state.
        /// </summary>
        /// <param name="state">The initialization state to display progress for.</param>
        public LoadingWindow(InitializationState state)
        {
            State = state;
            this.InitializeComponent();
            ContentRoot.Loaded += ContentRoot_Loaded;
            
            ConfigureWindow();
            
            // Initialize and start the timeout timer
            _timeoutTimer = new DispatcherTimer
            {
                Interval = _timeoutDuration
            };
            _timeoutTimer.Tick += OnTimeoutTimerTick;
            
            // Subscribe to state changes to manage timer and error details
            State.PropertyChanged += OnStatePropertyChanged;
            this.Closed += LoadingWindow_Closed;
            
            // Start the timeout timer
            StartTimeoutTimer();
        }

        private void LoadingWindow_Closed(object sender, WindowEventArgs args)
        {
            this.Closed -= LoadingWindow_Closed;
            ContentRoot.Loaded -= ContentRoot_Loaded;
            _timeoutTimer.Stop();
            _timeoutTimer.Tick -= OnTimeoutTimerTick;
            State.PropertyChanged -= OnStatePropertyChanged;

            if (State.CurrentPhase != InitializationPhase.Complete)
            {
                CancelRequested?.Invoke(this, EventArgs.Empty);
            }
        }

        /// <summary>
        /// Starts the timeout timer for initialization warning.
        /// </summary>
        public void StartTimeoutTimer()
        {
            IsTimeoutWarningVisible = false;
            _timeoutTimer.Stop();
            _timeoutTimer.Start();
        }

        /// <summary>
        /// Stops the timeout timer.
        /// </summary>
        public void StopTimeoutTimer()
        {
            _timeoutTimer.Stop();
        }

        /// <summary>
        /// Resets the timeout timer (e.g., when retrying).
        /// </summary>
        public void ResetTimeoutTimer()
        {
            IsTimeoutWarningVisible = false;
            _timeoutTimer.Stop();
            _timeoutTimer.Start();
        }

        /// <summary>
        /// Sets the detailed error information for display.
        /// </summary>
        /// <param name="details">The error details string.</param>
        public void SetErrorDetails(string details)
        {
            ErrorDetails = details;
        }

        /// <summary>
        /// Handles the timeout timer tick event.
        /// </summary>
        private void OnTimeoutTimerTick(object? sender, object e)
        {
            _timeoutTimer.Stop();
            
            // Only show timeout warning if still loading
            if (State.IsLoading)
            {
                IsTimeoutWarningVisible = true;
            }
        }

        /// <summary>
        /// Handles state property changes.
        /// </summary>
        private void OnStatePropertyChanged(object? sender, PropertyChangedEventArgs e)
        {
            switch (e.PropertyName)
            {
                case nameof(InitializationState.CurrentPhase):
                    // Stop timer and hide warning when initialization completes or fails
                    if (State.CurrentPhase == InitializationPhase.Complete || 
                        State.CurrentPhase == InitializationPhase.Failed)
                    {
                        StopTimeoutTimer();
                        IsTimeoutWarningVisible = false;
                    }
                    break;
                    
                case nameof(InitializationState.HasError):
                    // When error occurs, stop the timer
                    if (State.HasError)
                    {
                        StopTimeoutTimer();
                        IsTimeoutWarningVisible = false;
                    }
                    break;
            }
        }

        /// <summary>
        /// Updates the visibility of the timeout warning banner.
        /// </summary>
        private void UpdateTimeoutWarningVisibility()
        {
            if (TimeoutWarningBanner != null)
            {
                TimeoutWarningBanner.Visibility = _isTimeoutWarningVisible 
                    ? Visibility.Visible 
                    : Visibility.Collapsed;
            }
        }

        /// <summary>
        /// Handles the Retry button click.
        /// </summary>
        private void RetryButton_Click(object sender, RoutedEventArgs e)
        {
            // Reset the timeout timer for the retry attempt
            ResetTimeoutTimer();
            
            // Raise the retry event
            RetryRequested?.Invoke(this, EventArgs.Empty);
        }

        /// <summary>
        /// Handles the Cancel button click.
        /// </summary>
        private void CancelButton_Click(object sender, RoutedEventArgs e)
        {
            StopTimeoutTimer();
            CancelRequested?.Invoke(this, EventArgs.Empty);
        }

        /// <summary>
        /// Handles the Copy Error button click.
        /// Copies error details to the clipboard.
        /// </summary>
        private void CopyErrorButton_Click(object sender, RoutedEventArgs e)
        {
            CopyErrorToClipboard();
        }

        /// <summary>
        /// Copies the current error details to the system clipboard.
        /// </summary>
        public void CopyErrorToClipboard()
        {
            try
            {
                var errorText = BuildErrorClipboardText();
                
                var dataPackage = new DataPackage();
                dataPackage.SetText(errorText);
                Clipboard.SetContent(dataPackage);
            }
            catch
            {
                // Silently fail if clipboard operation fails
            }
        }

        /// <summary>
        /// Builds the error text for clipboard copy.
        /// </summary>
        private string BuildErrorClipboardText()
        {
            var lines = new System.Collections.Generic.List<string>
            {
                "=== Ultra+ Manager Initialization Error ===",
                $"Time: {DateTime.Now:yyyy-MM-dd HH:mm:ss}",
                $"Phase: {GetPhaseDisplayText(State.CurrentPhase)}",
                $"Error: {State.ErrorMessage}",
                "",
                "=== Details ==="
            };

            if (!string.IsNullOrEmpty(ErrorDetails))
            {
                lines.Add(ErrorDetails);
            }
            else
            {
                lines.Add("No additional details available.");
            }

            return string.Join(Environment.NewLine, lines);
        }

        /// <summary>
        /// Configures the window appearance and size.
        /// </summary>
        private void ConfigureWindow()
        {
            // Set window title
            this.Title = "Ultra+ Manager - Loading";
            
            // Disable extending content into title bar for consistent appearance
            this.ExtendsContentIntoTitleBar = false;
            
            try
            {
                // Set window icon
                this.AppWindow.SetIcon("Assets/Icon/U_LOGO_3.ico");
                
                // Apply dark theme to titlebar
                var titleBar = this.AppWindow.TitleBar;
                titleBar.ForegroundColor = Windows.UI.Color.FromArgb(255, 255, 255, 255);
                titleBar.BackgroundColor = Windows.UI.Color.FromArgb(255, 32, 32, 32);
                titleBar.ButtonForegroundColor = Windows.UI.Color.FromArgb(255, 255, 255, 255);
                titleBar.ButtonBackgroundColor = Windows.UI.Color.FromArgb(255, 32, 32, 32);
                titleBar.ButtonHoverBackgroundColor = Windows.UI.Color.FromArgb(255, 64, 64, 64);
                titleBar.ButtonPressedBackgroundColor = Windows.UI.Color.FromArgb(255, 96, 96, 96);
                
            }
            catch
            {
                // Continue without window customization if AppWindow operations fail
            }
        }

        private void ContentRoot_Loaded(object sender, RoutedEventArgs e)
        {
            if (_hasAppliedDpiAwareSize)
                return;

            _hasAppliedDpiAwareSize = true;

            try
            {
                const double targetWidthInDips = 520;
                const double targetHeightInDips = 520;
                const double workAreaUsage = 0.9;

                var rasterizationScale = ContentRoot.XamlRoot?.RasterizationScale ?? 1.0;
                var displayArea = Microsoft.UI.Windowing.DisplayArea.GetFromWindowId(
                    AppWindow.Id,
                    Microsoft.UI.Windowing.DisplayAreaFallback.Primary);
                var workArea = displayArea.WorkArea;

                var targetWidth = (int)System.Math.Round(targetWidthInDips * rasterizationScale);
                var targetHeight = (int)System.Math.Round(targetHeightInDips * rasterizationScale);
                var maximumWidth = (int)System.Math.Floor(workArea.Width * workAreaUsage);
                var maximumHeight = (int)System.Math.Floor(workArea.Height * workAreaUsage);

                AppWindow.Resize(new Windows.Graphics.SizeInt32(
                    System.Math.Min(targetWidth, maximumWidth),
                    System.Math.Min(targetHeight, maximumHeight)));
                CenterOnScreen();
            }
            catch
            {
                // Keep the system-provided size if display or DPI information is unavailable.
            }
        }

        /// <summary>
        /// Centers the window on the primary display.
        /// </summary>
        private void CenterOnScreen()
        {
            try
            {
                var displayArea = Microsoft.UI.Windowing.DisplayArea.GetFromWindowId(
                    this.AppWindow.Id, 
                    Microsoft.UI.Windowing.DisplayAreaFallback.Primary);
                
                var workArea = displayArea.WorkArea;
                var windowSize = this.AppWindow.Size;
                
                var x = (workArea.Width - windowSize.Width) / 2 + workArea.X;
                var y = (workArea.Height - windowSize.Height) / 2 + workArea.Y;
                
                this.AppWindow.Move(new Windows.Graphics.PointInt32(x, y));
            }
            catch
            {
                // Ignore centering errors
            }
        }

        /// <summary>
        /// Converts the initialization phase to a user-friendly display text.
        /// </summary>
        /// <param name="phase">The current initialization phase.</param>
        /// <returns>A human-readable description of the phase.</returns>
        public string GetPhaseDisplayText(InitializationPhase phase)
        {
            return phase switch
            {
                InitializationPhase.NotStarted => "Preparing...",
                InitializationPhase.Critical => "Initializing Core Services",
                InitializationPhase.Core => "Loading Game Data",
                InitializationPhase.Network => "Checking for Updates",
                InitializationPhase.UI => "Preparing Interface",
                InitializationPhase.Complete => "Ready",
                InitializationPhase.Failed => "Initialization Failed",
                _ => "Loading..."
            };
        }

        /// <summary>
        /// Formats the progress percentage for display.
        /// </summary>
        /// <param name="percentage">The progress percentage (0-100).</param>
        /// <returns>A formatted progress string.</returns>
        public string GetProgressText(double percentage)
        {
            return $"{percentage:F0}%";
        }

        /// <summary>
        /// Raises the PropertyChanged event.
        /// </summary>
        private void OnPropertyChanged([CallerMemberName] string? propertyName = null)
        {
            PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(propertyName));
        }
    }
}
