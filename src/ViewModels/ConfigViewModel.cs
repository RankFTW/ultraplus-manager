using System;
using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Linq;
using System.Runtime.CompilerServices;
using System.Threading.Tasks;
using UltraPlusModManager.Models;
using UltraPlusModManager.Services;

namespace UltraPlusModManager.ViewModels
{
    public class ConfigViewModel : INotifyPropertyChanged
    {
        private readonly ConfigService _configService;
        private readonly DataPersistenceService _dataService;
        private readonly PresetSharingService _sharingService;
        private readonly string _configPath;
        private readonly string _gameName;
        private bool _showDefaults;
        private bool _isUpdating;
        private string _shareCode;

        public ObservableCollection<ConfigSetting> Settings { get; } = new();
        
        public bool ShowDefaults
        {
            get => _showDefaults;
            set
            {
                if (_showDefaults == value || _isUpdating) return;
                _showDefaults = value;
                OnPropertyChanged();
                UpdateShowDefaults();
            }
        }

        public string ShareCode
        {
            get => _shareCode;
            set
            {
                _shareCode = value;
                OnPropertyChanged();
            }
        }
        
        public ConfigViewModel(string configPath, string gameName = null)
        {
            _configPath = configPath;
            _gameName = gameName;
            _configService = new ConfigService();
            _dataService = new DataPersistenceService();
            _sharingService = new PresetSharingService();
            
            var preferences = _dataService.LoadData<UserPreferences>("preferences.json");
            _showDefaults = preferences.ShowDefaults;
            
            LoadConfig();
        }

        private void LoadConfig()
        {
            try
            {
                _isUpdating = true;
                
                foreach (var setting in Settings)
                {
                    setting.PropertyChanged -= OnSettingChanged;
                }
                Settings.Clear();
                
                var settings = _configService.LoadConfig(_configPath);
                foreach (var setting in settings)
                {
                    setting.ShowDefaults = _showDefaults;
                    setting.PropertyChanged += OnSettingChanged;
                    Settings.Add(setting);
                }
            }
            catch (Exception ex)
            {
                System.Diagnostics.Debug.WriteLine($"Config load error: {ex.Message}");
            }
            finally
            {
                _isUpdating = false;
            }
        }

        private void UpdateShowDefaults()
        {
            try
            {
                _isUpdating = true;
                foreach (var setting in Settings)
                {
                    setting.ShowDefaults = _showDefaults;
                }
                
                var preferences = _dataService.LoadData<UserPreferences>("preferences.json");
                preferences.ShowDefaults = _showDefaults;
                _dataService.SaveData("preferences.json", preferences);
            }
            finally
            {
                _isUpdating = false;
            }
        }
        
        private async void OnSettingChanged(object sender, PropertyChangedEventArgs e)
        {
            if (e.PropertyName == nameof(ConfigSetting.Value) && !_isUpdating)
            {
                await SaveConfig();
            }
        }

        private async Task SaveConfig()
        {
            try
            {
                await _configService.SaveConfig(_configPath, Settings.ToList());
            }
            catch (Exception ex)
            {
                System.Diagnostics.Debug.WriteLine($"Config save error: {ex.Message}");
            }
        }
        
        public void RestoreDefaults()
        {
            var defaultPath = _configPath.Replace(".ini", ".default");
            if (System.IO.File.Exists(defaultPath))
            {
                System.IO.File.Copy(defaultPath, _configPath, true);
                LoadConfig();
            }
        }

        public async Task<string> SharePreset()
        {
            try
            {
                ShareCode = await _sharingService.SharePreset(Settings.ToList(), _gameName ?? "Unknown");
                return ShareCode;
            }
            catch (Exception ex)
            {
                System.Diagnostics.Debug.WriteLine($"Share error: {ex.Message}");
                return null;
            }
        }

        public async Task<bool> ImportPreset(string code)
        {
            try
            {
                var presetValues = await _sharingService.ImportPreset(code);
                
                // Validate against known settings
                foreach (var kvp in presetValues)
                {
                    var setting = Settings.FirstOrDefault(s => s.Key == kvp.Key);
                    if (setting == null) continue; // Skip unknown settings
                    
                    // Validate value against options if defined
                    if (setting.Options != null && setting.Options.Length > 0)
                    {
                        if (!setting.Options.Contains(kvp.Value)) continue; // Skip invalid option
                    }
                    
                    // Validate numeric ranges
                    if (setting.Type == "numeric")
                    {
                        if (!double.TryParse(kvp.Value, System.Globalization.NumberStyles.Float, 
                            System.Globalization.CultureInfo.InvariantCulture, out var numValue))
                            continue;
                        
                        if (setting.Min.HasValue && numValue < setting.Min.Value) continue;
                        if (setting.Max.HasValue && numValue > setting.Max.Value) continue;
                    }
                    
                    setting.Value = kvp.Value;
                }
                
                await SaveConfig();
                return true;
            }
            catch (Exception ex)
            {
                System.Diagnostics.Debug.WriteLine($"Import error: {ex.Message}");
                return false;
            }
        }

        public event PropertyChangedEventHandler PropertyChanged;
        
        protected virtual void OnPropertyChanged([CallerMemberName] string propertyName = null)
        {
            PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(propertyName));
        }
    }
}