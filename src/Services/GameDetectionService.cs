using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Microsoft.Win32;
using UltraPlusModManager.Models;
using UltraPlusModManager.Data;
using UltraPlusModManager.Services;

namespace UltraPlusModManager.Services
{
    public class GameDetectionService
    {
        public GameDetectionService()
        {
        }

        public (List<Game> DetectedGames, List<string> NotDetectedGames) DetectGamesWithNotFound()
        {
            var detectedGames = DetectGames();
            var notDetectedGames = new List<string>();
            
            var detectedGameNames = detectedGames.Select(g => g.Name).ToHashSet();
            
            foreach (var supportedGame in GameDatabase.SupportedGames)
            {
                if (!detectedGameNames.Contains(supportedGame.Key))
                {
                    notDetectedGames.Add(supportedGame.Value.game_name ?? supportedGame.Key);
                }
            }
            
            return (detectedGames, notDetectedGames);
        }
        
        public List<Game> DetectGames()
        {
            var games = new List<Game>();
            var seenPaths = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            
            // Load manual games first to prioritize them
            var manualGames = LoadManualGames(seenPaths);
            games.AddRange(manualGames);
            
            var steamGames = DetectSteamGames(seenPaths);
            var gamePassGames = DetectGamePassGames(seenPaths);
            var epicGames = DetectEpicGames(seenPaths);
            
            games.AddRange(steamGames);
            games.AddRange(gamePassGames);
            games.AddRange(epicGames);
            
            var registryGames = DetectRegistryGames(games);
            games.AddRange(registryGames);
            
            return games;
        }
        
        private List<Game> LoadManualGames(HashSet<string> seenPaths)
        {
            var games = new List<Game>();
            try
            {
                var dataService = new DataPersistenceService();
                var manualGames = dataService.LoadData<Dictionary<string, string>>("manual_games.json");
                foreach (var entry in manualGames)
                {
                    if (!Directory.Exists(entry.Value) || !seenPaths.Add(entry.Value)) continue;
                    if (!GameDatabase.SupportedGames.TryGetValue(entry.Key, out var config)) continue;
                    
                    var platform = entry.Value.Contains("WindowsApps", StringComparison.OrdinalIgnoreCase) ||
                                   entry.Value.Contains("XboxGames", StringComparison.OrdinalIgnoreCase) ||
                                   File.Exists(Path.Combine(entry.Value, "GameLaunchHelper.exe")) ? "GamePass" : "Manual";
                    
                    var (hasPak, hasUE4SS, winFolder) = CheckUltraPlusComponents(entry.Value, config, platform);
                    games.Add(new Game
                    {
                        Name = entry.Key,
                        DisplayName = !string.IsNullOrEmpty(config.full_name) ? config.full_name : config.game_name,
                        Path = entry.Value,
                        Platform = platform,
                        IsInstalled = true,
                        HasUltraPlus = hasPak || hasUE4SS,
                        HasUltraPlusPak = hasPak,
                        HasUltraPlusUE4SS = hasUE4SS,
                        Config = config,
                        ThumbnailPath = GetPackagedThumbnail(entry.Key),
                        CachedUE4SSPath = winFolder != null ? Path.Combine(winFolder, "ue4ss") : null
                    });
                }
            }
            catch { }
            return games;
        }

        private List<Game> DetectSteamGames(HashSet<string> seenPaths = null)
        {
            var games = new List<Game>();
            seenPaths ??= new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            try
            {
                using var key = Registry.LocalMachine.OpenSubKey(@"SOFTWARE\WOW6432Node\Valve\Steam");
                var steamPath = key?.GetValue("InstallPath")?.ToString();
                if (steamPath == null) return games;

                var libraryFoldersPath = Path.Combine(steamPath, "steamapps", "libraryfolders.vdf");
                if (!File.Exists(libraryFoldersPath)) return games;

                // Parse VDF format for all library paths
                var libraryPaths = ParseSteamLibraryPaths(libraryFoldersPath, steamPath);

                foreach (var libraryPath in libraryPaths)
                {
                    var commonPath = Path.Combine(libraryPath, "common");
                    if (Directory.Exists(commonPath))
                    {
                        games.AddRange(ScanForSupportedGames(commonPath, "Steam", libraryPath, seenPaths));
                    }
                }
            }
            catch { }
            return games;
        }

