using System;
using System.Collections.Generic;
using System.Linq;
using System.Net.Http;
using System.Text;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using UltraPlusModManager.Models;

namespace UltraPlusModManager.Services
{
    public class PresetSharingService
    {
        private readonly HttpClient _httpClient;
        private const string API_BASE_URL = "https://8qj4zj1gk0.execute-api.us-east-1.amazonaws.com/prod";
        private static readonly TimeSpan RequestTimeout = TimeSpan.FromSeconds(15);

        public PresetSharingService(HttpClient httpClient = null)
        {
            _httpClient = httpClient ?? SharedHttpClient.Instance;
        }

        public async Task<string> SharePreset(List<ConfigSetting> settings, string gameName, CancellationToken cancellationToken = default)
        {
            var settingsMap = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            foreach (var setting in settings)
            {
                if (!string.IsNullOrWhiteSpace(setting?.Key) && setting.Value != null)
                    settingsMap[setting.Key] = setting.Value;
            }

            var presetData = new
            {
                game = gameName,
                settings = settingsMap,
                timestamp = DateTimeOffset.UtcNow.ToUnixTimeSeconds()
            };

            var json = JsonSerializer.Serialize(presetData);
            using var content = new StringContent(json, Encoding.UTF8, "application/json");
            using var timeoutCts = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
            timeoutCts.CancelAfter(RequestTimeout);

            try
            {
                using var response = await _httpClient.PostAsync($"{API_BASE_URL}/presets", content, timeoutCts.Token);
                var result = await response.Content.ReadAsStringAsync(timeoutCts.Token);

                if (!response.IsSuccessStatusCode)
                {
                    System.Diagnostics.Debug.WriteLine($"API Error: {response.StatusCode} - {result}");
                    throw new Exception($"Failed to share preset: {response.StatusCode}");
                }

                using var doc = JsonDocument.Parse(result);
                return doc.RootElement.GetProperty("code").GetString();
            }
            catch (Exception ex)
            {
                System.Diagnostics.Debug.WriteLine($"Share request failed: {ex.Message}");
                throw;
            }
        }

        public async Task<Dictionary<string, string>> ImportPreset(string code, CancellationToken cancellationToken = default)
        {
            var trimmedCode = code?.Trim();
            if (string.IsNullOrEmpty(trimmedCode) || trimmedCode.Any(c => !char.IsLetterOrDigit(c) && c != '-' && c != '_'))
            {
                throw new ArgumentException("Invalid preset share code format.", nameof(code));
            }

            using var timeoutCts = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
            timeoutCts.CancelAfter(RequestTimeout);

            using var response = await _httpClient.GetAsync(
                $"{API_BASE_URL}/presets/{Uri.EscapeDataString(trimmedCode)}",
                timeoutCts.Token);
            response.EnsureSuccessStatusCode();

            var json = await response.Content.ReadAsStringAsync(timeoutCts.Token);
            using var doc = JsonDocument.Parse(json);
            return JsonSerializer.Deserialize<Dictionary<string, string>>(doc.RootElement.GetProperty("settings").GetRawText())
                ?? new Dictionary<string, string>();
        }
    }
}
