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
            if (string.IsNullOrEmpty(_preferences.Theme) || _preferences.Theme != "Dark")
            {
                _preferences.Theme = "Dark";
                _dataService.SaveData("preferences.json", _preferences);
            }
        }

        public void ApplyTheme()
        {
            if (App.MainWindow?.Content is FrameworkElement rootElement)
            {
                rootElement.RequestedTheme = ElementTheme.Dark;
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