        private List<string> ParseSteamLibraryPaths(string vdfPath, string steamPath)
        {
            var libraryPaths = new List<string>();
            var defaultPath = Path.Combine(steamPath, "steamapps");
            
            try
            {
                var content = File.ReadAllText(vdfPath);
                var lines = content.Split(new[] { '\r', '\n' }, StringSplitOptions.RemoveEmptyEntries);
                
                bool inLibrarySection = false;
                int braceDepth = 0;
                
                foreach (var rawLine in lines)
                {
                    var line = rawLine.Trim();
                    if (string.IsNullOrEmpty(line)) continue;
                    
                    // Track brace depth for nested sections
                    if (line == "{")
                    {
                        braceDepth++;
                        continue;
                    }
                    if (line == "}")
                    {
                        braceDepth--;
                        if (braceDepth <= 1) inLibrarySection = false;
                        continue;
                    }
                    
                    // Check if we're entering a library section (numbered entries like "1", "2", etc.)
                    if (braceDepth == 1 && line.StartsWith('"') && line.EndsWith('"'))
                    {
                        var sectionName = line.Trim('"');
                        if (int.TryParse(sectionName, out _))
                        {
                            inLibrarySection = true;
                        }
                        continue;
                    }
                    
                    // Extract path from library sections
                    if (inLibrarySection && braceDepth == 2 && line.Contains("\"path\""))
                    {
                        var pathMatch = System.Text.RegularExpressions.Regex.Match(line, @"""path""\s*""([^""]+)""");
                        if (pathMatch.Success)
                        {
                            var path = pathMatch.Groups[1].Value.Replace("\\\\", "\\");
                            var steamappsPath = Path.Combine(path, "steamapps");
                            if (Directory.Exists(path) && !libraryPaths.Contains(steamappsPath, StringComparer.OrdinalIgnoreCase))
                            {
                                libraryPaths.Add(steamappsPath);
                            }
                        }
                    }
                }
            }
            catch { }
            
            if (!libraryPaths.Contains(defaultPath, StringComparer.OrdinalIgnoreCase))
                libraryPaths.Insert(0, defaultPath);
            
            return libraryPaths;
        }

        private List<Game> DetectGamePassGames(HashSet<string> seenPaths = null)
        {
            var games = new List<Game>();
            seenPaths ??= new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            var drives = DriveInfo.GetDrives().Where(d => d.DriveType == DriveType.Fixed).Select(d => d.Name);
            
            var gamePassPaths = new List<string>();
            
            // Add default paths
            foreach (var drive in drives)
            {
                gamePassPaths.Add(Path.Combine(drive, "XboxGames"));
            }
            
            // Add WindowsApps from ProgramFiles
            var programFiles = Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles);
            if (!string.IsNullOrEmpty(programFiles))
            {
                gamePassPaths.Add(Path.Combine(programFiles, "WindowsApps"));
            }
            
            // Add custom paths from user preferences
            try
            {
                var dataService = new DataPersistenceService();
                var preferences = dataService.LoadData<Models.UserPreferences>("preferences.json");
                gamePassPaths.AddRange(preferences.CustomGamePassPaths);
            }
            catch { }

            foreach (var path in gamePassPaths)
            {
                if (Directory.Exists(path))
                {
                    games.AddRange(ScanForSupportedGames(path, "GamePass", null, seenPaths));
                }
            }
            return games;
        }

