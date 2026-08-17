using System;
using System.IO;
using System.Net.Http;
using System.Text.Json;
using System.Threading.Tasks;
using UltraPlusManager.Linux.Models;

namespace UltraPlusManager.Linux.Services;

/// <summary>
/// Service for managing the game database (gamedata.json).
/// Downloads from CloudFront and caches locally.
/// </summary>
public class GameDatabaseService : IGameDatabaseService
{
    private const string CloudFrontUrl = "https://d25cpafae92g0h.cloudfront.net/gamedata.json";
    private static readonly TimeSpan HttpTimeout = TimeSpan.FromSeconds(30);
    
    private readonly IPathService _pathService;
    private readonly HttpClient _httpClient;
    
    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        PropertyNamingPolicy = null,
        PropertyNameCaseInsensitive = true,
        WriteIndented = true
    };

    public GameDatabaseService(IPathService pathService)
    {
        _pathService = pathService;
        _httpClient = new HttpClient
        {
            Timeout = HttpTimeout
        };

        _httpClient.DefaultRequestHeaders.Add("User-Agent", "UltraPlusModManager/1.0");
    }

    public async Task<bool> SyncFromCloudAsync()
    {
        try
        {
            var response = await _httpClient.GetAsync(CloudFrontUrl);
            
            if (!response.IsSuccessStatusCode)
            {
                Console.WriteLine($"Failed to download gamedata.json: {response.StatusCode}");
                return false;
            }

            var json = await response.Content.ReadAsStringAsync();
            
            // Validate JSON before saving
            var gameData = JsonSerializer.Deserialize<GameData>(json, JsonOptions);
            if (gameData == null || gameData.SupportedGames == null)
            {
                Console.WriteLine("Invalid gamedata.json format");
                return false;
            }

            // Save to local storage
            SaveLocalDatabase(gameData);
            Console.WriteLine($"Synced gamedata.json v{gameData.Version} with {gameData.SupportedGames.Count} games");
            return true;
        }
        catch (HttpRequestException ex)
        {
            Console.WriteLine($"Network error downloading gamedata.json: {ex.Message}");
            return false;
        }
        catch (TaskCanceledException)
        {
            Console.WriteLine("Timeout downloading gamedata.json");
            return false;
        }
        catch (JsonException ex)
        {
            Console.WriteLine($"JSON parse error: {ex.Message}");
            return false;
        }
        catch (Exception ex)
        {
            Console.WriteLine($"Unexpected error syncing gamedata.json: {ex.Message}");
            return false;
        }
    }

    public GameData? LoadLocalDatabase()
    {
        try
        {
            var path = GetDatabasePath();
            
            if (!File.Exists(path))
            {
                Console.WriteLine("No local gamedata.json found");
                return null;
            }

            var json = File.ReadAllText(path);
            var gameData = JsonSerializer.Deserialize<GameData>(json, JsonOptions);
            
            if (gameData != null)
            {
                Console.WriteLine($"Loaded local gamedata.json v{gameData.Version} with {gameData.SupportedGames?.Count ?? 0} games");
            }
            
            return gameData;
        }
        catch (JsonException ex)
        {
            Console.WriteLine($"Error parsing local gamedata.json: {ex.Message}");
            return null;
        }
        catch (IOException ex)
        {
            Console.WriteLine($"Error reading local gamedata.json: {ex.Message}");
            return null;
        }
    }

    public void SaveLocalDatabase(GameData data)
    {
        try
        {
            var path = GetDatabasePath();
            var directory = Path.GetDirectoryName(path);
            
            if (!string.IsNullOrEmpty(directory) && !Directory.Exists(directory))
            {
                Directory.CreateDirectory(directory);
            }

            var json = JsonSerializer.Serialize(data, JsonOptions);
            File.WriteAllText(path, json);
        }
        catch (Exception ex)
        {
            Console.WriteLine($"Error saving gamedata.json: {ex.Message}");
            throw;
        }
    }

    public string GetDatabasePath()
    {
        return _pathService.GetGameDatabasePath();
    }
}
