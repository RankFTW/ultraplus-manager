using System;
using System.Collections.Generic;
using System.IO;
using System.Text.Json;
using UltraPlusModManager.Models;
using UltraPlusModManager.Data;

namespace UltraPlusModManager.Services
{
    public class GameDataService
    {
        private readonly DataPersistenceService _dataService;
        private string _gameDataPath;
        private GameDataFile _gameData;

        public GameDataService()
        {
            _dataService = new DataPersistenceService();
            var writablePath = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "UltraPlusModManager", "gamedata.json");
            var readOnlyPath = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "gamedata.json");
            
            // Always prefer the application directory JSON (most up-to-date) over cached version
            _gameDataPath = File.Exists(readOnlyPath) ? readOnlyPath : writablePath;
            LoadGameData();
        }

        public Dictionary<string, GameConfig> SupportedGames => _gameData?.SupportedGames ?? GeneratedGameData.SupportedGames;
        public Dictionary<string, string[]> GameSearchTerms => _gameData?.GameSearchTerms ?? GeneratedGameData.GameSearchTerms;
        public string Version => _gameData?.Version ?? "embedded";
        public string DataSource => File.Exists(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "UltraPlusModManager", "gamedata.json")) ? "S3" : "Embedded C#";

        private void LoadGameData()
        {
            try
            {
                if (File.Exists(_gameDataPath))
                {
                    var json = File.ReadAllText(_gameDataPath);
                    _gameData = JsonSerializer.Deserialize<GameDataFile>(json);
                }
            }
            catch
            {
                _gameData = null; // Fallback to embedded data
            }
        }

        public void ReloadGameData()
        {
            var writablePath = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "UltraPlusModManager", "gamedata.json");
            var readOnlyPath = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "gamedata.json");
            
            // Always prefer the application directory JSON (most up-to-date) over cached version
            _gameDataPath = File.Exists(readOnlyPath) ? readOnlyPath : writablePath;
            LoadGameData();
        }
    }
}