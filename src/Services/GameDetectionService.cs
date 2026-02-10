using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Security.Principal;
using System.Text;
using System.Xml;
using Microsoft.Win32;
using UltraPlusModManager.Models;
using UltraPlusModManager.Data;
using UltraPlusModManager.Services;
using Windows.Management.Deployment;

namespace UltraPlusModManager.Services
{
    public class GameDetectionService
    {
        private readonly IPathResolutionService _pathService;
        private readonly PathResolutionLog _pathLog;

        public GameDetectionService() : this(new PathResolutionService(), new PathResolutionLog())
        {
        }

        public GameDetectionService(IPathResolutionService pathService, PathResolutionLog pathLog)
        {
            _pathService = pathService ?? new PathResolutionService();
            _pathLog = pathLog ?? new PathResolutionLog();
        }

        /// <summary>
        /// Gets the path resolution log containing any issues encountered during detection.
        /// </summary>
        public PathResolutionLog PathLog => _pathLog;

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
                    // Resolve the manual game path in case it's a symlink
                    var resolvedPath = _pathService.ResolvePath(entry.Value);
                    if (resolvedPath == null)
                    {
                        _pathLog.AddIssue(entry.Value, PathResolutionError.BrokenSymlink,
                            $"Manual game path could not be resolved: {entry.Key}",
                            entry.Key);
                        continue;
                    }
                    
                    if (!Directory.Exists(resolvedPath) || !seenPaths.Add(resolvedPath)) continue;
                    if (!GameDatabase.SupportedGames.TryGetValue(entry.Key, out var config)) continue;
                    
                    var platform = resolvedPath.Contains("WindowsApps", StringComparison.OrdinalIgnoreCase) ||
                                   resolvedPath.Contains("XboxGames", StringComparison.OrdinalIgnoreCase) ||
                                   File.Exists(Path.Combine(resolvedPath, "GameLaunchHelper.exe")) ? "GamePass" : "Manual";
                    
