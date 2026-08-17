using System;
using System.IO;
using System.Text.Json;
using UltraPlusManager.Linux.Models;

namespace UltraPlusManager.Linux.Services;

/// <inheritdoc cref="IUserPreferencesService"/>
public class UserPreferencesService : IUserPreferencesService
{
    private const string PreferencesFileName = "preferences.json";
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
                var loaded = JsonSerializer.Deserialize<UserPreferences>(json);
                if (loaded != null) return loaded;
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
            var path = GetPreferencesPath();
            var json = JsonSerializer.Serialize(preferences, new JsonSerializerOptions { WriteIndented = true });
            File.WriteAllText(path, json);
        }
        catch (Exception ex)
        {
            Console.WriteLine($"Error saving preferences: {ex.Message}");
        }
    }

    private string GetPreferencesPath() => Path.Combine(_pathService.GetDataPath(), PreferencesFileName);
}
