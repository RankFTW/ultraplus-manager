using System;
using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Runtime.CompilerServices;
using UltraPlusModManager.Models;

namespace UltraPlusModManager.Services
{
    public class GameStatusService
    {
        public void UpdateGameStatus(Game game)
        {
            if (game?.Status == null) return;
            
            var newIsRunning = false;
            var newHasActiveExtensions = false;
            var newIsUltraPlusMissing = false;
            
            // Check if game process is running
            var executablePath = game.GetExecutablePath();
            if (!string.IsNullOrEmpty(executablePath))
            {
                var executableName = Path.GetFileNameWithoutExtension(executablePath);
                var processes = Process.GetProcessesByName(executableName);
                newIsRunning = processes.Length > 0;
                
                // If running and extensions not yet detected, check UE4SS log
                if (newIsRunning && !game.Status.HasActiveExtensions)
                {
                    var process = processes.FirstOrDefault();
                    newHasActiveExtensions = CheckUE4SSLog(game, process?.StartTime);
                }
                else if (newIsRunning)
                {
                    newHasActiveExtensions = game.Status.HasActiveExtensions;
                }

                newIsUltraPlusMissing = newIsRunning &&
                    !newHasActiveExtensions &&
                    !string.IsNullOrEmpty(game.CachedUE4SSPath) &&
                    Directory.Exists(game.CachedUE4SSPath);
            }
            
            // Only update if values changed
            if (game.Status.IsRunning != newIsRunning)
                game.Status.IsRunning = newIsRunning;
            if (game.Status.HasActiveExtensions != newHasActiveExtensions)
                game.Status.HasActiveExtensions = newHasActiveExtensions;
            if (game.Status.IsUltraPlusMissing != newIsUltraPlusMissing)
                game.Status.IsUltraPlusMissing = newIsUltraPlusMissing;
        }
        
        private bool CheckUE4SSLog(Game game, DateTime? processStartTime)
        {
            try
            {
                if (string.IsNullOrEmpty(game.CachedUE4SSPath)) return false;
                
                var logPath = Path.Combine(game.CachedUE4SSPath, "ue4ss.log");
                if (!File.Exists(logPath)) return false;
                
                var fileInfo = new FileInfo(logPath);
                
                // Check if log was modified after process started
                if (processStartTime.HasValue && fileInfo.LastWriteTime < processStartTime.Value)
                    return false;
                
                using var stream = new FileStream(logPath, FileMode.Open, FileAccess.Read, FileShare.ReadWrite);
                using var reader = new StreamReader(stream);
                var logContent = reader.ReadToEnd();
                return logContent.Contains("[UltraExtensions]");
            }
            catch
            {
                return false;
            }
        }
    }
    
    public class GameStatus : INotifyPropertyChanged
    {
        private bool _isRunning;
        private bool _hasActiveExtensions;
        private bool _isUltraPlusMissing;
        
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
                    IsUltraPlusMissing);
            }
        }
        
        public string StatusColor
        {
            get
            {
                return GameStatusTextPolicy.GetStatusColor(
                    IsRunning,
                    IsUltraPlusMissing);
            }
        }
        
        public event PropertyChangedEventHandler PropertyChanged;
        
        protected virtual void OnPropertyChanged([CallerMemberName] string propertyName = null)
        {
            PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(propertyName));
        }
    }
}