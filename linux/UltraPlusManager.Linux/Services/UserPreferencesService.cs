using System;
using System.Collections.Generic;
using System.IO;
using System.Text.Json;
using UltraPlusManager.Linux.Models;
using UltraPlusModManager.Services;

namespace UltraPlusManager.Linux.Services;

/// <inheritdoc cref="IUserPreferencesService"/>
public class UserPreferencesService : IUserPreferencesService
{
    private const string PreferencesFileName = "preferences.json";
    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        WriteIndented = true,
        PropertyNameCaseInsensitive = true
    };
    private readonly IPathService _pathService;

    public UserPreferencesService(IPathService pathService)
    {
        _pathService = pathService;
    }

    public UserPreferences Load()
    {
        try
        {
            var path = GetPreferencesPath();
            if (File.Exists(path))
            {
                var json = File.ReadAllText(path);
                var loaded = JsonSerializer.Deserialize<UserPreferences>(json, JsonOptions);
                if (loaded != null)
                {
                    loaded.GenericModOverrides ??= new Dictionary<string, GenericModOverride>();
                    loaded.SkipUE4SSByGame ??= new Dictionary<string, bool>();
                    return loaded;
                }
            }
        }
        catch (Exception ex)
        {
            Console.WriteLine($"Error loading preferences: {ex.Message}");
        }

        return new UserPreferences();
    }

    public void Save(UserPreferences preferences)
    {
        try
        {
            preferences.GenericModOverrides ??= new Dictionary<string, GenericModOverride>();
            preferences.SkipUE4SSByGame ??= new Dictionary<string, bool>();
            var path = GetPreferencesPath();
            var json = JsonSerializer.Serialize(preferences, JsonOptions);
            AtomicFile.WriteAllText(path, json);
        }
        catch (Exception ex)
        {
            Console.WriteLine($"Error saving preferences: {ex.Message}");
        }
    }

    private string GetPreferencesPath() => Path.Combine(_pathService.GetDataPath(), PreferencesFileName);
}
