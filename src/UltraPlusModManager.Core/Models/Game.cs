using System.Collections.Generic;
using System.ComponentModel;
using System.Linq;
using System.Runtime.CompilerServices;
using System;
using UltraPlusModManager.Services;
using System.Text.Json.Serialization;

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
        public string EpicAppId { get; set; }
        public string ModSourceError { get; set; }
        public string ModSourceDisplay => Config?.mod_filename_prefixes?.FirstOrDefault() is string prefix &&
            (prefix == UnsupportedGameLayout.ModPrefix || prefix == UnsupportedGameLayout.UE4ModPrefix)
                ? prefix : "Automatic (game-specific)";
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
        public string CachedDlssDllPath { get; set; }
        internal bool HasSearchedDlssDll { get; set; }
        private string _cachedUltraPlusVersion;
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
        
        public string UltraPlusVersion => HasUltraPlus ? (_cachedUltraPlusVersion ??= GetUltraPlusVersion()) : "Not Installed";
        
        private string _availableVersion;
        public string AvailableVersion 
        { 
            get => _availableVersion; 
            set 
            { 
                if (_availableVersion != value)
                {
                    _availableVersion = value; 
                    OnPropertyChanged();
                    OnPropertyChanged(nameof(ShowAvailableVersion));
                    OnPropertyChanged(nameof(HasVersionMismatch));
                    OnPropertyChanged(nameof(HasUpdateAvailable));
                }
            } 
        }
        public bool HasVersionMismatch => HasUltraPlus && !string.IsNullOrEmpty(AvailableVersion) && IsNewerVersion(AvailableVersion, UltraPlusVersion);
        public bool HasNoUltraPlus => !HasUltraPlus;
        public bool ShowAvailableVersion => !string.IsNullOrEmpty(AvailableVersion) && (!HasUltraPlus || HasVersionMismatch);
        
        private bool _hasAddonUpdateAvailable;
        public bool HasAddonUpdateAvailable
        {
            get => _hasAddonUpdateAvailable;
            set
            {
                if (_hasAddonUpdateAvailable != value)
                {
                    _hasAddonUpdateAvailable = value;
                    OnPropertyChanged();
                    OnPropertyChanged(nameof(HasUpdateAvailable));
                }
            }
        }
        
        public bool HasUpdateAvailable => ShowAvailableVersion || HasAddonUpdateAvailable;
        
        public bool IsRootOnlyMod => Config?.install_root_only == true;
        
        public bool ShowPakBadge => !IsRootOnlyMod && HasUltraPlus;
        
        public bool ShowModBadge => IsRootOnlyMod && HasUltraPlus;

        public string NexusUrl => string.IsNullOrEmpty(Config?.nexus_url) ? null : Config.nexus_url;
        public string WikiUrl => string.IsNullOrEmpty(Config?.wiki_url) ? null : Config.wiki_url;
        public bool HasNexusUrl => !string.IsNullOrEmpty(NexusUrl);
        public bool HasWikiUrl => !string.IsNullOrEmpty(WikiUrl);
        public bool HasNote => !string.IsNullOrEmpty(Config?.note);

        /// <summary>
        /// True when the game's config declares a third-party mod enabler prerequisite.
        /// </summary>
        public bool RequiresModEnabler => !string.IsNullOrWhiteSpace(Config?.mod_enabler_path);

        /// <summary>
        /// True when a declared mod enabler file was found in the game install. Always false for
        /// games that declare no enabler, so it is only meaningful alongside RequiresModEnabler.
        /// </summary>
        public bool IsModEnablerInstalled => GamePathService.FindModEnablerPath(this) != null;

        /// <summary>
        /// True when the game needs a mod enabler and its file is not present yet. Touches disk,
        /// so call it from selection or status updates rather than from bindings on the hot path.
        /// </summary>
        public bool IsModEnablerMissing => RequiresModEnabler && !IsModEnablerInstalled;
        
        private readonly GameStatusService _statusService = new GameStatusService();

        public void UpdateStatus()
        {
            _statusService.UpdateGameStatus(this);
        }

        public GameStatusSnapshot ProbeStatus()
        {
            return _statusService.ProbeGameStatus(this);
        }

        public void ApplyStatus(GameStatusSnapshot snapshot)
        {
            GameStatusService.ApplyStatus(this, snapshot);
        }
        
        public void UpdateUltraPlusStatus(bool hasPak, bool hasUE4SS)
        {
            var newHasUltraPlus = hasPak || hasUE4SS;
            
            if (_hasUltraPlus != newHasUltraPlus || _hasUltraPlusPak != hasPak || _hasUltraPlusUE4SS != hasUE4SS)
            {
                _hasUltraPlus = newHasUltraPlus;
                _hasUltraPlusPak = hasPak;
                _hasUltraPlusUE4SS = hasUE4SS;
                
                OnPropertyChanged(nameof(HasUltraPlus));
                OnPropertyChanged(nameof(HasUltraPlusPak));
                OnPropertyChanged(nameof(HasUltraPlusUE4SS));
                OnPropertyChanged(nameof(HasNoUltraPlus));
                OnPropertyChanged(nameof(ShowPakBadge));
                OnPropertyChanged(nameof(ShowModBadge));
            }

            RefreshInstalledVersionState();
        }

        /// <summary>
        /// Refreshes properties derived from installation files and manifests. These sources can
        /// change without changing the Game object's stored fields, so normal setters cannot detect it.
        /// </summary>
        public void RefreshInstalledVersionState()
        {
            _cachedUltraPlusVersion = null;
            OnPropertyChanged(nameof(UltraPlusVersion));
            OnPropertyChanged(nameof(HasVersionMismatch));
            OnPropertyChanged(nameof(ShowAvailableVersion));
            OnPropertyChanged(nameof(HasUpdateAvailable));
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
            string versionFileVersion = null;
            string installRegistryVersion = null;

            var configPath = GetConfigPath();
            if (configPath != null)
            {
                var configDir = System.IO.Path.GetDirectoryName(configPath);
                if (!string.IsNullOrEmpty(configDir))
                {
                    var versionFile = System.IO.Path.Combine(configDir, "UltraPlus_version.txt");
                    if (System.IO.File.Exists(versionFile))
                    {
                        try
                        {
                            versionFileVersion = System.IO.File.ReadAllText(versionFile);
                        }
                        catch { }
                    }
                }
            }

            try
            {
                var dataService = new DataPersistenceService();
                var registry = dataService.LoadData<InstallRegistry>("install_registry.json");
                if (registry.Installations.TryGetValue(Name, out var metadata))
                {
                    installRegistryVersion = metadata.Version;
                }
            }
            catch { }

            return UltraPlusVersionResolver.Resolve(
                versionFileVersion,
                installRegistryVersion);
        }
        
        public string FindWinFolder()
        {
            return GamePathService.FindWinFolder(this);
        }
        
        private static bool IsNewerVersion(string available, string installed)
        {
            if (string.IsNullOrWhiteSpace(available) || string.IsNullOrWhiteSpace(installed))
                return false;
            if (installed.Equals("Unknown", StringComparison.OrdinalIgnoreCase) ||
                installed.Equals("Not Installed", StringComparison.OrdinalIgnoreCase))
                return false;

            available = available.Replace("-gamepass", "", StringComparison.OrdinalIgnoreCase);
            installed = installed.Replace("-gamepass", "", StringComparison.OrdinalIgnoreCase);

            var availableClean = available.TrimStart('v', 'V').Split('_')[0];
            var installedClean = installed.TrimStart('v', 'V').Split('_')[0];

            if (System.Version.TryParse(availableClean, out var availableVer) &&
                System.Version.TryParse(installedClean, out var installedVer))
            {
                var cmp = CompareNormalizedVersion(availableVer, installedVer);
                if (cmp != 0) return cmp > 0;

                var availableSuffix = available.Contains('_') ? available.Split('_', 2)[1] : "";
                var installedSuffix = installed.Contains('_') ? installed.Split('_', 2)[1] : "";

                if (string.Equals(availableSuffix, installedSuffix, StringComparison.OrdinalIgnoreCase)) return false;
                if (string.IsNullOrEmpty(installedSuffix)) return false;
                if (string.IsNullOrEmpty(availableSuffix)) return true;
                return string.Compare(availableSuffix, installedSuffix, StringComparison.OrdinalIgnoreCase) > 0;
            }
            return !string.Equals(available, installed, StringComparison.OrdinalIgnoreCase);
        }

        private static int CompareNormalizedVersion(System.Version a, System.Version b)
        {
            var cmp = a.Major.CompareTo(b.Major);
            if (cmp != 0) return cmp;
            cmp = a.Minor.CompareTo(b.Minor);
            if (cmp != 0) return cmp;
            cmp = Math.Max(0, a.Build).CompareTo(Math.Max(0, b.Build));
            if (cmp != 0) return cmp;
            return Math.Max(0, a.Revision).CompareTo(Math.Max(0, b.Revision));
        }
    }

    public class GameConfig
    {
        public string game_name { get; set; }
        public string full_name { get; set; }
        public string ue_game_path { get; set; }
        public string nexus_url { get; set; }
        public string wiki_url { get; set; }
        public string note { get; set; }
        public bool gamepass { get; set; }
        public bool no_pak { get; set; }
        public bool no_ue4ss { get; set; }
        public bool install_root_only { get; set; }
        public List<string> mod_filename_prefixes { get; set; } = new();
        public string executable_name { get; set; }
        public string exe_path { get; set; }
        public string gamepass_exe_path { get; set; }
        public string install_folder { get; set; }
        public string gamepass_install_folder { get; set; }
        public string dlss_dll_path { get; set; }

        /// <summary>Optional .bat or .cmd filename beside the executable, used instead of the normal launcher.</summary>
        public string launch_script { get; set; }

        /// <summary>
        /// Directory of the executable that loads UE4SS, relative to the install root, with forward slashes
        /// (for example "platform/steam"). Replaces the Binaries/Win* lookups when set. Empty or null for the standard layout.
        /// </summary>
        public string executable_directory { get; set; }

        /// <summary>
        /// Path of a third-party mod enabler file, relative to the game executable's folder.
        /// Empty or null when the game needs no enabler.
        /// </summary>
        public string mod_enabler_path { get; set; }

        public List<GameAddon> addons { get; set; } = new();
        
        [JsonConverter(typeof(LaunchOptionsConverter))]
        public LaunchOptions launch_options { get; set; }
    }

    public class LaunchOptions
    {
        public bool? dx11 { get; set; }
        public bool? dx12 { get; set; }
    }

    public class LaunchOptionsConverter : JsonConverter<LaunchOptions>
    {
        public override LaunchOptions Read(ref System.Text.Json.Utf8JsonReader reader, Type typeToConvert, System.Text.Json.JsonSerializerOptions options)
        {
            if (reader.TokenType == System.Text.Json.JsonTokenType.String)
                return null;
            return System.Text.Json.JsonSerializer.Deserialize<LaunchOptions>(ref reader, options);
        }

        public override void Write(System.Text.Json.Utf8JsonWriter writer, LaunchOptions value, System.Text.Json.JsonSerializerOptions options)
        {
            System.Text.Json.JsonSerializer.Serialize(writer, value, options);
        }
    }
}