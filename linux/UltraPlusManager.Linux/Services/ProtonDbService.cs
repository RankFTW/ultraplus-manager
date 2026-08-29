using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Net.Http;
using System.Text.Json;
using System.Threading.Tasks;

namespace UltraPlusManager.Linux.Services;

/// <summary>
/// Fetches ProtonDB compatibility ratings from ProtonDB's public (unofficial) summary
/// API. Results are cached in memory for the process lifetime, since a rating is a
/// per-AppID value that doesn't need to be re-fetched every time a game is selected.
/// </summary>
public class ProtonDbService : IProtonDbService, IDisposable
{
    private const string SummaryUrlTemplate = "https://www.protondb.com/api/v1/reports/summaries/{0}.json";
    private const string PageUrlTemplate = "https://www.protondb.com/app/{0}";

    private readonly HttpClient _httpClient;
    private readonly Dictionary<string, string?> _tierCache = new();

    public ProtonDbService()
    {
        _httpClient = new HttpClient
        {
            Timeout = TimeSpan.FromSeconds(10)
        };
        _httpClient.DefaultRequestHeaders.Add("User-Agent", "UltraPlusManager.Linux/1.0");
    }

    /// <summary>
    /// Constructor for testing with a custom HttpClient.
    /// </summary>
    public ProtonDbService(HttpClient httpClient)
    {
        _httpClient = httpClient ?? throw new ArgumentNullException(nameof(httpClient));
    }

    /// <inheritdoc />
    public async Task<string?> GetTierAsync(string appId)
    {
        if (string.IsNullOrWhiteSpace(appId))
        {
            return null;
        }

        if (_tierCache.TryGetValue(appId, out var cachedTier))
        {
            return cachedTier;
        }

        try
        {
            var url = string.Format(SummaryUrlTemplate, appId);
            var json = await _httpClient.GetStringAsync(url);

            using var doc = JsonDocument.Parse(json);
            var tier = doc.RootElement.TryGetProperty("tier", out var tierElement)
                ? tierElement.GetString()
                : null;

            _tierCache[appId] = tier;
            return tier;
        }
        catch (Exception ex)
        {
            Debug.WriteLine($"Failed to fetch ProtonDB rating for {appId}: {ex.Message}");
            _tierCache[appId] = null;
            return null;
        }
    }

    /// <inheritdoc />
    public string GetProtonDbUrl(string appId) => string.Format(PageUrlTemplate, appId);

    public void Dispose()
    {
        _httpClient?.Dispose();
    }
}
