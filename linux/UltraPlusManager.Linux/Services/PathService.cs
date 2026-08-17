using System;
using System.IO;

namespace UltraPlusManager.Linux.Services;

/// <summary>
/// Service for handling file system paths with Linux compatibility.
/// All paths use forward slashes and support ~ expansion.
/// </summary>
public class PathService : IPathService
{
    private readonly string _dataPath;
    
    public PathService()
    {
        // Get the directory where the executable is located
        // Use AppContext.BaseDirectory which works reliably in .NET 8
        var exeDir = AppContext.BaseDirectory;
        
        // Data folder is next to the executable
        _dataPath = NormalizePath(Path.Combine(exeDir, "Data"));
        
        // Create Data directory if it doesn't exist
        if (!Directory.Exists(_dataPath))
        {
            Directory.CreateDirectory(_dataPath);
        }
    }
    
    public string GetDataPath() => _dataPath;
    
    public string GetGameDatabasePath() => CombinePath(_dataPath, "gamedata.json");
    
    public string CombinePath(params string[] paths)
    {
        if (paths == null || paths.Length == 0)
            return string.Empty;
            
        var combined = Path.Combine(paths);
        return NormalizePath(combined);
    }
    
    public bool DirectoryExists(string path)
    {
        var expanded = ExpandPath(path);
        return Directory.Exists(expanded);
    }
    
    public bool FileExists(string path)
    {
        var expanded = ExpandPath(path);
        return File.Exists(expanded);
    }
    
    public string ExpandPath(string path)
    {
        if (string.IsNullOrEmpty(path))
            return path;
            
        // Expand ~ to home directory
        if (path.StartsWith("~/") || path == "~")
        {
            var home = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
            path = path == "~" ? home : Path.Combine(home, path.Substring(2));
        }
        
        return NormalizePath(path);
    }
    
    /// <summary>
    /// Normalizes a path to use forward slashes (Linux convention).
    /// </summary>
    private static string NormalizePath(string path)
    {
        if (string.IsNullOrEmpty(path))
            return path;
            
        // Replace backslashes with forward slashes for Linux compatibility
        return path.Replace('\\', '/');
    }
}
