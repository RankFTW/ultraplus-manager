using System;
using System.Collections.Generic;
using System.IO;
using System.Text.Json;
using UltraPlusModManager.Models;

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
            var writablePath = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "UltraPlusManager", "gamedata.json");
            var readOnlyPath = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "gamedata.json");
            
            _gameDataPath = File.Exists(writablePath) ? writablePath : readOnlyPath;
            LoadGameData();
        }

        public Dictionary<string, GameConfig> SupportedGames => _gameData?.SupportedGames ?? new Dictionary<string, GameConfig>();
        public Dictionary<string, string[]> GameSearchTerms => _gameData?.GameSearchTerms ?? new Dictionary<string, string[]>();
        public string Version => _gameData?.Version ?? "none";
        public string DataSource => File.Exists(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "UltraPlusManager", "gamedata.json")) ? "S3" : "Embedded C#";

        private void LoadGameData()
        {
            try
            {
                if (File.Exists(_gameDataPath))
                {
                    var json = File.ReadAllText(_gameDataPath);
                    var options = new JsonSerializerOptions { PropertyNameCaseInsensitive = true };
                    _gameData = JsonSerializer.Deserialize<GameDataFile>(json, options);
                }
            }
            catch
            {
                _gameData = null;
            }
        }

        public void ReloadGameData()
        {
            var writablePath = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "UltraPlusManager", "gamedata.json");
            var readOnlyPath = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "gamedata.json");
            
            _gameDataPath = File.Exists(writablePath) ? writablePath : readOnlyPath;
            LoadGameData();
        }
    }
}