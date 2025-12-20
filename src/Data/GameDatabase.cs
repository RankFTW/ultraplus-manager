using System.Collections.Generic;
using UltraPlusModManager.Models;
using UltraPlusModManager.Services;

namespace UltraPlusModManager.Data
{
    public static class GameDatabase
    {
        private static GameDataService _gameDataService = new GameDataService();
        
        public static Dictionary<string, GameConfig> SupportedGames
        {
            get
            {
                System.Diagnostics.Debug.WriteLine($"GameDatabase using data source: {(_gameDataService.Version == "embedded" ? "Embedded C#" : $"JSON v{_gameDataService.Version}")}");
                return _gameDataService.SupportedGames;
            }
        }
        public static Dictionary<string, string[]> GameSearchTerms => _gameDataService.GameSearchTerms;
        
        public static void ReloadGameData()
        {
            System.Diagnostics.Debug.WriteLine("GameDatabase.ReloadGameData() called");
            _gameDataService.ReloadGameData();
            System.Diagnostics.Debug.WriteLine($"GameDatabase reloaded, now using: {(_gameDataService.Version == "embedded" ? "Embedded C#" : $"JSON v{_gameDataService.Version}")}");
        }
    }
}