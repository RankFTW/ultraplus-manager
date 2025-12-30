using System;
using System.Collections.ObjectModel;
using System.ComponentModel;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Runtime.CompilerServices;
using System.Windows.Input;
using UltraPlusModManager.Services;

namespace UltraPlusModManager.ViewModels
{
    public class SettingsViewModel : INotifyPropertyChanged
    {
        private readonly DataPersistenceService _dataService;
        private string _defaultGameKey;
        private bool _compactScreenshots;
        private bool _showAdvancedSeparately;
        private bool _showCategories;
        private bool _hideDescriptions;
        private double _fontSize;
        private bool _overlayHotkeyEnabled;
        private string _overlayHotkeyText;

        public string DefaultGameKey
        {
            get => _defaultGameKey;
            set
            {
                _defaultGameKey = value;
                var preferences = _dataService.LoadData<Models.UserPreferences>("preferences.json");
                preferences.DefaultGameKey = value;
                _dataService.SaveData("preferences.json", preferences);
                OnPropertyChanged();
            }
        }
        
        public bool CompactScreenshots
        {
            get => _compactScreenshots;
            set
            {
                _compactScreenshots = value;
                var preferences = _dataService.LoadData<Models.UserPreferences>("preferences.json");
                preferences.CompactScreenshots = value;
                _dataService.SaveData("preferences.json", preferences);
                OnPropertyChanged();
            }
        }
        
        public bool ShowAdvancedSeparately
        {
            get => _showAdvancedSeparately;
            set
            {
                _showAdvancedSeparately = value;
                var preferences = _dataService.LoadData<Models.UserPreferences>("preferences.json");
                preferences.ShowAdvancedSeparately = value;
                _dataService.SaveData("preferences.json", preferences);
                OnPropertyChanged();
            }
        }
        
        public bool ShowCategories
        {
            get => _showCategories;
            set
            {
                _showCategories = value;
                var preferences = _dataService.LoadData<Models.UserPreferences>("preferences.json");
                preferences.ShowCategories = value;
                _dataService.SaveData("preferences.json", preferences);
                OnPropertyChanged();
            }
        }
        
        public bool HideDescriptions
        {
            get => _hideDescriptions;
            set
            {
                _hideDescriptions = value;
                var preferences = _dataService.LoadData<Models.UserPreferences>("preferences.json");
                preferences.HideDescriptions = value;
                _dataService.SaveData("preferences.json", preferences);
                OnPropertyChanged();
            }
        }
        
        public double FontSize
        {
            get => _fontSize;
            set
            {
                _fontSize = value;
                var preferences = _dataService.LoadData<Models.UserPreferences>("preferences.json");
                preferences.FontSize = value;
                _dataService.SaveData("preferences.json", preferences);
                OnPropertyChanged();
                UpdateAppFontSize?.Invoke(value);
            }
        }
        
        public bool OverlayHotkeyEnabled
        {
            get => _overlayHotkeyEnabled;
            set
            {
                _overlayHotkeyEnabled = value;
                var preferences = _dataService.LoadData<Models.UserPreferences>("preferences.json");
                preferences.OverlayHotkeyEnabled = value;
                _dataService.SaveData("preferences.json", preferences);
                OnPropertyChanged();
                Views.MainWindow.UpdateHotkey();
            }
        }
        
        public string OverlayHotkeyText
        {
            get => _overlayHotkeyText;
            set
            {
                _overlayHotkeyText = value;
                OnPropertyChanged();
            }
        }
        
        public static Action<double> UpdateAppFontSize;
        


        public string AppVersion { get; }
        public string BuildDate { get; }

        public ICommand BackCommand { get; }
        public ICommand ClearCacheCommand { get; }
        public ICommand ChangeHotkeyCommand { get; }
        public ObservableCollection<string> AvailableGames { get; } = new();

        public SettingsViewModel()
        {
            _dataService = new DataPersistenceService();
            
            var preferences = _dataService.LoadData<Models.UserPreferences>("preferences.json");
            _defaultGameKey = preferences.DefaultGameKey;
            _compactScreenshots = preferences.CompactScreenshots;
            _showAdvancedSeparately = preferences.ShowAdvancedSeparately;
            _showCategories = preferences.ShowCategories;
            _hideDescriptions = preferences.HideDescriptions;
            _fontSize = preferences.FontSize > 0 ? preferences.FontSize : 14;
            _overlayHotkeyEnabled = preferences.OverlayHotkeyEnabled;
            _overlayHotkeyText = GetHotkeyText(preferences.OverlayHotkeyModifiers, preferences.OverlayHotkeyKey);

            var version = Assembly.GetExecutingAssembly().GetName().Version;
            AppVersion = version != null ? $"{version.Major}.{version.Minor}.{version.Build}" : "1.0.0";
            BuildDate = File.GetLastWriteTime(Assembly.GetExecutingAssembly().Location).ToString("yyyy-MM-dd");

            // Load available games
            var gameDetectionService = new GameDetectionService();
            var games = gameDetectionService.DetectGames();
            AvailableGames.Add(""); // Empty option for no default
            foreach (var game in games)
            {
                AvailableGames.Add(game.DisplayName);
            }

            BackCommand = new RelayCommand(() => NavigateBack());
            ClearCacheCommand = new RelayCommand(async () => await ClearCache());
            ChangeHotkeyCommand = new RelayCommand(async () => await ChangeHotkey());
        }

