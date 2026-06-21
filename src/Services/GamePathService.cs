using System;
using System.IO;
using System.Linq;
using UltraPlusModManager.Models;

namespace UltraPlusModManager.Services
{
    public static class GamePathService
    {
        // Default path resolution service instance for convenience
        private static readonly IPathResolutionService _defaultPathService = new PathResolutionService();

        /// <summary>
        /// Gets the game content path, optionally resolving symlinks.
        /// </summary>
        /// <param name="game">The game to get the content path for.</param>
        /// <param name="pathService">Optional path resolution service. If null, returns unresolved path.</param>
        /// <returns>The resolved content path, or null if resolution fails.</returns>
        public static string GetGameContentPath(Game game, IPathResolutionService pathService = null)
        {
            var basePath = game.Platform == "EA" 
                ? Path.Combine(game.Path, "x64", "Windows", game.Config?.ue_game_path ?? "")
                : game.Platform == "GamePass"
                    ? Path.Combine(game.Path, "Content", game.Config?.ue_game_path ?? "")
                    : game.Config?.exe_path?.StartsWith("Windows/", StringComparison.OrdinalIgnoreCase) == true
                        ? Path.Combine(game.Path, "Windows", game.Config?.ue_game_path ?? "")
                        : Path.Combine(game.Path, game.Config?.ue_game_path ?? "");
            
            // Resolve the path if a path service is provided
            if (pathService != null)
            {
                return pathService.ResolvePath(basePath);
            }
            
            return basePath;
        }

        /// <summary>
        /// Gets the install path for the game, optionally resolving symlinks.
        /// </summary>
        /// <param name="game">The game to get the install path for.</param>
        /// <param name="pathService">Optional path resolution service. If null, returns unresolved path.</param>
        /// <returns>The resolved install path, or null if resolution fails.</returns>
        public static string GetInstallPath(Game game, IPathResolutionService pathService = null)
        {
            var basePath = game.Platform == "EA" 
                ? Path.Combine(game.Path, "x64", "Windows")
                : game.Platform == "GamePass"
                    ? Path.Combine(game.Path, "Content")
                    : game.Config?.exe_path?.StartsWith("Windows/", StringComparison.OrdinalIgnoreCase) == true
                        ? Path.Combine(game.Path, "Windows")
                        : game.Path;
            
            // Resolve the path if a path service is provided
            if (pathService != null)
            {
                return pathService.ResolvePath(basePath);
            }
            
            return basePath;
        }

        public static string GetPakModsPath(Game game, IPathResolutionService pathService = null)
        {
            var contentPath = GetGameContentPath(game, pathService);
            if (contentPath == null) return null;
            return Path.Combine(contentPath, "Content", "Paks", "~mods");
        }

        public static string GetBinariesPath(Game game, IPathResolutionService pathService = null)
        {
            var contentPath = GetGameContentPath(game, pathService);
            if (contentPath == null) return null;
            return Path.Combine(contentPath, "Binaries");
        }

        /// <summary>
        /// Finds the Win folder (Win64, WinGDK, etc.) in the game's binaries directory.
        /// </summary>
        /// <param name="game">The game to search.</param>
        /// <param name="pathService">Optional path resolution service for resolving symlinks.</param>
        /// <returns>The resolved Win folder path, or null if not found.</returns>
        public static string FindWinFolder(Game game, IPathResolutionService pathService = null)
        {
            var binariesPath = GetBinariesPath(game, pathService);
            
            if (binariesPath == null) return null;
            
            // Resolve the binaries path before searching
            var resolvedBinariesPath = pathService?.ResolvePath(binariesPath) ?? binariesPath;
            
            if (Directory.Exists(resolvedBinariesPath))
            {
                var winFolders = Directory.GetDirectories(resolvedBinariesPath, "Win*");
                
                // For GamePass games, prefer WinGDK over Win64 since mods install there
                string winFolder;
                if (game.Platform == "GamePass" && winFolders.Length > 1)
                {
                    winFolder = winFolders.FirstOrDefault(f => Path.GetFileName(f).Equals("WinGDK", StringComparison.OrdinalIgnoreCase))
                                ?? winFolders.FirstOrDefault();
                }
                else
                {
                    winFolder = winFolders.FirstOrDefault();
                }
                
                // Resolve the Win folder if found
                if (winFolder != null && pathService != null)
                {
                    return pathService.ResolvePath(winFolder);
                }
                
                return winFolder;
            }
            return null;
        }

        /// <summary>
        /// Gets the UE4SS path for the game.
        /// </summary>
        /// <param name="game">The game to get the UE4SS path for.</param>
        /// <param name="pathService">Optional path resolution service for resolving symlinks.</param>
        /// <returns>The resolved UE4SS path, or null if not found.</returns>
        public static string GetUE4SSPath(Game game, IPathResolutionService pathService = null)
        {
            var winFolder = FindWinFolder(game, pathService);
            if (winFolder == null) return null;
            
            var ue4ssPath = Path.Combine(winFolder, "ue4ss");
            
            // Resolve the UE4SS path
            if (pathService != null)
            {
                return pathService.ResolvePath(ue4ssPath);
            }
            
            return ue4ssPath;
        }

