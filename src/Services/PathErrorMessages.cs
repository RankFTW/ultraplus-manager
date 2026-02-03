using UltraPlusModManager.Models;

namespace UltraPlusModManager.Services
{
    /// <summary>
    /// Helper class for generating user-friendly error messages for path resolution failures.
    /// </summary>
    public static class PathErrorMessages
    {
        /// <summary>
        /// Gets a user-friendly error message for a path resolution error.
        /// </summary>
        public static string GetMessage(PathResolutionError error, string path = null)
        {
            return error switch
            {
                PathResolutionError.PathNotFound => 
                    $"The path could not be found: {path ?? "Unknown path"}",
                    
                PathResolutionError.BrokenSymlink => 
                    $"The path appears to be a broken symbolic link or junction. " +
                    $"The target it points to no longer exists. Path: {path ?? "Unknown path"}",
                    
                PathResolutionError.CircularReference => 
                    $"A circular symbolic link was detected. The path references itself through a chain of symlinks. " +
                    $"Path: {path ?? "Unknown path"}",
                    
                PathResolutionError.AccessDenied => 
                    $"Access was denied to the path. This may happen with symlinks pointing to protected locations " +
                    $"or paths on different drives. Path: {path ?? "Unknown path"}",
                    
                PathResolutionError.MaxDepthExceeded => 
                    $"The symbolic link chain is too deep. There may be too many nested symlinks. " +
                    $"Path: {path ?? "Unknown path"}",
                    
                PathResolutionError.InvalidPath => 
                    $"The path is invalid or contains illegal characters. Path: {path ?? "Unknown path"}",
                    
                _ => $"An unknown error occurred while resolving the path: {path ?? "Unknown path"}"
            };
        }

        /// <summary>
        /// Gets a user-friendly message for cross-drive symlink issues.
        /// </summary>
        public static string GetCrossDriveSymlinkMessage(string sourcePath, string targetPath)
        {
            return $"The game directory is a symbolic link pointing to a different drive. " +
                   $"Some operations may fail due to cross-drive restrictions.\n\n" +
                   $"Source: {sourcePath}\n" +
                   $"Target: {targetPath}\n\n" +
                   $"Consider moving the game to the same drive as the symlink, or installing directly to the target location.";
        }

        /// <summary>
        /// Gets a user-friendly message for write permission issues on symlinked paths.
        /// </summary>
        public static string GetWritePermissionMessage(string path)
        {
            return $"Cannot write to the game directory. This may be because:\n\n" +
                   $"• The directory is read-only\n" +
                   $"• The path is a symlink to a protected location\n" +
                   $"• You don't have permission to write to the target drive\n" +
                   $"• The game is installed in a system-protected folder\n\n" +
                   $"Path: {path}\n\n" +
                   $"Try running the application as administrator, or move the game to a writable location.";
        }

        /// <summary>
        /// Gets a user-friendly message for broken symlink detection during game scanning.
        /// </summary>
        public static string GetBrokenSymlinkDetectionMessage(string gameName, string path)
        {
            return $"The game '{gameName}' could not be detected because its directory is a broken symbolic link.\n\n" +
                   $"Path: {path}\n\n" +
                   $"The target directory no longer exists. You may need to:\n" +
                   $"• Restore the target directory\n" +
                   $"• Remove the broken symlink\n" +
                   $"• Reinstall the game";
        }

        /// <summary>
        /// Gets a summary message for multiple path issues.
        /// </summary>
        public static string GetMultipleIssuesSummary(int issueCount)
        {
            if (issueCount == 0)
                return string.Empty;
                
            if (issueCount == 1)
                return "1 game could not be detected due to a path issue.";
                
            return $"{issueCount} games could not be detected due to path issues (broken symlinks, missing directories, etc.).";
        }
    }
}
