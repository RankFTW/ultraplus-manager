using Microsoft.UI.Xaml;
using UltraPlusModManager.Models;

namespace UltraPlusModManager.Services
{
    public class ThemeService
    {
        private readonly DataPersistenceService _dataService;
        private UserPreferences _preferences;

        public ThemeService(DataPersistenceService dataService)
        {
            _dataService = dataService;
            _preferences = _dataService.LoadData<UserPreferences>("preferences.json");
        }

        public void ApplyTheme()
        {
            var theme = _preferences.Theme switch
            {
                "Light" => ElementTheme.Light,
                "Dark" => ElementTheme.Dark,
                _ => ElementTheme.Default
            };

            if (App.MainWindow?.Content is FrameworkElement rootElement)
            {
                rootElement.RequestedTheme = theme;
            }
        }

        public void SetTheme(string theme)
        {
            _preferences.Theme = theme;
            _dataService.SaveData("preferences.json", _preferences);
            ApplyTheme();
        }

        public string GetCurrentTheme() => _preferences.Theme;
    }
}