        public static string GetConfigPath(Game game, IPathResolutionService pathService = null)
        {
            var ue4ssPath = GetUE4SSPath(game, pathService);
            if (ue4ssPath != null)
            {
                var configPath = Path.Combine(ue4ssPath, "Mods", "UltraPlusExtensions", "scripts", "config", "UltraPlusConfig.ini");
                
                // Resolve the config path
                var resolvedConfigPath = pathService?.ResolvePath(configPath) ?? configPath;
                
                if (File.Exists(resolvedConfigPath))
                {
                    return resolvedConfigPath;
                }
                
                // Fallback: check next to game executable
                var executablePath = GetExecutablePath(game, pathService);
                if (!string.IsNullOrEmpty(executablePath))
                {
                    var executableDir = Path.GetDirectoryName(executablePath);
                    if (!string.IsNullOrEmpty(executableDir))
                    {
                        var fallbackPath = Path.Combine(executableDir, "UltraPlusConfig.ini");
                        var resolvedFallback = pathService?.ResolvePath(fallbackPath) ?? fallbackPath;
                        if (File.Exists(resolvedFallback))
                        {
                            return resolvedFallback;
                        }
                    }
                }
                
                return resolvedConfigPath; // Return original path even if it doesn't exist
            }
            return null;
        }

        public static string GetExecutablePath(Game game, IPathResolutionService pathService = null)
        {
            if (!string.IsNullOrEmpty(game.CachedExecutablePath))
            {
                // Verify cached path still exists (might be broken symlink now)
                var resolvedCached = pathService?.ResolvePath(game.CachedExecutablePath) ?? game.CachedExecutablePath;
                if (resolvedCached != null && File.Exists(resolvedCached))
                    return resolvedCached;
            }

            var exePath = game.Platform == "GamePass" && !string.IsNullOrEmpty(game.Config?.gamepass_exe_path)
                ? game.Config.gamepass_exe_path
                : game.Config?.exe_path;

            if (!string.IsNullOrEmpty(exePath))
            {
                var fullExePath = Path.Combine(game.Path, exePath.Replace('/', '\\'));
                var resolvedExePath = pathService?.ResolvePath(fullExePath) ?? fullExePath;
                
                if (resolvedExePath != null && File.Exists(resolvedExePath))
                {
                    game.CachedExecutablePath = resolvedExePath;
                    return resolvedExePath;
                }
            }
            
            // Fallback: search for executable in WinFolder
            var winFolder = FindWinFolder(game, pathService);
            if (!string.IsNullOrEmpty(winFolder))
            {
                if (!string.IsNullOrEmpty(exePath))
                {
                    var executableName = Path.GetFileName(exePath);
                    var foundExe = SearchForExecutable(winFolder, executableName);
                    if (!string.IsNullOrEmpty(foundExe))
                    {
                        var resolvedFoundExe = pathService?.ResolvePath(foundExe) ?? foundExe;
                        game.CachedExecutablePath = resolvedFoundExe;
                        return resolvedFoundExe;
                    }
                }
                
                // Final fallback: first exe in WinFolder
                var firstExe = Directory.GetFiles(winFolder, "*.exe").FirstOrDefault();
                if (!string.IsNullOrEmpty(firstExe))
                {
                    var resolvedFirstExe = pathService?.ResolvePath(firstExe) ?? firstExe;
                    game.CachedExecutablePath = resolvedFirstExe;
                    return resolvedFirstExe;
                }
            }
            
            return null;
        }
        
        private static string SearchForExecutable(string rootPath, string executableName)
        {
            try
            {
                var searchPattern = executableName.EndsWith(".exe", StringComparison.OrdinalIgnoreCase) 
                    ? executableName 
                    : executableName + ".exe";
                    
                var files = Directory.GetFiles(rootPath, searchPattern, SearchOption.AllDirectories);
                return files.FirstOrDefault();
            }
            catch
            {
                return null;
            }
        }

        public static string GetLaunchPath(Game game, IPathResolutionService pathService = null)
        {
            if (game.Platform == "GamePass")
            {
                var launchHelper = Path.Combine(game.Path, "Content", "GameLaunchHelper.exe");
                var resolvedLaunchHelper = pathService?.ResolvePath(launchHelper) ?? launchHelper;
                if (resolvedLaunchHelper != null && File.Exists(resolvedLaunchHelper))
                    return resolvedLaunchHelper;
            }
            return GetExecutablePath(game, pathService);
        }
        
        public static string FindDlssDllDirectory(Game game, IPathResolutionService pathService = null)
        {
            if (!string.IsNullOrEmpty(game.CachedDlssDllPath))
            {
                var resolvedCached = pathService?.ResolvePath(game.CachedDlssDllPath) ?? game.CachedDlssDllPath;
                if (resolvedCached != null && Directory.Exists(resolvedCached))
                    return resolvedCached;
            }
            
            if (!string.IsNullOrEmpty(game.Config?.dlss_dll_path))
            {
                var configPath = Path.Combine(game.Path, game.Config.dlss_dll_path);
                var configDir = Path.GetDirectoryName(configPath);
                var resolvedConfigDir = pathService?.ResolvePath(configDir) ?? configDir;
                
                if (resolvedConfigDir != null && Directory.Exists(resolvedConfigDir) && 
                    File.Exists(Path.Combine(resolvedConfigDir, "nvngx_dlss.dll")))
                {
                    game.CachedDlssDllPath = resolvedConfigDir;
                    return resolvedConfigDir;
                }
            }
            
            try
            {
                var found = Directory.GetFiles(game.Path, "nvngx_dlss.dll", SearchOption.AllDirectories).FirstOrDefault();
                if (found != null)
                {
                    var dir = Path.GetDirectoryName(found);
                    var resolvedDir = pathService?.ResolvePath(dir) ?? dir;
                    game.CachedDlssDllPath = resolvedDir;
                    return resolvedDir;
                }
            }
            catch { }
            
            return null;
        }
    }
}