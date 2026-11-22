using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Security.Principal;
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
            var epicGames = DetectEpicGames(seenPaths);
            var gogGames = DetectGOGGames(seenPaths);
            var eaGames = DetectEAGames(seenPaths);
            var ubisoftGames = DetectUbisoftGames(seenPaths);
            var battleNetGames = DetectBattleNetGames(seenPaths);
            var rockstarGames = DetectRockstarGames(seenPaths);
            // Launcher metadata takes precedence over shared-library filesystem discovery.
            var gamePassGames = DetectGamePassGames(seenPaths);
            
            games.AddRange(steamGames);
            games.AddRange(gamePassGames);
            games.AddRange(epicGames);
            games.AddRange(gogGames);
            games.AddRange(eaGames);
            games.AddRange(ubisoftGames);
            games.AddRange(battleNetGames);
            games.AddRange(rockstarGames);
            
            var registryGames = DetectRegistryGames(games);
            games.AddRange(registryGames);

            var preferences = new DataPersistenceService().LoadData<UserPreferences>("preferences.json");
            if (preferences.GenericModOverrides != null)
            {
                for (var index = 0; index < games.Count; index++)
                {
                    if (!preferences.GenericModOverrides.TryGetValue(games[index].Name, out var source) ||
                        source == null || (source.EngineVersion != 4 && source.EngineVersion != 5)) continue;
                    try
                    {
                        games[index] = CreateGenericOverride(games[index], source);
                    }
                    catch (Exception exception)
                    {
                        // Never silently download the game-specific mod when an explicit override fails.
                        System.Diagnostics.Debug.WriteLine($"Generic override unavailable for {games[index].Name}: {exception.Message}");
                        var game = games[index];
                        game.Config = System.Text.Json.JsonSerializer.Deserialize<GameConfig>(
                            System.Text.Json.JsonSerializer.Serialize(game.Config));
                        game.Config.mod_filename_prefixes = new List<string>
                        {
                            UnsupportedGameLayout.GetModPrefix(source.EngineVersion)
                        };
                        game.ModSourceError = "The saved generic mod executable is unavailable or invalid. Use More → Change Mod Source to correct it. " + exception.Message;
                    }
                }
            }
            
            return games;
        }

        public Game CreateGenericOverride(Game original, GenericModOverride source)
        {
            if (source.EngineVersion != 4 && source.EngineVersion != 5)
                throw new ArgumentException("Select Unreal Engine 4 or 5.");
            var layout = UnsupportedGameLayout.Detect(source.ExecutablePath);
            var game = CreateUnsupportedGame(layout, original.Name, source.EngineVersion);
            game.DisplayName = original.DisplayName;
            game.SteamAppId = original.SteamAppId;
            game.Platform = original.Platform;
            game.ThumbnailPath = original.ThumbnailPath;
            return game;
        }
        
        private List<Game> LoadManualGames(HashSet<string> seenPaths)
        {
            var games = new List<Game>();
            try
            {
                var dataService = new DataPersistenceService();
                var manualGames = dataService.LoadData<Dictionary<string, string>>("manual_games.json");
                var manualExecutables = dataService.LoadData<Dictionary<string, string>>("manual_game_executables.json");
                var manualEngines = dataService.LoadData<Dictionary<string, int>>("manual_game_engines.json");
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
                    
                    if (!Directory.Exists(resolvedPath) || seenPaths.Contains(resolvedPath)) continue;
                    manualExecutables.TryGetValue(entry.Key, out var explicitExecutablePath);
                    if (UnsupportedGameLayout.IsUnsupportedGameKey(entry.Key))
                    {
                        try
                        {
                            var layout = UnsupportedGameLayout.Detect(explicitExecutablePath);
                            if (!string.Equals(_pathService.ResolvePath(layout.ProjectPath), resolvedPath, StringComparison.OrdinalIgnoreCase)) continue;
                            manualEngines.TryGetValue(entry.Key, out var engineVersion);
                            var manualGame = CreateUnsupportedGame(layout, entry.Key, engineVersion);
                            seenPaths.Add(resolvedPath);
                            games.Add(manualGame);
                        }
                        catch (Exception ex)
                        {
                            System.Diagnostics.Debug.WriteLine($"Unable to load unsupported game {entry.Key}: {ex.Message}");
                        }
                        continue;
                    }
                    if (!GameDatabase.SupportedGames.TryGetValue(entry.Key, out var config)) continue;

                    if (string.IsNullOrEmpty(explicitExecutablePath) || !File.Exists(explicitExecutablePath))
                        explicitExecutablePath = null;

                    var platform = DetectPlatformFromPath(explicitExecutablePath ?? resolvedPath, "Manual");
                    var game = ScanForSupportedGame(
                        resolvedPath,
                        new KeyValuePair<string, GameConfig>(entry.Key, config),
                        platform,
                        explicitExecutablePath,
                        new[] { entry.Key });
                    if (game == null) continue;
                    if (!config.install_root_only && string.IsNullOrEmpty(game.CachedExecutablePath)) continue;
                    if (!seenPaths.Add(resolvedPath)) continue;
                    games.Add(game);
                }
            }
            catch { }
            return games;
        }

        public Game CreateUnsupportedGame(UnsupportedGameLayout layout, string savedKey = null, int engineVersion = 5)
        {
            var modPrefix = UnsupportedGameLayout.GetModPrefix(engineVersion);
            var thumbnailPath = Path.Combine(PathService.GetDataPath(), "Thumbnails", $"{savedKey ?? layout.Key}.jpg");
            var game = new Game
            {
                Name = savedKey ?? layout.Key,
                DisplayName = layout.DisplayName,
                ThumbnailPath = File.Exists(thumbnailPath) ? thumbnailPath : null,
                Path = layout.ProjectPath,
                Platform = DetectPlatformFromPath(layout.ExecutablePath, "Manual"),
                CachedExecutablePath = layout.ExecutablePath,
                IsInstalled = true,
                Config = new GameConfig
                {
                    game_name = layout.DisplayName,
                    full_name = layout.DisplayName,
                    ue_game_path = string.Empty,
                    exe_path = Path.GetRelativePath(layout.ProjectPath, layout.ExecutablePath),
                    executable_name = Path.GetFileName(layout.ExecutablePath),
                    mod_filename_prefixes = new List<string> { modPrefix },
                    note = $"Unsupported game using {modPrefix}. Compatibility is not guaranteed."
                }
            };
            var (hasPak, hasUE4SS, winFolder) = CheckUltraPlusComponents(game, game.Name);
            game.UpdateUltraPlusStatus(hasPak, hasUE4SS);
            if (winFolder != null) game.CachedUE4SSPath = Path.Combine(winFolder, "ue4ss");
            return game;
        }

        private List<Game> DetectSteamGames(HashSet<string> seenPaths = null)
        {
            var games = new List<Game>();
            seenPaths ??= new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            try
            {
                var steamPath = GetSteamInstallPath();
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
                var resolvedVdfPath = _pathService.ResolvePath(libraryFoldersPath) ?? libraryFoldersPath;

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
                        var appIdsByInstallDirectory = SteamManifestIndex.LoadAppIdsByInstallDirectory(
                            resolvedLibraryPath);
                        games.AddRange(ScanForSupportedGames(
                            resolvedCommonPath,
                            "Steam",
                            appIdsByInstallDirectory,
                            seenPaths));
                    }
                }
            }
            catch { }
            return games;
        }

        private static string GetSteamInstallPath()
        {
            foreach (var location in new[]
            {
                (Registry.CurrentUser, @"SOFTWARE\Valve\Steam", "SteamPath"),
                (Registry.CurrentUser, @"SOFTWARE\Valve\Steam", "InstallPath"),
                (Registry.LocalMachine, @"SOFTWARE\Valve\Steam", "InstallPath"),
                (Registry.LocalMachine, @"SOFTWARE\WOW6432Node\Valve\Steam", "InstallPath")
            })
            {
                try
                {
                    using var key = location.Item1.OpenSubKey(location.Item2);
                    var path = key?.GetValue(location.Item3)?.ToString();
                    if (!string.IsNullOrWhiteSpace(path) && Directory.Exists(path))
                        return path.Replace('/', '\\');
                }
                catch
                {
                    // Try the next registry location.
                }
            }

            return null;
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

            var installCandidateIndex = new GamePassInstallCandidateIndex();
            var scannedMutableDirectories = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (var gamingRoot in FindGamePassLibraryRoots())
            {
                try
                {
                    AddDetectedGameFromRoot(games, gamingRoot, "Unknown", seenPaths);

                    foreach (var gameDirectory in Directory.GetDirectories(gamingRoot))
                    {
                        var resolvedGameDirectory = _pathService.ResolvePath(gameDirectory);
                        if (resolvedGameDirectory == null || !Directory.Exists(resolvedGameDirectory)) continue;
                        if (!scannedMutableDirectories.Add(resolvedGameDirectory)) continue;

                        var identityName = ReadMicrosoftGameIdentity(resolvedGameDirectory);

                        // Defer adding mutable installs until package metadata has identified
                        // optional packages such as digital extras, soundtracks, and DLC.
                        installCandidateIndex.Add(resolvedGameDirectory, identityName);
                    }
                }
                catch (Exception ex)
                {
                    System.Diagnostics.Debug.WriteLine($"GamePass root scan failed for {gamingRoot}: {ex.Message}");
                }
            }

            try
            {
                var packageManager = new PackageManager();
                var userSecurityIdentifier = WindowsIdentity.GetCurrent()?.User?.Value ?? string.Empty;
                var packages = packageManager.FindPackagesForUser(userSecurityIdentifier);

                foreach (var package in packages)
                {
                    try
                    {
                        if (package == null || package.IsFramework || package.IsResourcePackage || package.IsBundle)
                            continue;

                        var packageName = package.Id?.Name ?? string.Empty;
                        installCandidateIndex.TryGetDirectory(packageName, out var gameDirectory);

                        // Optional MSIX packages contain DLC or digital extras, not the base
                        // game. Remember their mutable directory so the filesystem fallback
                        // below does not reintroduce them as a separate game entry.
                        if (package.IsOptional)
                        {
                            installCandidateIndex.MarkOptionalPackage(packageName);
                            continue;
                        }

                        if (!string.IsNullOrEmpty(gameDirectory) && seenPaths.Contains(gameDirectory))
                            continue;

                        if (string.IsNullOrEmpty(gameDirectory))
                        {
                            try
                            {
                                var installedPath = package.InstalledLocation?.Path;
                                if (HasMicrosoftGameConfig(installedPath)) gameDirectory = installedPath;
                            }
                            catch (Exception ex)
                            {
                                System.Diagnostics.Debug.WriteLine($"GamePass package location was inaccessible for {packageName}: {ex.Message}");
                            }
                        }

                        if (string.IsNullOrEmpty(gameDirectory) || seenPaths.Contains(gameDirectory))
                            continue;

                        string displayName = null;
                        try { displayName = package.DisplayName; }
                        catch (Exception ex)
                        {
                            System.Diagnostics.Debug.WriteLine($"GamePass display name was inaccessible for {packageName}: {ex.Message}");
                        }

                        AddDetectedGameFromRoot(
                            games,
                            gameDirectory,
                            "GamePass",
                            seenPaths,
                            displayName,
                            packageName);
                    }
                    catch (Exception ex)
                    {
                        System.Diagnostics.Debug.WriteLine($"GamePass package scan failed for {package?.Id?.Name}: {ex.Message}");
                    }
                }
            }
            catch (Exception ex)
            {
                System.Diagnostics.Debug.WriteLine($"GamePass PackageManager enumeration failed: {ex.Message}");
            }

            // Shared libraries can contain other stores' games. Without package metadata,
            // require installation-local Xbox evidence rather than assuming GamePass.
            // Optional package directories discovered above are deliberately excluded.
            foreach (var candidate in installCandidateIndex.EnumerateBaseGameCandidates())
            {
                AddDetectedGameFromRoot(
                    games,
                    candidate.DirectoryPath,
                    "Unknown",
                    seenPaths,
                    candidate.IdentityName);
            }

            return games;
        }

        private IEnumerable<string> FindGamePassLibraryRoots()
        {
            var roots = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

            try
            {
                foreach (var drive in DriveInfo.GetDrives())
                {
                    if (!drive.IsReady || drive.DriveType is DriveType.Unknown or DriveType.Network or DriveType.CDRom)
                        continue;

                    var driveRoot = drive.RootDirectory.FullName;
                    var gamingRootFile = Path.Combine(driveRoot, ".GamingRoot");
                    if (File.Exists(gamingRootFile))
                    {
                        try
                        {
                            foreach (var relativePath in GamingRootParser.ParseRelativePaths(File.ReadAllBytes(gamingRootFile)))
                            {
                                var candidate = Path.IsPathRooted(relativePath)
                                    ? relativePath
                                    : Path.Combine(driveRoot, relativePath.TrimStart('\\', '/'));
                                AddResolvedDirectory(roots, candidate);
                            }
                        }
                        catch (Exception ex)
                        {
                            System.Diagnostics.Debug.WriteLine($"Could not parse {gamingRootFile}: {ex.Message}");
                        }
                    }

                    AddResolvedDirectory(roots, Path.Combine(driveRoot, "XboxGames"));
                    AddResolvedDirectory(roots, Path.Combine(driveRoot, "Xbox Games"));
                }
            }
            catch (Exception ex)
            {
                System.Diagnostics.Debug.WriteLine($"GamePass drive discovery failed: {ex.Message}");
            }

            try
            {
                using var key = Registry.LocalMachine.OpenSubKey(
                    @"SOFTWARE\Microsoft\GamingServices\PackageRepository\Root");
                if (key != null)
                {
                    foreach (var valueName in key.GetValueNames())
                        AddResolvedDirectory(roots, key.GetValue(valueName)?.ToString());
                }
            }
            catch (Exception ex)
            {
                System.Diagnostics.Debug.WriteLine($"Gaming Services registry discovery failed: {ex.Message}");
            }

            AddResolvedDirectory(
                roots,
                Path.Combine(
                    Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles),
                    "ModifiableWindowsApps"));

            return roots;
        }

        private void AddResolvedDirectory(HashSet<string> paths, string candidatePath)
        {
            if (string.IsNullOrWhiteSpace(candidatePath)) return;
            var resolvedPath = _pathService.ResolvePath(candidatePath.Trim().Trim('"'));
            if (resolvedPath != null && Directory.Exists(resolvedPath)) paths.Add(resolvedPath);
        }

        private static string ReadMicrosoftGameIdentity(string gameDirectory)
        {
            foreach (var configFile in new[]
            {
                Path.Combine(gameDirectory, "Content", "MicrosoftGame.config"),
                Path.Combine(gameDirectory, "MicrosoftGame.config")
            })
            {
                if (!File.Exists(configFile)) continue;

                try
                {
                    var xmlDocument = new XmlDocument();
                    xmlDocument.Load(configFile);
                    var identityNode = xmlDocument.DocumentElement?.SelectSingleNode("Identity");
                    var identityName = identityNode?.Attributes?["Name"]?.Value;
                    if (!string.IsNullOrWhiteSpace(identityName)) return identityName;
                }
                catch (Exception ex)
                {
                    System.Diagnostics.Debug.WriteLine($"Could not parse {configFile}: {ex.Message}");
                }
            }

            return null;
        }

        private static bool HasMicrosoftGameConfig(string gameDirectory)
        {
            return !string.IsNullOrWhiteSpace(gameDirectory) &&
                   (File.Exists(Path.Combine(gameDirectory, "MicrosoftGame.config")) ||
                    File.Exists(Path.Combine(gameDirectory, "Content", "MicrosoftGame.config")));
        }

        private List<Game> DetectEAGames(HashSet<string> seenPaths = null)
        {
            var games = new List<Game>();
            seenPaths ??= new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            
            foreach (var programFiles in new[]
            {
                Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles),
                Environment.GetFolderPath(Environment.SpecialFolder.ProgramFilesX86)
            }.Where(path => !string.IsNullOrWhiteSpace(path)).Distinct(StringComparer.OrdinalIgnoreCase))
            {
                var eaPath = Path.Combine(programFiles, "EA Games");
                if (Directory.Exists(eaPath))
                {
                    games.AddRange(ScanForSupportedGames(eaPath, "EA", null, seenPaths));
                }
            }

            try
            {
                using var originGames = Registry.LocalMachine.OpenSubKey(@"SOFTWARE\WOW6432Node\Origin Games");
                if (originGames != null)
                {
                    foreach (var subKeyName in originGames.GetSubKeyNames())
                    {
                        using var gameKey = originGames.OpenSubKey(subKeyName);
                        var installDirectory = gameKey?.GetValue("InstallDir")?.ToString();
                        if (string.IsNullOrWhiteSpace(installDirectory)) continue;
                        AddDetectedGameFromRoot(games, installDirectory, "EA", seenPaths);
                    }
                }
            }
            catch (Exception ex)
            {
                System.Diagnostics.Debug.WriteLine($"EA registry detection failed: {ex.Message}");
            }

            return games;
        }

        private List<Game> DetectEpicGames(HashSet<string> seenPaths = null)
        {
            var games = new List<Game>();
            seenPaths ??= new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            var epicRootDirectory = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.CommonApplicationData), "Epic");
            var installations = EpicInstallationDiscovery.Discover(
                epicRootDirectory, _pathService.ResolvePath,
                message => System.Diagnostics.Debug.WriteLine(message));

            foreach (var manifest in installations)
            {
                try
                {
                    var installLocation = manifest.InstallLocation;
                    if (seenPaths.Contains(installLocation))
                    {
                        System.Diagnostics.Debug.WriteLine($"Skipping Epic {manifest.AppName}: already detected at {installLocation}");
                        continue;
                    }
                    var folderName = Path.GetFileName(installLocation);
                    var matches = GameDatabase.SupportedGames.Where(entry =>
                    {
                        var config = entry.Value;
                        var aliases = new[] { entry.Key, config.game_name, config.full_name, config.install_folder };
                        var searchTerms = GameDatabase.GameSearchTerms.TryGetValue(entry.Key, out var terms)
                            ? terms.AsEnumerable() : Enumerable.Empty<string>();
                        var allAliases = aliases.Concat(searchTerms).ToArray();
                        return EpicInstallationDiscovery.MatchesAlias(manifest.DisplayName, allAliases) ||
                               EpicInstallationDiscovery.MatchesAlias(folderName, allAliases);
                    }).ToList();
                    if (matches.Count != 1)
                    {
                        System.Diagnostics.Debug.WriteLine($"Skipping Epic {manifest.AppName} ({manifest.DisplayName}): {(matches.Count == 0 ? "no supported-game identity match" : "ambiguous supported-game identity")}");
                        continue;
                    }

                    // The launcher executable can be a bootstrapper. Never use it as the
                    // deployment target; the configured resolver must locate the real binary.
                    var game = ScanForSupportedGame(installLocation, matches[0], "Epic",
                        identityEvidence: new[] { manifest.DisplayName });
                    if (game == null || (!game.Config.install_root_only &&
                        (string.IsNullOrEmpty(game.CachedExecutablePath) || !File.Exists(game.CachedExecutablePath))))
                    {
                        System.Diagnostics.Debug.WriteLine($"Skipping Epic {manifest.AppName}: missing or mismatched supported executable/layout at {installLocation} (launcher executable: {manifest.LaunchExecutable})");
                        continue;
                    }
                    if (seenPaths.Add(installLocation)) games.Add(game);
                }
                catch (Exception exception)
                {
                    System.Diagnostics.Debug.WriteLine($"Epic detection failed for {manifest.AppName} at {manifest.InstallLocation}: {exception.Message}");
                }
            }
            return games;
        }
        
        private List<Game> DetectGOGGames(HashSet<string> seenPaths = null)
        {
            var games = new List<Game>();
            seenPaths ??= new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            
            try
            {
                using var key = Registry.LocalMachine.OpenSubKey(@"SOFTWARE\GOG.com\Games")
                             ?? Registry.LocalMachine.OpenSubKey(@"SOFTWARE\WOW6432Node\GOG.com\Games");
                if (key != null)
                {
                    foreach (var subKeyName in key.GetSubKeyNames())
                    {
                        using var gameKey = key.OpenSubKey(subKeyName);
                        var gamePath = gameKey?.GetValue("path")?.ToString();
                        AddDetectedGameFromRoot(games, gamePath, "GOG", seenPaths);
                    }
                }
            }
            catch { }
            
            return games;
        }

        private List<Game> ScanForSupportedGames(
            string basePath,
            string platform,
            IReadOnlyDictionary<string, string> steamAppIdsByInstallDirectory = null,
            HashSet<string> seenPaths = null)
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

                    if (matchedGame != null && !(seenPaths?.Contains(resolvedDir) ?? false))
                    {
                        var config = matchedGame.Value.Value;
                        var gameKey = matchedGame.Value.Key;
                        
                        var displayName = !string.IsNullOrEmpty(config.full_name) ? config.full_name : config.game_name;
                        System.Diagnostics.Debug.WriteLine($"Game {gameKey}: full_name='{config.full_name}', game_name='{config.game_name}', displayName='{displayName}'");
                        
                        // Get Steam app ID and validate executable exists
                        string steamAppId = null;
                        if (platform == "Steam")
                        {
                            if (steamAppIdsByInstallDirectory == null ||
                                !steamAppIdsByInstallDirectory.TryGetValue(gameDirName, out steamAppId) ||
                                string.IsNullOrEmpty(steamAppId))
                            {
                                continue;
                            }
                        }
                        
                        var game = ScanForSupportedGame(resolvedDir, matchedGame.Value, platform);
                        if (game == null) continue;

                        // Validate game structure - require Win folder for non-install_root_only games
                        if (!config.install_root_only && string.IsNullOrEmpty(game.CachedUE4SSPath))
                        {
                            System.Diagnostics.Debug.WriteLine($"Skipping {gameKey}: no Win folder found (not a valid UE game structure)");
                            continue;
                        }

                        if (!config.install_root_only && string.IsNullOrEmpty(game.CachedExecutablePath))
                        {
                            System.Diagnostics.Debug.WriteLine($"Skipping {gameKey}: no game executable could be resolved");
                            continue;
                        }
                        
                        // Set Steam app ID
                        if (!string.IsNullOrEmpty(steamAppId))
                            game.SteamAppId = steamAppId;

                        if (seenPaths != null && !seenPaths.Add(resolvedDir)) continue;
                        games.Add(game);
                    }
                }
            }
            catch { }
            return games;
        }
        
        private List<Game> DetectUbisoftGames(HashSet<string> seenPaths)
        {
            var games = new List<Game>();
            foreach (var registryPath in new[]
            {
                @"SOFTWARE\Ubisoft\Launcher\Installs",
                @"SOFTWARE\WOW6432Node\Ubisoft\Launcher\Installs"
            })
            {
                try
                {
                    using var key = Registry.LocalMachine.OpenSubKey(registryPath);
                    if (key == null) continue;

                    foreach (var subKeyName in key.GetSubKeyNames())
                    {
                        using var gameKey = key.OpenSubKey(subKeyName);
                        AddDetectedGameFromRoot(games, gameKey?.GetValue("InstallDir")?.ToString(), "Ubisoft", seenPaths);
                    }
                }
                catch (Exception ex)
                {
                    System.Diagnostics.Debug.WriteLine($"Ubisoft detection failed for {registryPath}: {ex.Message}");
                }
            }

            return games;
        }

        private List<Game> DetectBattleNetGames(HashSet<string> seenPaths)
        {
            return DetectPublisherGamesFromUninstallRegistry(
                seenPaths,
                "Battle.net",
                publisher => publisher.Contains("Blizzard", StringComparison.OrdinalIgnoreCase) ||
                             publisher.Contains("Activision", StringComparison.OrdinalIgnoreCase));
        }

        private List<Game> DetectRockstarGames(HashSet<string> seenPaths)
        {
            return DetectPublisherGamesFromUninstallRegistry(
                seenPaths,
                "Rockstar",
                publisher => publisher.Contains("Rockstar", StringComparison.OrdinalIgnoreCase));
        }

        private List<Game> DetectPublisherGamesFromUninstallRegistry(
            HashSet<string> seenPaths,
            string platform,
            Func<string, bool> isPublisherMatch)
        {
            var games = new List<Game>();
            foreach (var registryPath in new[]
            {
                @"SOFTWARE\Microsoft\Windows\CurrentVersion\Uninstall",
                @"SOFTWARE\WOW6432Node\Microsoft\Windows\CurrentVersion\Uninstall"
            })
            {
                try
                {
                    using var key = Registry.LocalMachine.OpenSubKey(registryPath);
                    if (key == null) continue;

                    foreach (var subKeyName in key.GetSubKeyNames())
                    {
                        using var appKey = key.OpenSubKey(subKeyName);
                        var publisher = appKey?.GetValue("Publisher")?.ToString() ?? string.Empty;
                        if (!isPublisherMatch(publisher)) continue;

                        AddDetectedGameFromRoot(
                            games,
                            appKey?.GetValue("InstallLocation")?.ToString(),
                            platform,
                            seenPaths);
                    }
                }
                catch (Exception ex)
                {
                    System.Diagnostics.Debug.WriteLine($"{platform} detection failed for {registryPath}: {ex.Message}");
                }
            }

            return games;
        }

        private void AddDetectedGameFromRoot(
            List<Game> games,
            string gamePath,
            string platform,
            HashSet<string> seenPaths,
            params string[] matchingHints)
        {
            if (string.IsNullOrWhiteSpace(gamePath)) return;

            var trimmedPath = gamePath.Trim().Trim('"').TrimEnd('\\', '/');
            var resolvedPath = _pathService.ResolvePath(trimmedPath);
            if (resolvedPath == null || !Directory.Exists(resolvedPath) || seenPaths.Contains(resolvedPath)) return;

            var matchedGame = FindMatchingGame(Path.GetFileName(resolvedPath));
            if (matchedGame == null && matchingHints != null)
            {
                foreach (var matchingHint in matchingHints.Where(hint => !string.IsNullOrWhiteSpace(hint)))
                {
                    matchedGame = FindMatchingGameByName(matchingHint);
                    if (matchedGame != null) break;
                }
            }
            if (matchedGame == null) return;

            var game = ScanForSupportedGame(
                resolvedPath,
                matchedGame.Value,
                DetectPlatformFromPath(resolvedPath, platform),
                identityEvidence: matchingHints);
            if (game == null || (!game.Config.install_root_only && string.IsNullOrEmpty(game.CachedExecutablePath))) return;

            if (seenPaths.Add(resolvedPath)) games.Add(game);
        }

        private static string DetectPlatformFromPath(string path, string fallbackPlatform)
        {
            return GamePlatformDetection.Detect(path, fallbackPlatform);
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

        public (bool hasPak, bool hasUE4SS, string winFolder) CheckUltraPlusComponents(
            Game game,
            string gameKey = null)
        {
            if (game == null) return (false, false, null);

            var config = game.Config;
            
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

            // Resolve once up front. GamePathService caches the authoritative path on this
            // Game instance, so all component checks below avoid repeated recursive scans.
            var executablePath = GamePathService.GetExecutablePath(game, _pathService);
            if (string.IsNullOrEmpty(executablePath))
            {
                System.Diagnostics.Debug.WriteLine($"No executable found while checking components for {gameKey ?? game.Path}");
                return (false, false, null);
            }
            
            var modsPath = GamePathService.GetPakModsPath(game, _pathService);
            var hasPak = false;
            if (Directory.Exists(modsPath))
            {
                hasPak = Directory.EnumerateFiles(modsPath, "*.pak")
                    .Any(f => Path.GetFileName(f).Contains("UltraPlus", StringComparison.OrdinalIgnoreCase));
            }
            
            // Also check main Paks directory
            if (!hasPak && !string.IsNullOrEmpty(modsPath))
            {
                var paksPath = Path.GetDirectoryName(modsPath);
                if (Directory.Exists(paksPath))
                {
                    hasPak = Directory.EnumerateFiles(paksPath, "*.pak")
                        .Any(f => Path.GetFileName(f).Contains("UltraPlus", StringComparison.OrdinalIgnoreCase));
                }
            }
            
            var winFolder = GamePathService.FindWinFolder(game, _pathService);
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

        public (bool hasPak, bool hasUE4SS, string winFolder) CheckUltraPlusComponents(
            string gamePath,
            GameConfig config,
            string platform = "",
            string gameKey = null,
            string explicitExecutablePath = null)
        {
            return CheckUltraPlusComponents(new Game
            {
                Path = gamePath,
                Config = config,
                Platform = platform,
                CachedExecutablePath = explicitExecutablePath
            }, gameKey);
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
                            
                            var installLocation = appKey.GetValue("InstallLocation")?.ToString()?.Trim().Trim('"').TrimEnd('\\', '/');
                            if (string.IsNullOrEmpty(installLocation)) continue;

                            var resolvedInstallLocation = _pathService.ResolvePath(installLocation);
                            if (resolvedInstallLocation == null || !Directory.Exists(resolvedInstallLocation)) continue;
                            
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

                            platform = DetectPlatformFromPath(resolvedInstallLocation, platform);
                            
                            var dirName = Path.GetFileName(resolvedInstallLocation);
                            var matchedGame = FindMatchingGame(dirName);
                            if (matchedGame != null && scannedPaths.Add(resolvedInstallLocation))
                            {
                                var game = ScanForSupportedGame(resolvedInstallLocation, matchedGame.Value, platform);
                                if (game != null && detectedGameKeys.Add(matchedGame.Value.Key))
                                {
                                    // For install_root_only games (like Cyberpunk 2077), skip Win folder check
                                    if (!matchedGame.Value.Value.install_root_only)
                                    {
                                        // Verify Win folder exists for normal games
                                        if (string.IsNullOrEmpty(game.CachedUE4SSPath)) continue;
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
                                        var game = ScanForSupportedGame(
                                            gameDir,
                                            matchedGame.Value,
                                            "Unknown",
                                            exePath,
                                            new[] { gameName });
                                        if (game != null && detectedGameKeys.Add(matchedGame.Value.Key))
                                        {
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
        
        private Game ScanForSupportedGame(
            string gamePath,
            KeyValuePair<string, GameConfig> matchedGame,
            string platform,
            string explicitExecutablePath = null,
            IEnumerable<string> identityEvidence = null)
        {
            try
            {
                var config = matchedGame.Value;
                var gameKey = matchedGame.Key;
                var displayName = !string.IsNullOrEmpty(config.full_name) ? config.full_name : config.game_name;
                
                var game = new Game
                {
                    Name = gameKey,
                    DisplayName = string.IsNullOrEmpty(displayName) ? Path.GetFileName(gamePath) : displayName,
                    Path = gamePath,
                    Platform = platform,
                    IsInstalled = true,
                    Config = config,
                    ThumbnailPath = GetPackagedThumbnail(matchedGame.Key),
                    CachedExecutablePath = explicitExecutablePath
                };

                var (hasPak, hasUE4SS, winFolder) = CheckUltraPlusComponents(game, gameKey);

                var observedIdentities = new[] { Path.GetFileName(gamePath) }
                    .Concat(identityEvidence ?? Enumerable.Empty<string>());
                var hasStrongPublicNameEvidence = GameIdentityMatchPolicy.HasStrongPublicNameEvidence(
                    observedIdentities,
                    gameKey,
                    config.game_name,
                    config.full_name);

                if (!hasStrongPublicNameEvidence &&
                    !GameIdentityMatchPolicy.IsReasonableUnrealExecutablePath(
                        game.CachedExecutablePath,
                        config.ue_game_path,
                        config.executable_directory))
                {
                    System.Diagnostics.Debug.WriteLine(
                        $"Rejected weak game identity match for {gameKey} at {gamePath}: executable was not under the configured Unreal project Binaries directory");
                    return null;
                }

                game.HasUltraPlus = hasPak || hasUE4SS;
                game.HasUltraPlusPak = hasPak;
                game.HasUltraPlusUE4SS = hasUE4SS;
                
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
                
                // First: exact configured folder or executable matches.
                foreach (var game in GameDatabase.SupportedGames)
                {
                    if (!string.IsNullOrEmpty(game.Value.install_folder) && 
                        gameName.Equals(game.Value.install_folder, StringComparison.OrdinalIgnoreCase))
                    {
                        return game;
                    }

                    if (!string.IsNullOrEmpty(game.Value.gamepass_install_folder) &&
                        gameName.Equals(game.Value.gamepass_install_folder, StringComparison.OrdinalIgnoreCase))
                    {
                        return game;
                    }

                    if (GameIdentityMatchPolicy.DoesExecutableCorroborate(
                        gameName,
                        game.Value.executable_name,
                        game.Value.exe_path,
                        game.Value.gamepass_exe_path))
                    {
                        return game;
                    }
                }
                
                // Second: exact normalized aliases. Broad substring matching caused generic
                // internal names (for example "Voyage") to match unrelated applications.
                var normalizedGameName = NormalizeName(gameName);
                var matches = new List<(KeyValuePair<string, GameConfig> game, string term)>();
                foreach (var game in GameDatabase.SupportedGames)
                {
                    if (GameDatabase.GameSearchTerms.TryGetValue(game.Key, out var searchTerms))
                    {
                        foreach (var term in searchTerms)
                        {
                            if (normalizedGameName.Equals(NormalizeName(term), StringComparison.OrdinalIgnoreCase))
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
            // Games with executable_directory: the install root is whatever precedes that directory.
            var executableDirectoryRoot = ExecutableDirectoryLayout.InferInstallRoot(exePath, config.executable_directory);
            if (executableDirectoryRoot != null) return executableDirectoryRoot;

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
        



    }
}