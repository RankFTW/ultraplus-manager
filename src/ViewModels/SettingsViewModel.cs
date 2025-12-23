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
        private readonly ThemeService _themeService;
        private readonly DataPersistenceService _dataService;
        private string _currentTheme;
        private string _defaultGameKey;
        private bool _compactScreenshots;
        private bool _showAdvancedSeparately;
        private bool _showCategories;
        private bool _hideDescriptions;
        private double _fontSize;


        public string CurrentTheme
        {
            get => _currentTheme;
            set
            {
                _currentTheme = value;
                _themeService.SetTheme(value);
                OnPropertyChanged();
            }
        }
        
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
        
        public static Action<double> UpdateAppFontSize;
        


        public string AppVersion { get; }
        public string BuildDate { get; }

        
        public ObservableCollection<string> CustomGamePassPaths { get; } = new();
        public ICommand BackCommand { get; }
        public ICommand ClearCacheCommand { get; }
        public ICommand AddGamePassPathCommand { get; }
        public ICommand RemoveGamePassPathCommand { get; }
        public ObservableCollection<string> AvailableGames { get; } = new();

        public SettingsViewModel()
        {
            _dataService = new DataPersistenceService();
            _themeService = new ThemeService(_dataService);
            _currentTheme = _themeService.GetCurrentTheme();
            
            var preferences = _dataService.LoadData<Models.UserPreferences>("preferences.json");
            _defaultGameKey = preferences.DefaultGameKey;
            _compactScreenshots = preferences.CompactScreenshots;
            _showAdvancedSeparately = preferences.ShowAdvancedSeparately;
            _showCategories = preferences.ShowCategories;
            _hideDescriptions = preferences.HideDescriptions;
            _fontSize = preferences.FontSize > 0 ? preferences.FontSize : 14;

            
            foreach (var path in preferences.CustomGamePassPaths)
            {
                CustomGamePassPaths.Add(path);
            }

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
            AddGamePassPathCommand = new RelayCommand(() => AddGamePassPath());
            RemoveGamePassPathCommand = new RelayCommand<string>(path => RemoveGamePassPath(path));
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
        
        private async void AddGamePassPath()
        {
            try
            {
                var picker = new Windows.Storage.Pickers.FolderPicker();
                picker.SuggestedStartLocation = Windows.Storage.Pickers.PickerLocationId.ComputerFolder;
                picker.FileTypeFilter.Add("*");
                
                var hwnd = WinRT.Interop.WindowNative.GetWindowHandle(App.MainWindow);
                WinRT.Interop.InitializeWithWindow.Initialize(picker, hwnd);

                var folder = await picker.PickSingleFolderAsync();
                if (folder != null && !CustomGamePassPaths.Contains(folder.Path))
                {
                    CustomGamePassPaths.Add(folder.Path);
                    SaveCustomGamePassPaths();
                }
            }
            catch { }
        }
        
        private void RemoveGamePassPath(string path)
        {
            if (CustomGamePassPaths.Remove(path))
            {
                SaveCustomGamePassPaths();
            }
        }
        
        private void SaveCustomGamePassPaths()
        {
            var preferences = _dataService.LoadData<Models.UserPreferences>("preferences.json");
            preferences.CustomGamePassPaths = CustomGamePassPaths.ToList();
            _dataService.SaveData("preferences.json", preferences);
        }
        


        public event PropertyChangedEventHandler PropertyChanged;

        protected virtual void OnPropertyChanged([CallerMemberName] string propertyName = null)
        {
            PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(propertyName));
        }
    }
}