        private List<Game> DetectEAGames()
        {
            var games = new List<Game>();
            var seenPaths = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            
            var programFiles = Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles);
            if (!string.IsNullOrEmpty(programFiles))
            {
                var eaPath = Path.Combine(programFiles, "EA Games");
                if (Directory.Exists(eaPath))
                {
                    games.AddRange(ScanForSupportedGames(eaPath, "EA", null, seenPaths));
                }
            }
            return games;
        }

        private List<Game> DetectEpicGames(HashSet<string> seenPaths = null)
        {
            var games = new List<Game>();
            seenPaths ??= new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            
            try
            {
                var epicDataPath = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.CommonApplicationData), "Epic", "UnrealEngineLauncher", "LauncherInstalled.dat");
                if (File.Exists(epicDataPath))
                {
                    var json = File.ReadAllText(epicDataPath);
                    var data = System.Text.Json.JsonSerializer.Deserialize<EpicLauncherData>(json);
                    
                    foreach (var install in data.InstallationList)
                    {
                        if (!string.IsNullOrEmpty(install.InstallLocation) && Directory.Exists(install.InstallLocation) && seenPaths.Add(install.InstallLocation))
                        {
                            var dirName = Path.GetFileName(install.InstallLocation);
                            var matchedGame = FindMatchingGame(dirName);
                            if (matchedGame != null)
                            {
                                var game = ScanForSupportedGame(install.InstallLocation, matchedGame.Value, "Epic");
                                if (game != null)
                                {
                                    games.Add(game);
                                }
                            }
                        }
                    }
                }
            }
            catch { }
            
            return games;
        }
        
        private List<Game> DetectGOGGames()
        {
            var games = new List<Game>();
            var seenPaths = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            
            try
            {
                using var key = Registry.LocalMachine.OpenSubKey(@"SOFTWARE\WOW6432Node\GOG.com\Games");
                if (key != null)
                {
                    foreach (var subKeyName in key.GetSubKeyNames())
                    {
                        using var gameKey = key.OpenSubKey(subKeyName);
                        var gamePath = gameKey?.GetValue("path")?.ToString();
                        if (!string.IsNullOrEmpty(gamePath) && Directory.Exists(gamePath) && seenPaths.Add(gamePath))
                        {
                            games.AddRange(ScanForSupportedGames(gamePath, "GOG", null, seenPaths));
                        }
                    }
                }
            }
            catch { }
            
            return games;
        }

        private List<Game> ScanForSupportedGames(string basePath, string platform, string libraryPath = null, HashSet<string> seenPaths = null)
        {
            var games = new List<Game>();

            try
            {
                // Skip user profile directories
                var userProfile = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
                if (!string.IsNullOrEmpty(userProfile) && basePath.StartsWith(userProfile, StringComparison.OrdinalIgnoreCase))
                {
                    return games;
                }
                
                foreach (var dir in Directory.GetDirectories(basePath))
                {
                    var dirName = Path.GetFileName(dir);
                    var matchedGame = FindMatchingGame(dirName);

                    if (matchedGame != null && (seenPaths?.Add(dir) ?? true))
                    {
                        var config = matchedGame.Value.Value;
                        var gameKey = matchedGame.Value.Key;
                        
                        var displayName = !string.IsNullOrEmpty(config.full_name) ? config.full_name : config.game_name;
                        System.Diagnostics.Debug.WriteLine($"Game {gameKey}: full_name='{config.full_name}', game_name='{config.game_name}', displayName='{displayName}'");
                        
                        // Get Steam app ID and validate executable exists
                        string steamAppId = null;
                        if (platform == "Steam" && libraryPath != null)
                        {
                            steamAppId = GetSteamAppId(dirName, libraryPath);
                            if (string.IsNullOrEmpty(steamAppId))
                                continue;
                                
                            // Check if executable exists using stored data
                            if (!string.IsNullOrEmpty(config.exe_path))
                            {
                                var exePath = Path.Combine(dir, config.exe_path);
                                if (!File.Exists(exePath))
                                    continue;
                            }
                        }
                        
                        var gamePath = dir;
                        var (hasPak, hasUE4SS, winFolder) = CheckUltraPlusComponents(gamePath, config, platform, gameKey);
                                                
                        var game = new Game
                        {
                            Name = gameKey,
                            DisplayName = string.IsNullOrEmpty(displayName) ? dirName : displayName,
                            Path = gamePath,
                            Platform = platform,
                            IsInstalled = true,
                            HasUltraPlus = hasPak || hasUE4SS,
                            HasUltraPlusPak = hasPak,
                            HasUltraPlusUE4SS = hasUE4SS,
                            Config = config,
                            ThumbnailPath = GetPackagedThumbnail(matchedGame.Value.Key)
                        };
                        
                        // Cache UE4SS path during detection
                        if (winFolder != null)
                            game.CachedUE4SSPath = Path.Combine(winFolder, "ue4ss");
                        
                        // Set Steam app ID
                        if (!string.IsNullOrEmpty(steamAppId))
                            game.SteamAppId = steamAppId;
                            
                        games.Add(game);
                    }
                }
            }
            catch { }
            return games;
        }
        
        private string GetSteamExecutableName(string gameFolderName, string libraryPath)
        {
            try
            {
                var manifestFiles = Directory.GetFiles(libraryPath, "appmanifest_*.acf");
                foreach (var manifestFile in manifestFiles)
                {
                    var content = File.ReadAllText(manifestFile);
                    if (content.Contains($"\"{gameFolderName}\""))
                    {
                        var lines = content.Split('\n');
                        foreach (var line in lines)
                        {
                            if (line.Contains("\"executable\""))
                            {
                                var start = line.IndexOf('"', line.IndexOf("executable") + 10) + 1;
                                var end = line.IndexOf('"', start);
                                if (end > start)
                                {
                                    return line.Substring(start, end - start);
                                }
                            }
                        }
                    }
                }
            }
            catch { }
            return null;
        }
        
        private string GetSteamGameName(string gameFolderName, string libraryPath)
        {
            try
            {
                var manifestFiles = Directory.GetFiles(libraryPath, "appmanifest_*.acf");
                foreach (var manifestFile in manifestFiles)
                {
                    var content = File.ReadAllText(manifestFile);
                    if (content.Contains($"\"{gameFolderName}\""))
                    {
                        var lines = content.Split('\n');
                        foreach (var line in lines)
                        {
                            if (line.Contains("\"name\""))
                            {
                                var nameStart = line.IndexOf("\"name\"");
                                var valueStart = line.IndexOf('"', nameStart + 6);
                                var valueEnd = line.IndexOf('"', valueStart + 1);
                                if (valueEnd > valueStart)
                                {
                                    return line.Substring(valueStart + 1, valueEnd - valueStart - 1);
                                }
                            }
                        }
                    }
                }
            }
            catch { }
            return null;
        }
        
        private string GetSteamAppId(string gameFolderName, string libraryPath)
        {
            try
            {
                var manifestFiles = Directory.GetFiles(libraryPath, "appmanifest_*.acf");
                foreach (var manifestFile in manifestFiles)
                {
                    var content = File.ReadAllText(manifestFile);
                    if (content.Contains($"\"{gameFolderName}\""))
                    {
                        var fileName = Path.GetFileNameWithoutExtension(manifestFile);
                        return fileName.Replace("appmanifest_", "");
                    }
                }
            }
            catch { }
            return null;
        }

        private KeyValuePair<string, GameConfig>? FindMatchingGame(string dirName)
        {
            System.Diagnostics.Debug.WriteLine($"Trying to match directory: {dirName}");
            
            // First pass: exact matches only
            foreach (var game in GameDatabase.SupportedGames)
            {
                if (!string.IsNullOrEmpty(game.Value.install_folder) && 
                    dirName.Equals(game.Value.install_folder, StringComparison.OrdinalIgnoreCase))
                {
                    System.Diagnostics.Debug.WriteLine($"Matched by install_folder: {game.Key}");
                    return game;
                }
                
                if (!string.IsNullOrEmpty(game.Value.gamepass_install_folder) && 
                    dirName.Equals(game.Value.gamepass_install_folder, StringComparison.OrdinalIgnoreCase))
                {
                    System.Diagnostics.Debug.WriteLine($"Matched by gamepass_install_folder: {game.Key}");
                    return game;
                }
            }
            
            // Second pass: other matching methods
            foreach (var game in GameDatabase.SupportedGames)
            {
                // For EA games, check if the great-grandparent directory name matches (EA Games/GameName)
                var currentPath = dirName;
                for (int i = 0; i < 4; i++)
                {
                    currentPath = Path.GetDirectoryName(currentPath);
                    if (currentPath == null) break;
                    var folderName = Path.GetFileName(currentPath);
                    if (!string.IsNullOrEmpty(game.Value.install_folder) && 
                        folderName != null &&
                        folderName.Equals(game.Value.install_folder, StringComparison.OrdinalIgnoreCase))
                    {
                        System.Diagnostics.Debug.WriteLine($"Matched by ancestor directory: {game.Key}");
                        return game;
                    }
                }
                
                // Fallback to search terms
                if (GameDatabase.GameSearchTerms.TryGetValue(game.Key, out var searchTerms))
                {
                    if (searchTerms.Any(term => dirName.Equals(term, StringComparison.OrdinalIgnoreCase)))
                    {
                        System.Diagnostics.Debug.WriteLine($"Matched by exact search terms: {game.Key}");
                        return game;
                    }
                }
            }
            
            // Third pass: partial matches as last resort
            foreach (var game in GameDatabase.SupportedGames)
            {
                if (GameDatabase.GameSearchTerms.TryGetValue(game.Key, out var searchTerms))
                {
                    if (searchTerms.Any(term => 
                    {
                        // Single word terms require exact match, unless camelCase (2+ uppercase letters)
                        if (!term.Contains(' '))
                        {
                            var uppercaseCount = term.Count(char.IsUpper);
                            return uppercaseCount >= 2 ? 
                                dirName.Contains(term, StringComparison.OrdinalIgnoreCase) :
                                dirName.Equals(term, StringComparison.OrdinalIgnoreCase);
                        }
                        // Multi-word terms allow partial match
                        return dirName.Contains(term, StringComparison.OrdinalIgnoreCase);
                    }))
                    {
                        System.Diagnostics.Debug.WriteLine($"Matched by partial search terms: {game.Key}");
                        return game;
                    }
                }
            }
            
            System.Diagnostics.Debug.WriteLine($"No match found for: {dirName}");
            return null;
        }

        public (bool hasPak, bool hasUE4SS, string winFolder) CheckUltraPlusComponents(string gamePath, GameConfig config, string platform = "", string gameKey = null)
        {
            var game = new Game { Path = gamePath, Config = config, Platform = platform };
            
            if (config?.install_root_only == true)
            {
                try
                {
                    var dataService = new DataPersistenceService();
                    var registry = dataService.LoadData<InstallRegistry>("install_registry.json");
                    var hasMod = registry.Installations.ContainsKey(gameKey);
                    return (hasMod, false, null);
                }
                catch { }
                return (false, false, null);
            }
            
            var modsPath = GamePathService.GetPakModsPath(game);
            var hasPak = false;
            if (Directory.Exists(modsPath))
            {
                hasPak = Directory.GetFiles(modsPath, "*.pak")
                    .Any(f => Path.GetFileName(f).Contains("UltraPlus", StringComparison.OrdinalIgnoreCase));
            }
            
            // Also check main Paks directory
            if (!hasPak)
            {
                var paksPath = Path.GetDirectoryName(modsPath);
                if (Directory.Exists(paksPath))
                {
                    hasPak = Directory.GetFiles(paksPath, "*.pak")
                        .Any(f => Path.GetFileName(f).Contains("UltraPlus", StringComparison.OrdinalIgnoreCase));
                }
            }
            
            var winFolder = GamePathService.FindWinFolder(game);
            var hasUE4SS = false;
            if (winFolder != null)
            {
                var ue4ssExtensionsPath = Path.Combine(winFolder, "ue4ss", "Mods", "UltraPlusExtensions");
                hasUE4SS = Directory.Exists(ue4ssExtensionsPath);
                System.Diagnostics.Debug.WriteLine($"Checking UE4SS path: {ue4ssExtensionsPath}, exists: {hasUE4SS}");
            }
            else
            {
                System.Diagnostics.Debug.WriteLine($"No Win folder found in game binaries");
            }
            
            return (hasPak, hasUE4SS, winFolder);
        }
        
        private string GetPackagedThumbnail(string gameKey)
        {
            var appDataPath = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "UltraPlusManager", "Thumbnails", $"{gameKey}.jpg");
            if (File.Exists(appDataPath))
                return appDataPath;
            return $"ms-appx:///Assets/Thumbnails/{gameKey}.jpg";
        }
        
        private List<Game> DetectRegistryGames(List<Game> existingGames = null)
        {
            var games = new List<Game>();
            var scannedPaths = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            var detectedGameKeys = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            var steamAppIds = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            
            // Add existing games to avoid duplicates
            if (existingGames != null)
            {
                foreach (var game in existingGames)
                {
                    scannedPaths.Add(game.Path);
                    detectedGameKeys.Add(game.Name);
                }
            }
            var registryKeys = new[]
            {
                Registry.CurrentUser.OpenSubKey(@"SOFTWARE\Microsoft\Windows\CurrentVersion\Uninstall"),
                Registry.LocalMachine.OpenSubKey(@"SOFTWARE\Microsoft\Windows\CurrentVersion\Uninstall"),
                Registry.LocalMachine.OpenSubKey(@"SOFTWARE\WOW6432Node\Microsoft\Windows\CurrentVersion\Uninstall")
            };
            
            foreach (var key in registryKeys)
            {
                try
                {
                    if (key != null)
                    {
                        foreach (var subKeyName in key.GetSubKeyNames())
                        {
                            using var appKey = key.OpenSubKey(subKeyName);
                            if (appKey == null) continue;
                            
                            var installLocation = appKey.GetValue("InstallLocation")?.ToString();
                            if (string.IsNullOrEmpty(installLocation) || !Directory.Exists(installLocation)) continue;
                            
                            var helpLink = appKey.GetValue("HelpLink")?.ToString() ?? "";
                            var uninstallString = appKey.GetValue("UninstallString")?.ToString() ?? "";
                            
                            var platform = "Unknown";
                            if (installLocation.Contains("steamapps", StringComparison.OrdinalIgnoreCase) ||
                                helpLink.Contains("steam", StringComparison.OrdinalIgnoreCase) ||
                                uninstallString.Contains("steam", StringComparison.OrdinalIgnoreCase))
                                platform = "Steam";
                            else if (installLocation.Contains("GOG Galaxy") ||
                                     helpLink.Contains("gog.com", StringComparison.OrdinalIgnoreCase) ||
                                     uninstallString.Contains("GOG Galaxy"))
                                platform = "GOG";
                            else if (installLocation.Contains("EA Games", StringComparison.OrdinalIgnoreCase) ||
                                     helpLink.Contains("ea.com", StringComparison.OrdinalIgnoreCase) ||
                                     uninstallString.Contains("EAInstaller"))
                                platform = "EA";
                            else if (helpLink.Contains("epicgames.com", StringComparison.OrdinalIgnoreCase) ||
                                     uninstallString.Contains("Epic", StringComparison.OrdinalIgnoreCase))
                                platform = "Epic";
                            
                            var dirName = Path.GetFileName(installLocation.TrimEnd('\\'));
                            var matchedGame = FindMatchingGame(dirName);
                            if (matchedGame != null && scannedPaths.Add(installLocation))
                            {
                                // Collect Steam app ID for this specific install location
                                var steamAppId = "";
                                if (platform == "Steam" && uninstallString.Contains("steam://uninstall/"))
                                {
                                    var match = System.Text.RegularExpressions.Regex.Match(uninstallString, @"steam://uninstall/(\d+)");
                                    if (match.Success)
                                    {
                                        steamAppId = match.Groups[1].Value;
                                    }
                                }
                                
                                var game = ScanForSupportedGame(installLocation, matchedGame.Value, platform);
                                if (game != null && detectedGameKeys.Add(matchedGame.Value.Key))
                                {
                                    if (!string.IsNullOrEmpty(steamAppId))
                                    {
                                        game.SteamAppId = steamAppId;
                                    }
                                    games.Add(game);
                                }
                            }
                        }
                    }
                }
                catch { }
                finally
                {
                    key?.Dispose();
                }
            }
            
            // Scan MuiCache for game executables
            try
            {
                using var muiKey = Registry.CurrentUser.OpenSubKey(@"Software\Classes\Local Settings\Software\Microsoft\Windows\Shell\MuiCache");
                if (muiKey != null)
                {
                    foreach (var valueName in muiKey.GetValueNames())
                    {
                        if (valueName.EndsWith(".FriendlyAppName", StringComparison.OrdinalIgnoreCase))
                        {
                            var gameName = muiKey.GetValue(valueName)?.ToString();
                            var exePath = valueName.Substring(0, valueName.Length - ".FriendlyAppName".Length);
                            
                            if (!string.IsNullOrEmpty(gameName) && File.Exists(exePath))
                            {
                                var matchedGame = FindMatchingGameByName(gameName);
                                if (matchedGame != null)
                                {
                                    var gameDir = GetGameRootFromExecutable(exePath, matchedGame.Value.Value);
                                    if (!string.IsNullOrEmpty(gameDir) && Directory.Exists(gameDir) && scannedPaths.Add(gameDir))
                                    {
                                        var game = ScanForSupportedGame(gameDir, matchedGame.Value, "Unknown");
                                        if (game != null && detectedGameKeys.Add(matchedGame.Value.Key))
                                        {
                                            game.CachedExecutablePath = exePath;
                                            games.Add(game);
                                        }
                                    }
                                }
                            }
                        }
                    }
                }
            }
            catch { }
            
            return games;
        }
        
        private Game ScanForSupportedGame(string gamePath, KeyValuePair<string, GameConfig> matchedGame, string platform)
        {
            try
            {
                var config = matchedGame.Value;
                var gameKey = matchedGame.Key;
                var displayName = !string.IsNullOrEmpty(config.full_name) ? config.full_name : config.game_name;
                
                var (hasPak, hasUE4SS, winFolder) = CheckUltraPlusComponents(gamePath, config, platform, gameKey);

                var game = new Game
                {
                    Name = gameKey,
                    DisplayName = string.IsNullOrEmpty(displayName) ? Path.GetFileName(gamePath) : displayName,
                    Path = gamePath,
                    Platform = platform,
                    IsInstalled = true,
                    HasUltraPlus = hasPak || hasUE4SS,
                    HasUltraPlusPak = hasPak,
                    HasUltraPlusUE4SS = hasUE4SS,
                    Config = config,
                    ThumbnailPath = GetPackagedThumbnail(matchedGame.Key)
                };
                
                // Cache UE4SS path during detection
                if (winFolder != null)
                    game.CachedUE4SSPath = Path.Combine(winFolder, "ue4ss");
                    
                return game;
            }
            catch { }
            return null;
        }
        
        public KeyValuePair<string, GameConfig>? FindMatchingGameByName(string gameName)
        {
            try
            {
                if (string.IsNullOrEmpty(gameName))
                {
                    return null;
                }
                
                foreach (var game in GameDatabase.SupportedGames)
                {
                    if (!string.IsNullOrEmpty(game.Value.install_folder) && 
                        gameName.Equals(game.Value.install_folder, StringComparison.OrdinalIgnoreCase))
                    {
                        return game;
                    }
                    
                    if (GameDatabase.GameSearchTerms.TryGetValue(game.Key, out var searchTerms))
                    {
                        if (searchTerms.Any(term => gameName.Contains(term, StringComparison.OrdinalIgnoreCase)))
                        {
                            return game;
                        }
                    }
                }
            }
            catch (Exception ex)
            {
                System.Diagnostics.Debug.WriteLine($"FindMatchingGameByName failed: {ex.Message}");
            }
            return null;
        }
        
        private string GetGameRootFromExecutable(string exePath, GameConfig config)
        {
            var exeDir = Path.GetDirectoryName(exePath);
            if (string.IsNullOrEmpty(exeDir)) return null;
            
            // Work backwards using ue_game_path
            if (!string.IsNullOrEmpty(config.ue_game_path))
            {
                var current = exeDir;
                while (current != null && !current.EndsWith(config.ue_game_path, StringComparison.OrdinalIgnoreCase))
                {
                    current = Path.GetDirectoryName(current);
                }
                if (current != null)
                {
                    return Path.GetDirectoryName(current);
                }
            }
            
            return Path.GetDirectoryName(Path.GetDirectoryName(exeDir));
        }
        
        private class EpicLauncherData
        {
            public EpicInstallation[] InstallationList { get; set; }
        }
        
        private class EpicInstallation
        {
            public string InstallLocation { get; set; }
        }
        


    }
}