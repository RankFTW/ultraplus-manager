using System;
using System.IO;
using System.Net.Http;
using System.Text.Json;
using System.Threading.Tasks;
using UltraPlusModManager.Models;

namespace UltraPlusModManager.Services
{
    public class UpdateService
    {
        private readonly HttpClient _httpClient;
        private readonly string _gameDataUrl = "https://ultra-plus-mods.s3.amazonaws.com/gamedata.json";

        public UpdateService()
        {
            _httpClient = new HttpClient();
            _httpClient.DefaultRequestHeaders.Add("User-Agent", "UltraPlusModManager");
        }

        public async Task<bool> CheckForGameDataUpdate()
        {
            try
            {
                var response = await _httpClient.GetAsync(_gameDataUrl, HttpCompletionOption.ResponseHeadersRead);
                if (!response.IsSuccessStatusCode) return false;
                
                var lastModified = response.Content.Headers.LastModified?.DateTime;
                if (!lastModified.HasValue) return false;
                
                var localGameDataPath = GetLocalGameDataPath();
                if (!File.Exists(localGameDataPath)) return true;
                
                var localLastWrite = File.GetLastWriteTimeUtc(localGameDataPath);
                return lastModified.Value > localLastWrite;
            }
            catch
            {
                return false;
            }
        }

        public async Task<bool> UpdateGameData()
        {
            try
            {
                var gameDataContent = await _httpClient.GetStringAsync(_gameDataUrl);
                var gameDataPath = GetLocalGameDataPath();
                Directory.CreateDirectory(Path.GetDirectoryName(gameDataPath));
                await File.WriteAllTextAsync(gameDataPath, gameDataContent);
                return true;
            }
            catch
            {
                return false;
            }
        }

        private string GetLocalGameDataPath()
        {
            return Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "UltraPlusModManager", "gamedata.json");
        }
    }
}