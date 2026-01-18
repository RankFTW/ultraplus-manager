using System;
using System.Collections.Generic;
using System.IO;
using System.Text.Json;

namespace UltraPlusManager.Linux.Services;

/// <summary>
/// Service for managing manual game path overrides.
/// Stores overrides in manual_overrides.json in the Data folder.
/// </summary>
public class ManualOverrideService : IManualOverrideService
{
    private readonly IPathService _pathService;
    private readonly string _overridesFilePath;
    private Dictionary<string, string> _overrides;
    
    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        WriteIndented = true,
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase
    };
    
    public ManualOverrideService(IPathService pathService)
    {
        _pathService = pathService;
        _overridesFilePath = _pathService.CombinePath(_pathService.GetDataPath(), "manual_overrides.json");
        _overrides = new Dictionary<string, string>();
        
        // Load existing overrides on construction
        LoadOverridesInternal();
    }
    
    public Dictionary<string, string> LoadOverrides()
    {
        LoadOverridesInternal();
        return new Dictionary<string, string>(_overrides);
    }
    
    public void SaveOverride(string gameName, string path)
    {
        if (string.IsNullOrWhiteSpace(gameName))
            throw new ArgumentException("Game name cannot be null or empty", nameof(gameName));
            
        if (string.IsNullOrWhiteSpace(path))
            throw new ArgumentException("Path cannot be null or empty", nameof(path));
        
        // Normalize the path
        var normalizedPath = path.Replace('\\', '/');
        
        _overrides[gameName] = normalizedPath;
        SaveOverridesInternal();
    }
    
    public void RemoveOverride(string gameName)
    {
        if (string.IsNullOrWhiteSpace(gameName))
            return;
            
        if (_overrides.Remove(gameName))
        {
            SaveOverridesInternal();
        }
    }
    
    public string? GetOverride(string gameName)
    {
        if (string.IsNullOrWhiteSpace(gameName))
            return null;
            
        return _overrides.TryGetValue(gameName, out var path) ? path : null;
    }
    
    public bool HasOverride(string gameName)
    {
        if (string.IsNullOrWhiteSpace(gameName))
            return false;
            
        return _overrides.ContainsKey(gameName);
    }
    
    private void LoadOverridesInternal()
    {
        try
        {
            if (!File.Exists(_overridesFilePath))
            {
                _overrides = new Dictionary<string, string>();
                return;
            }
            
            var json = File.ReadAllText(_overridesFilePath);
            var loaded = JsonSerializer.Deserialize<Dictionary<string, string>>(json, JsonOptions);
            _overrides = loaded ?? new Dictionary<string, string>();
        }
        catch (Exception)
        {
            // If loading fails, start with empty overrides
            _overrides = new Dictionary<string, string>();
        }
    }
    
    private void SaveOverridesInternal()
    {
        try
        {
            var json = JsonSerializer.Serialize(_overrides, JsonOptions);
            
            // Ensure directory exists
            var directory = Path.GetDirectoryName(_overridesFilePath);
            if (!string.IsNullOrEmpty(directory) && !Directory.Exists(directory))
            {
                Directory.CreateDirectory(directory);
            }
            
            File.WriteAllText(_overridesFilePath, json);
        }
        catch (Exception)
        {
            // Silently fail on save errors - could log in future
        }
    }
}
