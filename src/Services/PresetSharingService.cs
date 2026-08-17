using System;
using System.Collections.Generic;
using System.Linq;
using System.Net.Http;
using System.Text;
using System.Text.Json;
using System.Threading.Tasks;
using UltraPlusModManager.Models;

namespace UltraPlusModManager.Services
{
    public class PresetSharingService
    {
        private readonly HttpClient _httpClient;
        private const string API_BASE_URL = "https://8qj4zj1gk0.execute-api.us-east-1.amazonaws.com/prod";

        public PresetSharingService()
        {
            _httpClient = new HttpClient();
            _httpClient.DefaultRequestHeaders.Add("User-Agent", "UltraPlusModManager/1.0");
        }

        public async Task<string> SharePreset(List<ConfigSetting> settings, string gameName)
        {
            var presetData = new
            {
                game = gameName,
                settings = settings.ToDictionary(s => s.Key, s => s.Value),
                timestamp = DateTimeOffset.UtcNow.ToUnixTimeSeconds()
            };

            var json = JsonSerializer.Serialize(presetData);
            var content = new StringContent(json, Encoding.UTF8, "application/json");
            
            try
            {
                var response = await _httpClient.PostAsync($"{API_BASE_URL}/presets", content);
                var result = await response.Content.ReadAsStringAsync();
                
                if (!response.IsSuccessStatusCode)
                {
                    System.Diagnostics.Debug.WriteLine($"API Error: {response.StatusCode} - {result}");
                    throw new Exception($"Failed to share preset: {response.StatusCode}");
                }

                var doc = JsonDocument.Parse(result);
                return doc.RootElement.GetProperty("code").GetString();
            }
            catch (Exception ex)
            {
                System.Diagnostics.Debug.WriteLine($"Share request failed: {ex.Message}");
                System.Diagnostics.Debug.WriteLine($"Request body: {json}");
                throw;
            }
        }

        public async Task<Dictionary<string, string>> ImportPreset(string code)
        {
            var response = await _httpClient.GetAsync($"{API_BASE_URL}/presets/{code}");
            response.EnsureSuccessStatusCode();

            var json = await response.Content.ReadAsStringAsync();
            var doc = JsonDocument.Parse(json);
            return JsonSerializer.Deserialize<Dictionary<string, string>>(doc.RootElement.GetProperty("settings").GetRawText());
        }
    }
}