        private void NavigateBack()
        {
            var mainWindow = (Views.MainWindow)App.MainWindow;
            var mainPage = (Views.MainPage)mainWindow.Content;
            mainPage.NavigateBack();
            
            // Reload config when returning from settings
            if (mainPage.DataContext is MainViewModel mainViewModel)
            {
                // Update cached preferences
                var preferences = _dataService.LoadData<Models.UserPreferences>("preferences.json");
                mainViewModel.ShowCategories = preferences.ShowCategories;
                mainViewModel.HideDescriptions = preferences.HideDescriptions;
                mainViewModel.ForceRefreshConfigCommand?.Execute(null);
            }
        }
        
        private async System.Threading.Tasks.Task ClearCache()
        {
            try
            {
                _dataService.ClearAllData();
                
                var dialog = new Microsoft.UI.Xaml.Controls.ContentDialog()
                {
                    Title = "Cache Cleared",
                    Content = "All cached data has been cleared successfully.",
                    CloseButtonText = "OK",
                    XamlRoot = App.MainWindow.Content.XamlRoot
                };
                await dialog.ShowAsync();
            }
            catch (Exception ex)
            {
                var dialog = new Microsoft.UI.Xaml.Controls.ContentDialog()
                {
                    Title = "Error",
                    Content = $"Failed to clear cache: {ex.Message}",
                    CloseButtonText = "OK",
                    XamlRoot = App.MainWindow.Content.XamlRoot
                };
                await dialog.ShowAsync();
            }
        }
        
        private async System.Threading.Tasks.Task ChangeHotkey()
        {
            var textBox = new Microsoft.UI.Xaml.Controls.TextBox { IsReadOnly = true, PlaceholderText = "Press keys..." };
            
            var dialog = new Microsoft.UI.Xaml.Controls.ContentDialog()
            {
                Title = "Press New Hotkey",
                Content = textBox,
                PrimaryButtonText = "Save",
                CloseButtonText = "Cancel",
                XamlRoot = App.MainWindow.Content.XamlRoot
            };
            
            uint modifiers = 0;
            uint key = 0;
            
            textBox.PreviewKeyDown += (s, e) =>
            {
                e.Handled = true;
                modifiers = 0;
                if ((Microsoft.UI.Input.InputKeyboardSource.GetKeyStateForCurrentThread(Windows.System.VirtualKey.Control) & Windows.UI.Core.CoreVirtualKeyStates.Down) != 0)
                    modifiers |= 0x0002;
                if ((Microsoft.UI.Input.InputKeyboardSource.GetKeyStateForCurrentThread(Windows.System.VirtualKey.Shift) & Windows.UI.Core.CoreVirtualKeyStates.Down) != 0)
                    modifiers |= 0x0004;
                if ((Microsoft.UI.Input.InputKeyboardSource.GetKeyStateForCurrentThread(Windows.System.VirtualKey.Menu) & Windows.UI.Core.CoreVirtualKeyStates.Down) != 0)
                    modifiers |= 0x0001;
                
                key = (uint)e.Key;
                textBox.Text = GetHotkeyText(modifiers, key);
            };
            
            var result = await dialog.ShowAsync();
            if (result == Microsoft.UI.Xaml.Controls.ContentDialogResult.Primary && key != 0)
            {
                var preferences = _dataService.LoadData<Models.UserPreferences>("preferences.json");
                preferences.OverlayHotkeyModifiers = modifiers;
                preferences.OverlayHotkeyKey = key;
                _dataService.SaveData("preferences.json", preferences);
                OverlayHotkeyText = GetHotkeyText(modifiers, key);
                Views.MainWindow.UpdateHotkey();
            }
        }
        
        private string GetHotkeyText(uint modifiers, uint key)
        {
            var parts = new System.Collections.Generic.List<string>();
            if ((modifiers & 0x0002) != 0) parts.Add("Ctrl");
            if ((modifiers & 0x0004) != 0) parts.Add("Shift");
            if ((modifiers & 0x0001) != 0) parts.Add("Alt");
            parts.Add(((Windows.System.VirtualKey)key).ToString());
            return string.Join("+", parts);
        }

        public event PropertyChangedEventHandler PropertyChanged;

        protected virtual void OnPropertyChanged([CallerMemberName] string propertyName = null)
        {
            PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(propertyName));
        }
    }
}