                    var (hasPak, hasUE4SS, winFolder) = CheckUltraPlusComponents(resolvedPath, config, platform);
                    games.Add(new Game
                    {
                        Name = entry.Key,
                        DisplayName = !string.IsNullOrEmpty(config.full_name) ? config.full_name : config.game_name,
                        Path = resolvedPath,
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

                // Resolve Steam path in case it's a symlink
                var resolvedSteamPath = _pathService.ResolvePath(steamPath);
                if (resolvedSteamPath == null)
                {
                    _pathLog.AddIssue(steamPath, PathResolutionError.BrokenSymlink, 
                        "Steam installation path could not be resolved");
                    return games;
                }

                var libraryFoldersPath = Path.Combine(resolvedSteamPath, "steamapps", "libraryfolders.vdf");
                
                // Resolve the VDF file path
                var resolvedVdfPath = _pathService.ResolvePath(libraryFoldersPath);
                if (resolvedVdfPath == null || !File.Exists(resolvedVdfPath))
                {
                    return games;
                }

                // Parse VDF format for all library paths
                var libraryPaths = ParseSteamLibraryPaths(resolvedVdfPath, resolvedSteamPath);

                foreach (var libraryPath in libraryPaths)
                {
                    // Resolve each library path before scanning
                    var resolvedLibraryPath = _pathService.ResolvePath(libraryPath);
                    if (resolvedLibraryPath == null)
                    {
                        _pathLog.AddIssue(libraryPath, PathResolutionError.BrokenSymlink,
                            $"Steam library path could not be resolved: {libraryPath}");
                        continue;
                    }

                    var commonPath = Path.Combine(resolvedLibraryPath, "common");
                    var resolvedCommonPath = _pathService.ResolvePath(commonPath);
                    
                    if (resolvedCommonPath != null && Directory.Exists(resolvedCommonPath))
                    {
                        games.AddRange(ScanForSupportedGames(resolvedCommonPath, "Steam", resolvedLibraryPath, seenPaths));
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

            try
            {
                var packageManager = new PackageManager();
                var xboxPackages = packageManager.FindPackagesForUser(
                    WindowsIdentity.GetCurrent()?.User?.Value ?? string.Empty,
                    "Microsoft.GamingApp_8wekyb3d8bbwe"
                );
                if (!xboxPackages.Any()) return games;
            }
            catch { return games; }

            var gameNamesToFindPackages = new Dictionary<string, string>();
            var drives = DriveInfo.GetDrives();

            foreach (var drive in drives)
            {
                if (drive.DriveType == DriveType.Unknown || drive.DriveType == DriveType.Network || drive.DriveType == DriveType.CDRom)
                    continue;

                var gamingRootFile = Path.Combine(drive.RootDirectory.FullName, ".GamingRoot");
                if (!File.Exists(gamingRootFile)) continue;

                try
                {
                    var fileBytes = File.ReadAllBytes(gamingRootFile);
                    if (fileBytes.Length > 5 && fileBytes[0] == 'R' && fileBytes[1] == 'G' && fileBytes[2] == 'B' && fileBytes[3] == 'X')
                    {
                        var stringBuilder = new StringBuilder();
                        stringBuilder.Append(drive.RootDirectory.FullName);
                        for (var i = 5; i < fileBytes.Length; i++)
                        {
                            if (fileBytes[i] != 0)
                                stringBuilder.Append((char)fileBytes[i]);
                        }

                        var targetDir = stringBuilder.ToString();
                        
                        // Resolve the target directory in case it's a symlink
                        var resolvedTargetDir = _pathService.ResolvePath(targetDir);
                        if (resolvedTargetDir == null)
                        {
                            _pathLog.AddIssue(targetDir, PathResolutionError.BrokenSymlink,
                                $"GamePass gaming root directory could not be resolved: {targetDir}");
                            continue;
                        }
                        
                        if (!Directory.Exists(resolvedTargetDir)) continue;

                        foreach (var gameDirectory in Directory.GetDirectories(resolvedTargetDir))
                        {
                            // Resolve each game directory
                            var resolvedGameDir = _pathService.ResolvePath(gameDirectory);
                            if (resolvedGameDir == null) continue;
                            
                            var configFile = Path.Combine(resolvedGameDir, "Content", "MicrosoftGame.config");
                            if (!File.Exists(configFile)) continue;

                            try
                            {
                                var xmlDocument = new XmlDocument();
                                xmlDocument.Load(configFile);

                                var gameNode = xmlDocument.DocumentElement?.SelectSingleNode("/Game");
                                if (gameNode?.Attributes?["configVersion"] == null) continue;

                                var identityNode = gameNode.SelectSingleNode("Identity");
                                var identityNodeName = identityNode?.Attributes?["Name"]?.Value;
                                if (string.IsNullOrEmpty(identityNodeName)) continue;

                                gameNamesToFindPackages[identityNodeName] = resolvedGameDir;
                            }
                            catch { }
                        }
                    }
                }
                catch { }
            }

            try
            {
                var packageManager = new PackageManager();
                var packages = packageManager.FindPackagesForUser(WindowsIdentity.GetCurrent().User?.Value ?? string.Empty);

                foreach (var package in packages)
                {
                    if (package == null || package.IsFramework || package.IsResourcePackage) continue;

                    var packageName = package.Id?.Name ?? string.Empty;
                    if (!gameNamesToFindPackages.TryGetValue(packageName, out var gameDirectory)) continue;

                    var familyName = package.Id?.FamilyName ?? string.Empty;
                    if (string.IsNullOrEmpty(familyName) || !Directory.Exists(package.InstalledPath)) continue;

                    try
                    {
                        var appEntries = package.GetAppListEntriesAsync().GetAwaiter().GetResult();
                        if (appEntries.Count == 0) continue;
                    }
                    catch { continue; }

                    if (!seenPaths.Add(package.InstalledPath)) continue;

                    var dirName = Path.GetFileName(gameDirectory);
                    var matchedGame = FindMatchingGame(dirName);
                    if (matchedGame == null) continue;

                    var config = matchedGame.Value.Value;
                    var gameKey = matchedGame.Value.Key;
                    var displayName = !string.IsNullOrEmpty(config.full_name) ? config.full_name : config.game_name;

                    var (hasPak, hasUE4SS, winFolder) = CheckUltraPlusComponents(gameDirectory, config, "GamePass", gameKey);

                    var game = new Game
                    {
                        Name = gameKey,
                        DisplayName = string.IsNullOrEmpty(displayName) ? dirName : displayName,
                        Path = gameDirectory,
                        Platform = "GamePass",
                        IsInstalled = true,
                        HasUltraPlus = hasPak || hasUE4SS,
                        HasUltraPlusPak = hasPak,
                        HasUltraPlusUE4SS = hasUE4SS,
                        Config = config,
                        ThumbnailPath = GetPackagedThumbnail(gameKey)
                    };

                    if (winFolder != null)
                        game.CachedUE4SSPath = Path.Combine(winFolder, "ue4ss");

                    games.Add(game);
                }
            }
            catch { }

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
                var epicRootDirectory = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.CommonApplicationData), "Epic");
                if (!Directory.Exists(epicRootDirectory)) return games;

                var manifestsDirectory = Path.Combine(epicRootDirectory, "EpicGamesLauncher", "Data", "Manifests");
                if (!Directory.Exists(manifestsDirectory)) return games;

                foreach (var manifestFile in Directory.GetFiles(manifestsDirectory, "*.item"))
                {
                    try
                    {
                        var manifestJsonData = File.ReadAllText(manifestFile);
                        var manifest = System.Text.Json.JsonSerializer.Deserialize<EpicManifestFile>(manifestJsonData);

                        if (manifest?.AppCategories?.Contains("games") != true) continue;
                        if (manifest.AppName != manifest.MainGameAppName) continue;
                        
                        // Resolve the install location in case it's a symlink
                        var resolvedInstallLocation = _pathService.ResolvePath(manifest.InstallLocation);
                        if (resolvedInstallLocation == null)
                        {
                            _pathLog.AddIssue(manifest.InstallLocation, PathResolutionError.BrokenSymlink,
                                $"Epic game install location could not be resolved: {manifest.DisplayName}",
                                manifest.DisplayName);
                            continue;
                        }
                        
                        if (!Directory.Exists(resolvedInstallLocation) || !seenPaths.Add(resolvedInstallLocation)) continue;

                        var dirName = Path.GetFileName(resolvedInstallLocation);
                        var matchedGame = FindMatchingGame(dirName);
                        if (matchedGame == null) continue;

                        var config = matchedGame.Value.Value;
                        var gameKey = matchedGame.Value.Key;
                        var displayName = !string.IsNullOrEmpty(config.full_name) ? config.full_name : config.game_name;

                        var (hasPak, hasUE4SS, winFolder) = CheckUltraPlusComponents(resolvedInstallLocation, config, "Epic", gameKey);

                        var game = new Game
                        {
                            Name = gameKey,
                            DisplayName = string.IsNullOrEmpty(displayName) ? dirName : displayName,
                            Path = resolvedInstallLocation,
                            Platform = "Epic",
                            IsInstalled = true,
                            HasUltraPlus = hasPak || hasUE4SS,
                            HasUltraPlusPak = hasPak,
                            HasUltraPlusUE4SS = hasUE4SS,
                            Config = config,
                            ThumbnailPath = GetPackagedThumbnail(gameKey)
                        };

                        if (winFolder != null)
                            game.CachedUE4SSPath = Path.Combine(winFolder, "ue4ss");

                        games.Add(game);
                    }
                    catch { }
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
                    // Resolve each game directory in case it's a symlink
                    var resolvedDir = _pathService.ResolvePath(dir);
                    if (resolvedDir == null)
                    {
                        var dirName = Path.GetFileName(dir);
                        _pathLog.AddIssue(dir, PathResolutionError.BrokenSymlink,
                            $"Game directory could not be resolved: {dirName}",
                            dirName);
                        continue;
                    }
                    
                    // Skip if resolved path is in user profile (symlink could point there)
                    if (!string.IsNullOrEmpty(userProfile) && resolvedDir.StartsWith(userProfile, StringComparison.OrdinalIgnoreCase))
                    {
                        continue;
                    }
                    
                    var gameDirName = Path.GetFileName(resolvedDir);
                    var matchedGame = FindMatchingGame(gameDirName);

                    if (matchedGame != null && (seenPaths?.Add(resolvedDir) ?? true))
                    {
                        var config = matchedGame.Value.Value;
                        var gameKey = matchedGame.Value.Key;
                        
                        var displayName = !string.IsNullOrEmpty(config.full_name) ? config.full_name : config.game_name;
                        System.Diagnostics.Debug.WriteLine($"Game {gameKey}: full_name='{config.full_name}', game_name='{config.game_name}', displayName='{displayName}'");
                        
                        // Get Steam app ID and validate executable exists
                        string steamAppId = null;
                        if (platform == "Steam" && libraryPath != null)
                        {
                            steamAppId = GetSteamAppId(gameDirName, libraryPath);
                            if (string.IsNullOrEmpty(steamAppId))
                                continue;
                                
                            // Check if executable exists using stored data
                            if (!string.IsNullOrEmpty(config.exe_path))
                            {
                                var exePath = Path.Combine(resolvedDir, config.exe_path);
                                if (!File.Exists(exePath))
                                    continue;
                            }
                        }
                        
                        var (hasPak, hasUE4SS, winFolder) = CheckUltraPlusComponents(resolvedDir, config, platform, gameKey);
                        
                        // Validate game structure - require Win folder for non-install_root_only games
                        if (!config.install_root_only && winFolder == null)
                        {
                            System.Diagnostics.Debug.WriteLine($"Skipping {gameKey}: no Win folder found (not a valid UE game structure)");
                            continue;
                        }
                                                
                        var game = new Game
                        {
                            Name = gameKey,
                            DisplayName = string.IsNullOrEmpty(displayName) ? gameDirName : displayName,
                            Path = resolvedDir,  // Store the resolved path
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

        private static string NormalizeName(string name)
        {
            if (string.IsNullOrEmpty(name)) return string.Empty;
            return new string(name.Where(c => char.IsLetterOrDigit(c)).ToArray()).ToLower();
        }

        private KeyValuePair<string, GameConfig>? FindMatchingGame(string dirName)
        {
            System.Diagnostics.Debug.WriteLine($"Trying to match directory: {dirName}");
            var normalizedDirName = NormalizeName(dirName);
            
            // First pass: exact matches only (install_folder or gamepass_install_folder)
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
            
            // Second pass: exact search term matches
            // Collect all matches first, then pick the most specific one
            var exactSearchMatches = new List<(KeyValuePair<string, GameConfig> game, string matchedTerm)>();
            foreach (var game in GameDatabase.SupportedGames)
            {
                if (GameDatabase.GameSearchTerms.TryGetValue(game.Key, out var searchTerms))
                {
                    foreach (var term in searchTerms)
                    {
                        if (dirName.Equals(term, StringComparison.OrdinalIgnoreCase))
                        {
                            exactSearchMatches.Add((game, term));
                            break;
                        }
                    }
                }
            }
            
            if (exactSearchMatches.Count > 0)
            {
                // Return the match with the longest term (most specific)
                var bestMatch = exactSearchMatches.OrderByDescending(m => m.matchedTerm.Length).First();
                System.Diagnostics.Debug.WriteLine($"Matched by exact search terms: {bestMatch.game.Key}");
                return bestMatch.game;
            }
            
            // Third pass: EA games ancestor directory check
            foreach (var game in GameDatabase.SupportedGames)
            {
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
            }
            
            // Fourth pass: normalized exact matches only as last resort
            // Only match if normalized names are exactly equal - no partial/fuzzy matching
            foreach (var game in GameDatabase.SupportedGames)
            {
                if (GameDatabase.GameSearchTerms.TryGetValue(game.Key, out var searchTerms))
                {
                    foreach (var term in searchTerms)
                    {
                        var normalizedTerm = NormalizeName(term);
                        // Require minimum length to avoid false positives
                        if (normalizedTerm.Length <= 5) continue;
                        
                        // Only exact normalized match - no partial matching to avoid false positives
                        if (normalizedDirName.Equals(normalizedTerm, StringComparison.OrdinalIgnoreCase))
                        {
                            System.Diagnostics.Debug.WriteLine($"Matched by normalized search terms: {game.Key} (term: {term})");
                            return game;
                        }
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
            var appDataPath = Path.Combine(PathService.GetDataPath(), "Thumbnails", $"{gameKey}.jpg");
            if (File.Exists(appDataPath))
                return appDataPath;
            return $"ms-appx:///Assets/Thumbnails/{gameKey}.jpg";
        }
        
        private List<Game> DetectRegistryGames(List<Game> existingGames = null)
        {
            var games = new List<Game>();
            var scannedPaths = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            var detectedGameKeys = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            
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
                                var game = ScanForSupportedGame(installLocation, matchedGame.Value, platform);
                                if (game != null && detectedGameKeys.Add(matchedGame.Value.Key))
                                {
                                    // For install_root_only games (like Cyberpunk 2077), skip Win folder check
                                    if (!matchedGame.Value.Value.install_root_only)
                                    {
                                        // Verify Win folder exists for normal games
                                        var winFolder = GamePathService.FindWinFolder(game);
                                        if (winFolder == null) continue;
                                    }
                                    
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
                
                // First: exact install_folder match
                foreach (var game in GameDatabase.SupportedGames)
                {
                    if (!string.IsNullOrEmpty(game.Value.install_folder) && 
                        gameName.Equals(game.Value.install_folder, StringComparison.OrdinalIgnoreCase))
                    {
                        return game;
                    }
                }
                
                // Second: collect all matches and pick the most specific (longest term)
                var matches = new List<(KeyValuePair<string, GameConfig> game, string term)>();
                foreach (var game in GameDatabase.SupportedGames)
                {
                    if (GameDatabase.GameSearchTerms.TryGetValue(game.Key, out var searchTerms))
                    {
                        foreach (var term in searchTerms)
                        {
                            if (gameName.Contains(term, StringComparison.OrdinalIgnoreCase))
                            {
                                matches.Add((game, term));
                            }
                        }
                    }
                }
                
                if (matches.Count > 0)
                {
                    // Return the match with the longest term (most specific)
                    return matches.OrderByDescending(m => m.term.Length).First().game;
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
        
        private class EpicManifestFile
        {
            public string[] AppCategories { get; set; }
            public string DisplayName { get; set; }
            public string InstallLocation { get; set; }
            public string CatalogItemId { get; set; }
            public string AppName { get; set; }
            public string MainGameAppName { get; set; }
        }



    }
}