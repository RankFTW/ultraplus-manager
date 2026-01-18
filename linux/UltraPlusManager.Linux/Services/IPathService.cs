namespace UltraPlusManager.Linux.Services;

/// <summary>
/// Service for handling file system paths in a cross-platform manner.
/// </summary>
public interface IPathService
{
    /// <summary>
    /// Gets the path to the Data folder next to the executable.
    /// </summary>
    string GetDataPath();
    
    /// <summary>
    /// Gets the path to the game database file.
    /// </summary>
    string GetGameDatabasePath();
    
    /// <summary>
    /// Combines path segments using forward slashes.
    /// </summary>
    string CombinePath(params string[] paths);
    
    /// <summary>
    /// Checks if a directory exists.
    /// </summary>
    bool DirectoryExists(string path);
    
    /// <summary>
    /// Checks if a file exists.
    /// </summary>
    bool FileExists(string path);
    
    /// <summary>
    /// Expands ~ to the user's home directory.
    /// </summary>
    string ExpandPath(string path);
}
