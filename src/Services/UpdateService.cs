using System;
using System.Diagnostics;
using System.IO;
using System.Net.Http;
using System.Reflection;
using System.Text.Json;
using System.Threading.Tasks;
using UltraPlusModManager.Models;

namespace UltraPlusModManager.Services
{
    public class UpdateService
    {
        private readonly HttpClient _httpClient;
        private readonly string _s3BaseUrl = "https://d25cpafae92g0h.cloudfront.net/";
        private readonly string _gameDataUrl = "https://d25cpafae92g0h.cloudfront.net/gamedata.json";
        private readonly string _gamesTableUrl = "https://d25cpafae92g0h.cloudfront.net/GAMES_TABLE.html";
        private readonly string _versionUrl = "https://d25cpafae92g0h.cloudfront.net/version.json";
        private readonly string _modsManifestFile = "mods_manifest.json";
        private readonly string _addonsManifestFile = "addons_manifest.json";

        public UpdateService()
        {
            _httpClient = new HttpClient();
            _httpClient.DefaultRequestHeaders.Add("User-Agent", "UltraPlusModManager");
            _httpClient.DefaultRequestHeaders.CacheControl = new System.Net.Http.Headers.CacheControlHeaderValue { NoCache = true };
        }

        public async Task<bool> CheckForGameDataUpdate()
        {
            try
            {
                var url = $"{_gameDataUrl}?t={DateTimeOffset.UtcNow.ToUnixTimeSeconds()}";
                var response = await _httpClient.GetAsync(url, HttpCompletionOption.ResponseHeadersRead);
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
                var url = $"{_gameDataUrl}?t={DateTimeOffset.UtcNow.ToUnixTimeSeconds()}";
                var gameDataContent = await _httpClient.GetStringAsync(url);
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

        public async Task<bool> UpdateGamesTable()
        {
            try
            {
                var url = $"{_gamesTableUrl}?t={DateTimeOffset.UtcNow.ToUnixTimeSeconds()}";
                var tableContent = await _httpClient.GetStringAsync(url);
                var tablePath = GetLocalGamesTablePath();
                Directory.CreateDirectory(Path.GetDirectoryName(tablePath));
                await File.WriteAllTextAsync(tablePath, tableContent);
                return true;
            }
            catch
            {
                return false;
            }
        }

        public async Task<bool> UpdateManifests()
        {
            var modsSuccess = await UpdateManifest(_modsManifestFile);
            var addonsSuccess = await UpdateManifest(_addonsManifestFile);
            return modsSuccess && addonsSuccess;
        }

        private async Task<bool> UpdateManifest(string manifestFile)
        {
            try
            {
                var url = $"{_s3BaseUrl}{manifestFile}?t={DateTimeOffset.UtcNow.ToUnixTimeSeconds()}";
                var manifestContent = await _httpClient.GetStringAsync(url);
                var manifestPath = GetLocalManifestPath(manifestFile);
                Directory.CreateDirectory(Path.GetDirectoryName(manifestPath));
                await File.WriteAllTextAsync(manifestPath, manifestContent);
                return true;
            }
            catch
            {
                return false;
            }
        }

        private string GetLocalGameDataPath()
        {
            return Path.Combine(PathService.GetDataPath(), "gamedata.json");
        }

        public static string GetLocalGamesTablePath()
        {
            return Path.Combine(PathService.GetDataPath(), "GAMES_TABLE.html");
        }

        private string GetLocalManifestPath(string manifestFile)
        {
            return Path.Combine(PathService.GetDataPath(), manifestFile);
        }

        public async Task<VersionInfo> CheckForAppUpdate()
        {
            try
            {
                var url = $"{_versionUrl}?t={DateTimeOffset.UtcNow.ToUnixTimeSeconds()}";
                var json = await _httpClient.GetStringAsync(url);
                var remoteVersion = JsonSerializer.Deserialize<VersionInfo>(json, new JsonSerializerOptions { PropertyNameCaseInsensitive = true });
                
                var currentVersion = Assembly.GetExecutingAssembly().GetName().Version;
                var remoteVer = Version.Parse(remoteVersion.Version);
                
                return remoteVer > currentVersion ? remoteVersion : null;
            }
            catch
            {
                return null;
            }
        }

        public async Task<bool> DownloadInstaller(string url, string savePath)
        {
            try
            {
                var response = await _httpClient.GetAsync(url);
                response.EnsureSuccessStatusCode();
                
                Directory.CreateDirectory(Path.GetDirectoryName(savePath));
                await using var fs = new FileStream(savePath, FileMode.Create);
                await response.Content.CopyToAsync(fs);
                return true;
            }
            catch
            {
                return false;
            }
        }

        public void LaunchInstaller(string installerPath)
        {
            Process.Start(new ProcessStartInfo
            {
                FileName = installerPath,
                UseShellExecute = true
            });
        }
    }
}