using System;
using System.Collections.Generic;
using System.IO;
using System.Reflection;
using System.Text.Json;
using UltraPlusManager.Linux.Models;

namespace UltraPlusManager.Linux.Services;

/// <inheritdoc cref="IFaqService"/>
/// <remarks>
/// Loads entries from a local cache file (priority 1, so content can be updated without
/// shipping a new build) or the embedded resource (priority 2/fallback).
/// </remarks>
public class FaqService : IFaqService
{
    private const string CacheFileName = "faq.json";
    private const string EmbeddedResourceName = "UltraPlusManager.Linux.Data.UltraPlusSettings_FAQ.json";

    private static readonly JsonSerializerOptions SerializerOptions = new()
    {
        AllowTrailingCommas = true,
        PropertyNameCaseInsensitive = true
    };

    private readonly IPathService _pathService;
    private List<FaqEntry> _entries = new();

    public FaqService(IPathService pathService)
    {
        _pathService = pathService;
        LoadEntries();
    }

    public IReadOnlyList<FaqEntry> GetEntries() => _entries;

    private void LoadEntries()
    {
        var cachePath = Path.Combine(_pathService.GetDataPath(), CacheFileName);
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
