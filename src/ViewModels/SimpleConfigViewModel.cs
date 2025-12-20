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
    public class SimpleConfigViewModel : INotifyPropertyChanged
    {
        private readonly ConfigService _configService;
        private readonly DataPersistenceService _dataService;
        private readonly string _configPath;
        private bool _showDefaults;
        private bool _isUpdating;

        public ObservableCollection<ConfigSetting> AllSettings { get; } = new();
        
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
        
        public SimpleConfigViewModel(string configPath)
        {
            _configPath = configPath;
            _configService = new ConfigService();
            _dataService = new DataPersistenceService();
            
            var preferences = _dataService.LoadData<UserPreferences>("preferences.json");
            _showDefaults = preferences.ShowDefaults;
            
            LoadConfig();
        }

        private void LoadConfig()
        {
            try
            {
                _isUpdating = true;
                
                // Clear and reload
                foreach (var setting in AllSettings)
                {
                    setting.PropertyChanged -= OnSettingChanged;
                }
                AllSettings.Clear();
                
                var settings = _configService.LoadConfig(_configPath);
                foreach (var setting in settings)
                {
                    setting.ShowDefaults = _showDefaults;
                    setting.PropertyChanged += OnSettingChanged;
                    AllSettings.Add(setting);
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
                foreach (var setting in AllSettings)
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
                await _configService.SaveConfig(_configPath, AllSettings.ToList());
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

        public event PropertyChangedEventHandler PropertyChanged;
        
        protected virtual void OnPropertyChanged([CallerMemberName] string propertyName = null)
        {
            PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(propertyName));
        }
    }
}