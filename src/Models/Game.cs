using System.Collections.Generic;
using System.ComponentModel;
using System.Linq;
using System.Runtime.CompilerServices;
using System;
using Microsoft.UI.Xaml;
using UltraPlusModManager.Services;

namespace UltraPlusModManager.Models
{
    public class Game : INotifyPropertyChanged
    {
        public string Name { get; set; }
        public string DisplayName { get; set; }
        public string Path { get; set; }
        public string Platform { get; set; } // Steam, GamePass
        public string Version { get; set; }
        public bool IsInstalled { get; set; }
        public string SteamAppId { get; set; }
        private bool _hasUltraPlus;
        private bool _hasUltraPlusPak;
        private bool _hasUltraPlusUE4SS;
        
        public bool HasUltraPlus 
        { 
            get => _hasUltraPlus; 
            set 
            { 
                if (_hasUltraPlus != value)
                {
                    _hasUltraPlus = value; 
                    OnPropertyChanged();
                    OnPropertyChanged(nameof(UltraPlusVersion));
                    OnPropertyChanged(nameof(HasNoUltraPlus));
                }
            } 
        }
        
        public bool HasUltraPlusPak 
        { 
            get => _hasUltraPlusPak; 
            set 
            { 
                if (_hasUltraPlusPak != value)
                {
                    _hasUltraPlusPak = value; 
                    OnPropertyChanged(); 
                }
            } 
        }
        
        public bool HasUltraPlusUE4SS 
        { 
            get => _hasUltraPlusUE4SS; 
            set 
            { 
                if (_hasUltraPlusUE4SS != value)
                {
                    _hasUltraPlusUE4SS = value; 
                    OnPropertyChanged(); 
                }
            } 
        }
        private string _thumbnailPath;
        public string ThumbnailPath 
        { 
            get => _thumbnailPath; 
            set 
            { 
                _thumbnailPath = value; 
                OnPropertyChanged(); 
            } 
        }
        public GameConfig Config { get; set; }
        public string CachedUE4SSPath { get; set; }
        public string CachedExecutablePath { get; set; }
        private GameStatus _status = new GameStatus();
        public GameStatus Status 
        { 
            get => _status; 
            set 
            { 
                _status = value; 
                OnPropertyChanged(); 
            } 
        }
        
        public string UltraPlusVersion => HasUltraPlus ? GetUltraPlusVersion() : "Not Installed";
        public string AvailableVersion { get; set; }
        public bool HasVersionMismatch => HasUltraPlus && !string.IsNullOrEmpty(AvailableVersion) && IsNewerVersion(AvailableVersion, UltraPlusVersion);
        public Visibility HasNoUltraPlus => !HasUltraPlus ? Visibility.Visible : Visibility.Collapsed;
        public string NexusUrl => Config?.nexus_url;
        public string WikiUrl => Config?.wiki_url;
        public bool HasNexusUrl => !string.IsNullOrEmpty(NexusUrl);
        public bool HasWikiUrl => !string.IsNullOrEmpty(WikiUrl);
        
        public void UpdateStatus()
        {
            var statusService = new GameStatusService();
            statusService.UpdateGameStatus(this);
        }
        
        public void UpdateUltraPlusStatus(bool hasPak, bool hasUE4SS)
        {
            var newHasUltraPlus = hasPak || hasUE4SS;
            
            if (_hasUltraPlus != newHasUltraPlus || _hasUltraPlusPak != hasPak || _hasUltraPlusUE4SS != hasUE4SS)
            {
                _hasUltraPlus = newHasUltraPlus;
                _hasUltraPlusPak = hasPak;
                _hasUltraPlusUE4SS = hasUE4SS;
                
                // Only notify the main property that UI binds to
                OnPropertyChanged(nameof(HasUltraPlus));
            }
        }
        
        public event PropertyChangedEventHandler PropertyChanged;
        
        protected virtual void OnPropertyChanged([CallerMemberName] string propertyName = null)
        {
            PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(propertyName));
        }
        
        public string GetExecutablePath()
        {
            return GamePathService.GetExecutablePath(this);
        }
        
        public string GetConfigPath()
        {
            return GamePathService.GetConfigPath(this);
        }
        
        public string GetUltraPlusVersion()
        {
            var configPath = GetConfigPath();
            if (configPath != null)
            {
                var configDir = System.IO.Path.GetDirectoryName(configPath);
                var versionFile = System.IO.Path.Combine(configDir, "UltraPlus_version.txt");
                if (System.IO.File.Exists(versionFile))
                {
                    try
                    {
                        return System.IO.File.ReadAllText(versionFile).Trim();
                    }
                    catch { }
                }
            }
            return "Unknown";
        }
        
        public string FindWinFolder()
        {
            return GamePathService.FindWinFolder(this);
        }
        
        private static bool IsNewerVersion(string available, string installed)
        {
            available = available.Replace("-gamepass", "");
            installed = installed.Replace("-gamepass", "");
            
            var availableClean = available.TrimStart('v').Split('_')[0];
            var installedClean = installed.TrimStart('v').Split('_')[0];
            
            if (System.Version.TryParse(availableClean, out var availableVer) && 
                System.Version.TryParse(installedClean, out var installedVer))
            {
                if (availableVer != installedVer) return availableVer > installedVer;
                
                var availableSuffix = available.Contains('_') ? available.Split('_', 2)[1] : "";
                var installedSuffix = installed.Contains('_') ? installed.Split('_', 2)[1] : "";
                
                if (availableSuffix == installedSuffix) return false;
                if (string.IsNullOrEmpty(installedSuffix)) return false;
                if (string.IsNullOrEmpty(availableSuffix)) return true;
                return string.Compare(availableSuffix, installedSuffix, StringComparison.OrdinalIgnoreCase) > 0;
            }
            return available != installed;
        }
    }

    public class GameConfig
    {
        public string game_name { get; set; }
        public string full_name { get; set; }
        public string ue_game_path { get; set; }
        public string nexus_url { get; set; }
        public string wiki_url { get; set; }
        public bool gamepass { get; set; }
        public bool no_pak { get; set; }
        public bool no_ue4ss { get; set; }
        public string executable_name { get; set; }
        public string exe_path { get; set; }
        public string gamepass_exe_path { get; set; }
        public string install_folder { get; set; }
        public string gamepass_install_folder { get; set; }
        public string dlss_dll_path { get; set; }
        public List<GameAddon> addons { get; set; } = new();
    }
}