using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using UltraPlusManager.Linux.Models;

namespace UltraPlusManager.Linux.Services;

/// <summary>
/// Service for detecting Steam games installed on Linux.
/// Scans default and additional Steam library locations.
/// Also supports manual path overrides for games not automatically detected.
/// </summary>
public class SteamDetectionService : ISteamDetectionService
{
    private readonly IPathService _pathService;
    private readonly IManualOverrideService? _manualOverrideService;

    // Default Steam paths on Linux
    private static readonly string[] DefaultSteamPaths = new[]
    {
        "~/.steam/steam",
        "~/.local/share/Steam"
    };

    public SteamDetectionService(IPathService pathService)
        : this(pathService, null)
    {
    }
    
    public SteamDetectionService(IPathService pathService, IManualOverrideService? manualOverrideService)
    {
        _pathService = pathService;
        _manualOverrideService = manualOverrideService;
    }

    public List<Game> DetectInstalledGames(GameData gameData)
    {
        var games = new List<Game>();
        
        if (gameData?.SupportedGames == null)
            return games;

        var libraryPaths = GetSteamLibraryPaths();
        var manualOverrides = _manualOverrideService?.LoadOverrides() ?? new Dictionary<string, string>();
        var installedDirsByNormalizedName = IndexInstalledDirectories(libraryPaths);
        var appIdsByInstallDir = IndexAppIdsByInstallDir(libraryPaths);
        var searchTerms = gameData.GameSearchTerms ?? new Dictionary<string, string[]>();

        Console.WriteLine($"Found {libraryPaths.Count} Steam library paths");
        Console.WriteLine($"Found {manualOverrides.Count} manual overrides");

        foreach (var kvp in gameData.SupportedGames)
        {
            var gameKey = kvp.Key;
            var config = kvp.Value;
            
            var displayName = !string.IsNullOrEmpty(config.FullName) 
                ? config.FullName 
                : config.GameName ?? gameKey;

            var game = new Game
            {
                Name = gameKey,
                DisplayName = displayName,
                Platform = "Steam",
                Config = config,
                IsInstalled = false,
                HasManualOverride = false
            };

            // First, check for manual override
            if (manualOverrides.TryGetValue(gameKey, out var overridePath) && 
                _pathService.DirectoryExists(overridePath))
            {
                game.Path = overridePath;
                game.IsInstalled = true;
                game.HasManualOverride = true;
                game.Platform = "Manual";
                game.SteamAppId = ResolveAppId(overridePath, appIdsByInstallDir);

                // Check for UltraPlus installation
                game.HasUltraPlus = CheckUltraPlusInstalled(overridePath, config);
                
                Console.WriteLine($"Found (manual): {displayName} at {overridePath}, HasUltraPlus: {game.HasUltraPlus}");
            }
            // Then try automatic Steam detection
            else if (!string.IsNullOrEmpty(config.InstallFolder))
            {
                var gamePath = FindGamePath(config.InstallFolder, libraryPaths);

                // Deep-search fallback: the exact install_folder name wasn't found as an
                // installed directory (e.g. regional/re-released builds ship under a
                // different folder name). Try matching by any of the game's known
                // search-term aliases against actually-installed directory names instead.
                if (gamePath == null && searchTerms.TryGetValue(gameKey, out var aliases))
                {
                    gamePath = FindGamePathByAliases(aliases, installedDirsByNormalizedName);
                }

                if (gamePath != null)
                {
                    game.Path = gamePath;
                    game.IsInstalled = true;
                    game.SteamAppId = ResolveAppId(gamePath, appIdsByInstallDir);

                    // Check for UltraPlus installation
                    game.HasUltraPlus = CheckUltraPlusInstalled(gamePath, config);
                    
                    Console.WriteLine($"Found: {displayName} at {gamePath}, HasUltraPlus: {game.HasUltraPlus}");
                }
            }

            games.Add(game);
        }

        return games;
    }

    public List<string> GetSteamLibraryPaths()
    {
        var libraryPaths = new List<string>();

        // Find the main Steam installation
        string? steamRoot = null;
        foreach (var defaultPath in DefaultSteamPaths)
        {
            var expandedPath = _pathService.ExpandPath(defaultPath);
            if (_pathService.DirectoryExists(expandedPath))
            {
                steamRoot = expandedPath;
                break;
            }
        }

        if (steamRoot == null)
        {
            Console.WriteLine("Steam installation not found");
            return libraryPaths;
        }

        Console.WriteLine($"Found Steam at: {steamRoot}");

        // Add default steamapps path
        var defaultSteamapps = _pathService.CombinePath(steamRoot, "steamapps");
        if (_pathService.DirectoryExists(defaultSteamapps))
        {
            libraryPaths.Add(defaultSteamapps);
        }

        // Parse libraryfolders.vdf for additional library paths
        var vdfPath = _pathService.CombinePath(steamRoot, "steamapps", "libraryfolders.vdf");
        if (_pathService.FileExists(vdfPath))
        {
            var additionalPaths = VdfParser.ParseLibraryPathsFromFile(vdfPath);
            foreach (var path in additionalPaths)
            {
                if (!libraryPaths.Contains(path) && _pathService.DirectoryExists(path))
                {
                    libraryPaths.Add(path);
                }
            }
        }

        return libraryPaths;
    }

