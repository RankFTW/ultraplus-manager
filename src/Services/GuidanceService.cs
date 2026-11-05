using System.Threading.Tasks;
using Microsoft.UI.Xaml.Controls;
using UltraPlusModManager.Models;
using System;

namespace UltraPlusModManager.Services
{
    public class GuidanceService
    {
        private readonly DataPersistenceService _dataService;

        public GuidanceService(DataPersistenceService dataService)
        {
            _dataService = dataService;
        }

        public async Task ShowInstallModGuidanceAsync()
        {
            var preferences = _dataService.LoadData<UserPreferences>("preferences.json");
            if (!preferences.Guidance.HasSeenInstallModGuidance)
            {
                await ShowGuidanceDialog("Install Ultra+ Mod", 
                    "Please select a compatible ZIP or 7z file that contains the game name and 'Ultra' in the filename. The mod will be extracted and installed to your game directory.");
                
                preferences.Guidance.HasSeenInstallModGuidance = true;
                _dataService.SaveData("preferences.json", preferences);
            }
        }

        public async Task ShowManualGameGuidanceAsync()
        {
            var preferences = _dataService.LoadData<UserPreferences>("preferences.json");
            if (!preferences.Guidance.HasSeenManualGameGuidance)
            {
                await ShowGuidanceDialog("Add Manual Game", 
                    "Select the game's executable (.exe), or use Select Install Folder for Game Pass games whose executables cannot be opened by the file picker. For unsupported Unreal Engine games, choose UE4 or UE5 to use the matching generic mod.");
                
                preferences.Guidance.HasSeenManualGameGuidance = true;
                _dataService.SaveData("preferences.json", preferences);
            }
        }

        public async Task ShowConfigChangeGuidanceAsync()
        {
            var preferences = _dataService.LoadData<UserPreferences>("preferences.json");
            if (!preferences.Guidance.HasSeenConfigChangeGuidance)
            {
                await ShowGuidanceDialog("Configuration Changes", 
                    "Changes to configuration settings are immediately written to the configuration file. Press F12 while in-game to reload the changes without restarting.");
                
                preferences.Guidance.HasSeenConfigChangeGuidance = true;
                _dataService.SaveData("preferences.json", preferences);
            }
        }

        public async Task ShowAddonInstallGuidanceAsync()
        {
            var preferences = _dataService.LoadData<UserPreferences>("preferences.json");
            if (!preferences.Guidance.HasSeenAddonInstallGuidance)
            {
                await ShowGuidanceDialog("Install Add-on", 
                    "Please select the correct add-on ZIP or 7z file that contains both the game name and add-on identifier in the filename. Add-ons are installed separately from the main mod.");
                
                preferences.Guidance.HasSeenAddonInstallGuidance = true;
                _dataService.SaveData("preferences.json", preferences);
            }
        }

        public async Task ShowLaunchGameGuidanceAsync()
        {
            var preferences = _dataService.LoadData<UserPreferences>("preferences.json");
            if (!preferences.Guidance.HasSeenLaunchGameGuidance)
            {
                await ShowGuidanceDialog("Launch Game", 
                    "You can normally launch your game through Steam, Epic, or other platforms. If the game specifies a launch script, this button runs that script instead. Use this button or run the script directly when the game requires it for UltraPlus.");
                
                preferences.Guidance.HasSeenLaunchGameGuidance = true;
                _dataService.SaveData("preferences.json", preferences);
            }
        }

        public async Task ShowSavePresetGuidanceAsync()
        {
            var preferences = _dataService.LoadData<UserPreferences>("preferences.json");
            if (!preferences.Guidance.HasSeenSavePresetGuidance)
            {
                await ShowGuidanceDialog("Save Preset", 
                    "Your preset will be saved in the UltraPlus UE4SS config directory. Note that presets will be removed if you uninstall UltraPlus.");
                
                preferences.Guidance.HasSeenSavePresetGuidance = true;
                _dataService.SaveData("preferences.json", preferences);
            }
        }

        private async Task ShowGuidanceDialog(string title, string content)
        {
            var dialog = new ContentDialog()
            {
                Title = title,
                Content = content,
                CloseButtonText = "Got it",
                XamlRoot = App.MainWindow.Content.XamlRoot
            };
            await dialog.ShowAsync().AsTask();
        }
    }
}