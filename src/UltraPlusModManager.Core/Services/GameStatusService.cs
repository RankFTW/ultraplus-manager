using System;
using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Runtime.CompilerServices;
using UltraPlusModManager.Models;

namespace UltraPlusModManager.Services
{
    public readonly record struct GameStatusSnapshot(
        bool IsRunning,
        bool HasActiveExtensions,
        bool IsUltraPlusMissing,
        bool HasLogReadError);

    public class GameStatusService
    {
        private readonly IncrementalUE4SSLogReader _logReader = new IncrementalUE4SSLogReader();
        private readonly object _probeLock = new();
        private int? _processId;
        private DateTime? _processStartTime;

        public void UpdateGameStatus(Game game)
        {
            if (game?.Status == null) return;
            ApplyStatus(game, ProbeGameStatus(game));
        }

        /// <summary>
        /// Probes process and UE4SS log state without mutating UI-bound properties, so callers
        /// can safely invoke this from a background thread and apply the result on the UI thread.
        /// </summary>
        public GameStatusSnapshot ProbeGameStatus(Game game)
        {
            if (game == null) return default;

            lock (_probeLock)
            {
                var newIsRunning = false;
                var newHasActiveExtensions = false;
                var newIsUltraPlusMissing = false;
                var newHasLogReadError = false;

                // Check if game process is running
                var executablePath = game.GetExecutablePath();
                if (!string.IsNullOrEmpty(executablePath))
                {
                    var executableName = Path.GetFileNameWithoutExtension(executablePath);
                    var processes = Process.GetProcessesByName(executableName);
                    newIsRunning = processes.Length > 0;

                    try
                    {
                        var process = processes.FirstOrDefault();
                        DateTime? startTime = null;
                        if (process != null)
                        {
                            try { startTime = process.StartTime; }
                            catch (Exception ex) when (ex is Win32Exception || ex is InvalidOperationException)
                            {
                                Debug.WriteLine($"Unable to read game process start time: {ex.Message}");
                            }
                        }

                        if (_processId != process?.Id || _processStartTime != startTime)
                        {
                            _logReader.Reset();
                            _processId = process?.Id;
                            _processStartTime = startTime;
                        }
                        if (newIsRunning)
                            newHasActiveExtensions = CheckUE4SSLog(game, startTime, out newHasLogReadError);
                    }
                    finally
                    {
                        foreach (var process in processes) process.Dispose();
                    }

                    newIsUltraPlusMissing = newIsRunning &&
                        !newHasActiveExtensions &&
                        !newHasLogReadError &&
                        !string.IsNullOrEmpty(game.CachedUE4SSPath) &&
                        Directory.Exists(game.CachedUE4SSPath);
                }

                if (!newIsRunning)
                {
                    _logReader.Reset();
                    _processId = null;
                    _processStartTime = null;
                }

                return new GameStatusSnapshot(
                    newIsRunning,
                    newHasActiveExtensions,
                    newIsUltraPlusMissing,
                    newHasLogReadError);
            }
        }

        public static void ApplyStatus(Game game, GameStatusSnapshot snapshot)
        {
            if (game?.Status == null) return;

            if (game.Status.IsRunning != snapshot.IsRunning)
                game.Status.IsRunning = snapshot.IsRunning;
            if (game.Status.HasActiveExtensions != snapshot.HasActiveExtensions)
                game.Status.HasActiveExtensions = snapshot.HasActiveExtensions;
            if (game.Status.IsUltraPlusMissing != snapshot.IsUltraPlusMissing)
                game.Status.IsUltraPlusMissing = snapshot.IsUltraPlusMissing;
            if (game.Status.HasLogReadError != snapshot.HasLogReadError)
                game.Status.HasLogReadError = snapshot.HasLogReadError;
        }
        
        private bool CheckUE4SSLog(Game game, DateTime? processStartTime, out bool hasLogReadError)
        {
            hasLogReadError = false;
            try
            {
                var logPath = GamePathService.FindUE4SSLogPath(game);
                if (logPath == null)
                {
                    _logReader.Reset();
                    return false;
                }

                return _logReader.Check(logPath, processStartTime);
            }
            catch (Exception ex)
            {
                hasLogReadError = true;
                // A failed read may have consumed part of a marker; retry from a clean state.
                _logReader.Reset();
                Debug.WriteLine($"Unable to check UE4SS log: {ex.Message}");
                return false;
            }
        }
    }
    
    public class GameStatus : INotifyPropertyChanged
    {
        private bool _isRunning;
        private bool _hasActiveExtensions;
        private bool _isUltraPlusMissing;
        private bool _hasLogReadError;

        public bool HasLogReadError
        {
            get => _hasLogReadError;
            set
            {
                _hasLogReadError = value;
                OnPropertyChanged();
                OnPropertyChanged(nameof(StatusText));
                OnPropertyChanged(nameof(StatusColor));
            }
        }
        
        public bool IsRunning 
        { 
            get => _isRunning; 
            set 
            { 
                _isRunning = value; 
                OnPropertyChanged();
                OnPropertyChanged(nameof(StatusText));
                OnPropertyChanged(nameof(StatusColor));
            } 
        }
        
        public bool HasActiveExtensions 
        { 
            get => _hasActiveExtensions; 
            set 
            { 
                _hasActiveExtensions = value; 
                OnPropertyChanged();
                OnPropertyChanged(nameof(StatusText));
                OnPropertyChanged(nameof(StatusColor));
            } 
        }

        public bool IsUltraPlusMissing
        {
            get => _isUltraPlusMissing;
            set
            {
                _isUltraPlusMissing = value;
                OnPropertyChanged();
                OnPropertyChanged(nameof(StatusText));
                OnPropertyChanged(nameof(StatusColor));
            }
        }
        
        public string StatusText
        {
            get
            {
                return GameStatusTextPolicy.GetStatusText(
                    IsRunning,
                    HasActiveExtensions,
                    IsUltraPlusMissing,
                    HasLogReadError);
            }
        }
        
        public string StatusColor
        {
            get
            {
                return GameStatusTextPolicy.GetStatusColor(
                    IsRunning,
                    IsUltraPlusMissing,
                    HasLogReadError);
            }
        }
        
        public event PropertyChangedEventHandler PropertyChanged;
        
        protected virtual void OnPropertyChanged([CallerMemberName] string propertyName = null)
        {
            PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(propertyName));
        }
    }
}