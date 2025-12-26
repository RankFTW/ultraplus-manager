using System;
using System.IO;
using System.Linq;
using UltraPlusModManager.Models;

namespace UltraPlusModManager.Services
{
    public static class GamePathService
    {
        public static string GetGameContentPath(Game game)
        {
            var basePath = game.Platform == "EA" 
                ? Path.Combine(game.Path, "x64", "Windows", game.Config?.ue_game_path ?? "")
                : game.Platform == "GamePass"
                    ? Path.Combine(game.Path, "Content", game.Config?.ue_game_path ?? "")
                    : game.Config?.exe_path?.StartsWith("Windows/", StringComparison.OrdinalIgnoreCase) == true
                        ? Path.Combine(game.Path, "Windows", game.Config?.ue_game_path ?? "")
                        : Path.Combine(game.Path, game.Config?.ue_game_path ?? "");
            
            return basePath;
        }

        public static string GetInstallPath(Game game)
        {
            var basePath = game.Platform == "EA" 
                ? Path.Combine(game.Path, "x64", "Windows")
                : game.Platform == "GamePass"
                    ? Path.Combine(game.Path, "Content")
                    : game.Config?.exe_path?.StartsWith("Windows/", StringComparison.OrdinalIgnoreCase) == true
                        ? Path.Combine(game.Path, "Windows")
                        : game.Path;
            
            return basePath;
        }

        public static string GetPakModsPath(Game game)
        {
            var contentPath = GetGameContentPath(game);
            return Path.Combine(contentPath, "Content", "Paks", "~mods");
        }

        public static string GetBinariesPath(Game game)
        {
            var contentPath = GetGameContentPath(game);
            return Path.Combine(contentPath, "Binaries");
        }

        public static string FindWinFolder(Game game)
        {
            var binariesPath = GetBinariesPath(game);
            
            if (Directory.Exists(binariesPath))
            {
                var winFolders = Directory.GetDirectories(binariesPath, "Win*");
                return winFolders.FirstOrDefault();
            }
            return null;
        }

        public static string GetUE4SSPath(Game game)
        {
            var winFolder = FindWinFolder(game);
            return winFolder != null ? Path.Combine(winFolder, "ue4ss") : null;
        }

        public static string GetConfigPath(Game game)
        {
            var ue4ssPath = GetUE4SSPath(game);
            if (ue4ssPath != null)
            {
                var configPath = Path.Combine(ue4ssPath, "Mods", "UltraPlusExtensions", "scripts", "config", "UltraPlusConfig.ini");
                if (File.Exists(configPath))
                {
                    return configPath;
                }
                
                // Fallback: check next to game executable
                var executablePath = GetExecutablePath(game);
                if (!string.IsNullOrEmpty(executablePath))
                {
                    var executableDir = Path.GetDirectoryName(executablePath);
                    if (!string.IsNullOrEmpty(executableDir))
                    {
                        var fallbackPath = Path.Combine(executableDir, "UltraPlusConfig.ini");
                        if (File.Exists(fallbackPath))
                        {
                            return fallbackPath;
                        }
                    }
                }
                
                return configPath; // Return original path even if it doesn't exist
            }
            return null;
        }

        public static string GetExecutablePath(Game game)
        {
            if (!string.IsNullOrEmpty(game.CachedExecutablePath))
                return game.CachedExecutablePath;

            var exePath = game.Platform == "GamePass" && !string.IsNullOrEmpty(game.Config?.gamepass_exe_path)
                ? game.Config.gamepass_exe_path
                : game.Config?.exe_path;

            if (!string.IsNullOrEmpty(exePath))
            {
                var fullExePath = Path.Combine(game.Path, exePath.Replace('/', '\\'));
                if (File.Exists(fullExePath))
                {
                    game.CachedExecutablePath = fullExePath;
                    return fullExePath;
                }
            }
            
            // Fallback: search for executable in WinFolder
            var winFolder = FindWinFolder(game);
            if (!string.IsNullOrEmpty(winFolder))
            {
                if (!string.IsNullOrEmpty(exePath))
                {
                    var executableName = Path.GetFileName(exePath);
                    var foundExe = SearchForExecutable(winFolder, executableName);
                    if (!string.IsNullOrEmpty(foundExe))
                    {
                        game.CachedExecutablePath = foundExe;
                        return foundExe;
                    }
                }
                
                // Final fallback: first exe in WinFolder
                var firstExe = Directory.GetFiles(winFolder, "*.exe").FirstOrDefault();
                if (!string.IsNullOrEmpty(firstExe))
                {
                    game.CachedExecutablePath = firstExe;
                    return firstExe;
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

        public static string GetLaunchPath(Game game)
        {
            if (game.Platform == "GamePass")
            {
                var launchHelper = Path.Combine(game.Path, "Content", "GameLaunchHelper.exe");
                if (File.Exists(launchHelper))
                    return launchHelper;
            }
            return GetExecutablePath(game);
        }
        
        public static string FindDlssDllDirectory(Game game)
        {
            if (!string.IsNullOrEmpty(game.CachedDlssDllPath) && Directory.Exists(game.CachedDlssDllPath))
                return game.CachedDlssDllPath;
            
            if (!string.IsNullOrEmpty(game.Config?.dlss_dll_path))
            {
                var configPath = Path.Combine(game.Path, game.Config.dlss_dll_path);
                var configDir = Path.GetDirectoryName(configPath);
                if (Directory.Exists(configDir) && File.Exists(Path.Combine(configDir, "nvngx_dlss.dll")))
                {
                    game.CachedDlssDllPath = configDir;
                    return configDir;
                }
            }
            
            try
            {
                var found = Directory.GetFiles(game.Path, "nvngx_dlss.dll", SearchOption.AllDirectories).FirstOrDefault();
                if (found != null)
                {
                    var dir = Path.GetDirectoryName(found);
                    game.CachedDlssDllPath = dir;
                    return dir;
                }
            }
            catch { }
            
            return null;
        }
    }
}