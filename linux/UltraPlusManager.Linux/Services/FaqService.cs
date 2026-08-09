using System;
using System.Collections.Generic;
using System.IO;
using System.Net.Http;
using System.Reflection;
using System.Text.Json;
using System.Threading.Tasks;
using UltraPlusManager.Linux.Models;

namespace UltraPlusManager.Linux.Services;

/// <inheritdoc cref="IFaqService"/>
/// <remarks>
/// Loads entries from a local cache file (priority 1, so content can be updated without
/// shipping a new build) or the embedded resource (priority 2/fallback). The cache file
/// can now be refreshed at runtime via <see cref="SyncFromCloudAsync"/>.
/// </remarks>
public class FaqService : IFaqService
{
    private const string CacheFileName = "faq.json";
    private const string EmbeddedResourceName = "UltraPlusManager.Linux.Data.UltraPlusSettings_FAQ.json";
    private const string CloudFrontUrl = "https://d25cpafae92g0h.cloudfront.net/faq.json";

    private static readonly JsonSerializerOptions SerializerOptions = new()
    {
        AllowTrailingCommas = true,
        PropertyNameCaseInsensitive = true
    };

    private readonly IPathService _pathService;
    private readonly HttpClient _httpClient;
    private List<FaqEntry> _entries = new();

    public FaqService(IPathService pathService)
    {
        _pathService = pathService;
        _httpClient = new HttpClient { Timeout = TimeSpan.FromSeconds(30) };
        _httpClient.DefaultRequestHeaders.Add("User-Agent", "UltraPlusManager.Linux/1.0");
        LoadEntries();
    }

    public IReadOnlyList<FaqEntry> GetEntries() => _entries;

    public async Task<bool> SyncFromCloudAsync()
    {
        try
        {
            var response = await _httpClient.GetAsync(CloudFrontUrl);
            if (!response.IsSuccessStatusCode)
                return false;

            var json = await response.Content.ReadAsStringAsync();
            var loaded = JsonSerializer.Deserialize<List<FaqEntry>>(json, SerializerOptions);
            if (!AssignIfValid(loaded))
                return false;

            var cachePath = GetCachePath();
            Directory.CreateDirectory(Path.GetDirectoryName(cachePath)!);
            await File.WriteAllTextAsync(cachePath, json);
            return true;
        }
        catch
        {
            return false;
        }
    }

    private string GetCachePath() => Path.Combine(_pathService.GetDataPath(), CacheFileName);

    private void LoadEntries()
    {
        var cachePath = GetCachePath();
        if (File.Exists(cachePath) && TryLoadFromFile(cachePath))
            return;

        LoadFromEmbeddedResource();
    }

    private bool TryLoadFromFile(string path)
    {
        try
        {
            var json = File.ReadAllText(path);
            var loaded = JsonSerializer.Deserialize<List<FaqEntry>>(json, SerializerOptions);
            return AssignIfValid(loaded);
        }
        catch
        {
            return false;
        }
    }

    private bool LoadFromEmbeddedResource()
    {
        try
        {
            var assembly = Assembly.GetExecutingAssembly();
            using var stream = assembly.GetManifestResourceStream(EmbeddedResourceName);
            if (stream == null)
                return false;

            var loaded = JsonSerializer.Deserialize<List<FaqEntry>>(stream, SerializerOptions);
            return AssignIfValid(loaded);
        }
        catch
        {
            return false;
        }
    }

    /// <summary>
    /// Accepts the deserialized list only if it is non-null and contains usable entries
    /// (skipping any with an empty question or answer).
    /// </summary>
    private bool AssignIfValid(List<FaqEntry>? loaded)
    {
        if (loaded == null)
            return false;

        var valid = new List<FaqEntry>();
        foreach (var entry in loaded)
        {
            if (entry != null && !string.IsNullOrWhiteSpace(entry.Question) && !string.IsNullOrWhiteSpace(entry.Answer))
                valid.Add(entry);
        }

        if (valid.Count == 0)
            return false;

        _entries = valid;
        return true;
    }
}
