using System.ComponentModel;
using System.Runtime.CompilerServices;

namespace UltraPlusModManager.Services.Initialization
{
    /// <summary>
    /// Observable state class for tracking initialization progress.
    /// Implements INotifyPropertyChanged for UI binding during the loading screen.
    /// </summary>
    public class InitializationState : INotifyPropertyChanged
    {
        private InitializationPhase _currentPhase = InitializationPhase.NotStarted;
        private double _progressPercentage;
        private string _statusMessage = string.Empty;
        private bool _isLoading;
        private bool _hasError;
        private string _errorMessage = string.Empty;
        private bool _isOfflineMode;

        /// <summary>
        /// Gets or sets the current initialization phase.
        /// </summary>
        public InitializationPhase CurrentPhase
        {
            get => _currentPhase;
            set
            {
                if (_currentPhase != value)
                {
                    _currentPhase = value;
                    OnPropertyChanged();
                    // Update IsLoading based on phase
                    IsLoading = value != InitializationPhase.NotStarted && 
                                value != InitializationPhase.Complete && 
                                value != InitializationPhase.Failed;
                }
            }
        }

        /// <summary>
        /// Gets or sets the progress percentage (0-100).
        /// Progress should increase monotonically during initialization.
        /// </summary>
        public double ProgressPercentage
        {
            get => _progressPercentage;
            set
            {
                if (_progressPercentage != value)
                {
                    _progressPercentage = value;
                    OnPropertyChanged();
                }
            }
        }

        /// <summary>
        /// Gets or sets the current status message displayed to the user.
        /// </summary>
        public string StatusMessage
        {
            get => _statusMessage;
            set
            {
                if (_statusMessage != value)
                {
                    _statusMessage = value ?? string.Empty;
                    OnPropertyChanged();
                }
            }
        }

        /// <summary>
        /// Gets or sets whether initialization is currently in progress.
        /// </summary>
        public bool IsLoading
        {
            get => _isLoading;
            set
            {
                if (_isLoading != value)
                {
                    _isLoading = value;
                    OnPropertyChanged();
                }
            }
        }

        /// <summary>
        /// Gets or sets whether an error has occurred during initialization.
        /// </summary>
        public bool HasError
        {
            get => _hasError;
            set
            {
                if (_hasError != value)
                {
                    _hasError = value;
                    OnPropertyChanged();
                }
            }
        }

        /// <summary>
        /// Gets or sets the error message when HasError is true.
        /// </summary>
        public string ErrorMessage
        {
            get => _errorMessage;
            set
            {
                if (_errorMessage != value)
                {
                    _errorMessage = value ?? string.Empty;
                    OnPropertyChanged();
                }
            }
        }

        /// <summary>
        /// Gets or sets whether the application is operating in offline mode
        /// due to network failures during initialization.
        /// </summary>
        public bool IsOfflineMode
        {
            get => _isOfflineMode;
            set
            {
                if (_isOfflineMode != value)
                {
                    _isOfflineMode = value;
                    OnPropertyChanged();
                }
            }
        }

        /// <summary>
        /// Sets the state to indicate an error occurred.
        /// </summary>
        /// <param name="message">The error message to display.</param>
        public void SetError(string message)
        {
            HasError = true;
            ErrorMessage = message;
            CurrentPhase = InitializationPhase.Failed;
        }

        /// <summary>
        /// Clears any error state.
        /// </summary>
        public void ClearError()
        {
            HasError = false;
            ErrorMessage = string.Empty;
        }

        /// <summary>
        /// Resets the state to initial values for retry scenarios.
        /// </summary>
        public void Reset()
        {
            CurrentPhase = InitializationPhase.NotStarted;
            ProgressPercentage = 0;
            StatusMessage = string.Empty;
            IsLoading = false;
            HasError = false;
            ErrorMessage = string.Empty;
            IsOfflineMode = false;
        }

        public event PropertyChangedEventHandler? PropertyChanged;

        protected virtual void OnPropertyChanged([CallerMemberName] string? propertyName = null)
        {
            PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(propertyName));
        }
    }
}