    public string? FindGamePath(string installFolder, List<string> libraryPaths)
    {
        if (string.IsNullOrEmpty(installFolder))
            return null;

        foreach (var libraryPath in libraryPaths)
        {
            var commonPath = _pathService.CombinePath(libraryPath, "common", installFolder);
            if (_pathService.DirectoryExists(commonPath))
            {
                return commonPath;
            }

            // Also try case-insensitive search on Linux
            var commonDir = _pathService.CombinePath(libraryPath, "common");
            if (_pathService.DirectoryExists(commonDir))
            {
                try
                {
                    foreach (var dir in Directory.GetDirectories(commonDir))
                    {
                        var dirName = Path.GetFileName(dir);
                        if (string.Equals(dirName, installFolder, StringComparison.OrdinalIgnoreCase))
                        {
                            return dir.Replace("\\", "/");
                        }
                    }
                }
                catch (Exception ex)
                {
                    Console.WriteLine($"Error scanning {commonDir}: {ex.Message}");
                }
            }
        }

        return null;
    }

    /// <summary>
    /// Builds a lookup of every installed Steam directory across all libraries, keyed by
    /// alphanumeric-normalized directory name, so alias matching doesn't have to re-scan
    /// the filesystem once per game.
    /// </summary>
    private Dictionary<string, string> IndexInstalledDirectories(List<string> libraryPaths)
    {
        var index = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        foreach (var libraryPath in libraryPaths)
        {
            var commonDir = _pathService.CombinePath(libraryPath, "common");
            if (!_pathService.DirectoryExists(commonDir))
                continue;

            try
            {
                foreach (var dir in Directory.GetDirectories(commonDir))
                {
                    var normalized = NormalizeName(Path.GetFileName(dir));
                    if (normalized.Length == 0)
                        continue;

                    // First library wins on collision, matching Steam's own library priority.
                    if (!index.ContainsKey(normalized))
                        index[normalized] = dir.Replace("\\", "/");
                }
            }
            catch (Exception ex)
            {
                Console.WriteLine($"Error indexing {commonDir}: {ex.Message}");
            }
        }
        return index;
    }

    /// <summary>
    /// Builds a lookup of Steam AppID by install directory name, by reading every
    /// appmanifest_&lt;appid&gt;.acf in each library's steamapps folder. Used to resolve
    /// the Steam AppID for a detected game so a ProtonDB rating/link can be shown,
    /// since gamedata.json itself doesn't carry AppIDs.
    /// </summary>
    private Dictionary<string, string> IndexAppIdsByInstallDir(List<string> libraryPaths)
    {
        var index = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        foreach (var libraryPath in libraryPaths)
        {
            if (!_pathService.DirectoryExists(libraryPath))
                continue;

            string[] manifestFiles;
            try
            {
                manifestFiles = Directory.GetFiles(libraryPath, "appmanifest_*.acf");
            }
            catch (Exception ex)
            {
                Console.WriteLine($"Error listing appmanifests in {libraryPath}: {ex.Message}");
                continue;
            }

            foreach (var manifestFile in manifestFiles)
            {
                try
                {
                    var content = File.ReadAllText(manifestFile);
                    var (appId, installDir) = VdfParser.ParseAppManifest(content);
                    if (!string.IsNullOrEmpty(appId) && !string.IsNullOrEmpty(installDir) &&
                        !index.ContainsKey(installDir))
                    {
                        index[installDir] = appId;
                    }
                }
                catch (Exception ex)
                {
                    Console.WriteLine($"Error parsing {manifestFile}: {ex.Message}");
                }
            }
        }
        return index;
    }

    /// <summary>
    /// Resolves a detected game's Steam AppID from its install directory name.
    /// </summary>
    private static string? ResolveAppId(string gamePath, Dictionary<string, string> appIdsByInstallDir)
    {
        if (string.IsNullOrEmpty(gamePath))
            return null;

        var installDirName = Path.GetFileName(gamePath.TrimEnd('/', '\\'));
        return !string.IsNullOrEmpty(installDirName) && appIdsByInstallDir.TryGetValue(installDirName, out var appId)
            ? appId
            : null;
    }

    /// <summary>
    /// Matches an installed directory by any of a game's known search-term aliases.
    /// Requires a minimum normalized length to avoid short-term false positives
    /// (e.g. an alias like "Ark" matching an unrelated "Arkane" install).
    /// </summary>
    private static string? FindGamePathByAliases(string[] aliases, Dictionary<string, string> installedDirsByNormalizedName)
    {
        foreach (var alias in aliases)
        {
            var normalizedAlias = NormalizeName(alias);
            if (normalizedAlias.Length <= 5)
                continue;

            if (installedDirsByNormalizedName.TryGetValue(normalizedAlias, out var path))
                return path;
        }
        return null;
    }

    /// <summary>
    /// Reduces a name to lowercase alphanumeric characters only, for alias comparison.
    /// </summary>
    private static string NormalizeName(string name)
    {
        if (string.IsNullOrEmpty(name))
            return string.Empty;
        return new string(name.Where(char.IsLetterOrDigit).ToArray()).ToLowerInvariant();
    }

    /// <summary>
    /// Checks if UltraPlus mod is installed for a game.
    /// Looks for UE4SS UltraPlusExtensions or UltraPlus pak files.
    /// </summary>
    private bool CheckUltraPlusInstalled(string gamePath, GameConfig config) =>
        UltraPlusInstallDetector.IsInstalled(gamePath, config);
}
