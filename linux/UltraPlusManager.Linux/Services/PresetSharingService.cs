using System;
using System.Collections.Generic;
using System.Linq;
using System.Net.Http;
using System.Text;
using System.Text.Json;
using System.Threading.Tasks;
using UltraPlusManager.Linux.Models;

namespace UltraPlusManager.Linux.Services;

/// <inheritdoc cref="IPresetSharingService"/>
public class PresetSharingService : IPresetSharingService
{
    private const string ApiBaseUrl = "https://8qj4zj1gk0.execute-api.us-east-1.amazonaws.com/prod";

    private readonly HttpClient _httpClient;

    public PresetSharingService()
    {
        _httpClient = new HttpClient();
        _httpClient.DefaultRequestHeaders.Add("User-Agent", "UltraPlusManager.Linux/1.0");
    }

    public async Task<string> SharePresetAsync(List<ConfigSetting> settings, string gameName)
    {
        var presetData = new
        {
            game = gameName,
            settings = settings.ToDictionary(s => s.Key, s => s.Value),
            timestamp = DateTimeOffset.UtcNow.ToUnixTimeSeconds()
        };

        var json = JsonSerializer.Serialize(presetData);
        var content = new StringContent(json, Encoding.UTF8, "application/json");

        var response = await _httpClient.PostAsync($"{ApiBaseUrl}/presets", content);
        var result = await response.Content.ReadAsStringAsync();

        if (!response.IsSuccessStatusCode)
        {
            throw new Exception($"Failed to share preset: {response.StatusCode}");
        }

        using var doc = JsonDocument.Parse(result);
        return doc.RootElement.GetProperty("code").GetString()
            ?? throw new Exception("Share response did not include a code");
    }

    public async Task<Dictionary<string, string>> ImportPresetAsync(string code)
    {
        var response = await _httpClient.GetAsync($"{ApiBaseUrl}/presets/{code}");
        response.EnsureSuccessStatusCode();

        var json = await response.Content.ReadAsStringAsync();
        using var doc = JsonDocument.Parse(json);
        return JsonSerializer.Deserialize<Dictionary<string, string>>(doc.RootElement.GetProperty("settings").GetRawText())
            ?? new Dictionary<string, string>();
    }
}
