using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using UltraPlusManager.Linux.Models;
using UltraPlusModManager.Services;

namespace UltraPlusManager.Linux.Services;

public sealed class GenericGameService
{
    private readonly string _registryPath;
    public GenericGameService(IPathService paths) =>
        _registryPath = Path.Combine(paths.GetDataPath(), "generic_games.json");

    /// <summary>
    /// True when the game was added as a standalone unsupported Unreal game in generic_games.json.
    /// </summary>
    public static bool IsGeneric(Game? game) =>
        game?.Name?.StartsWith("Manual_Unreal_", StringComparison.Ordinal) == true;

    /// <summary>
    /// True when the game is either a manual generic Unreal game OR a supported game overridden
    /// to use UE4_Generic / UE5_Generic via Change Mod Source.
    /// </summary>
    public static bool UsesGenericMod(Game? game)
    {
        if (game == null) return false;
        if (IsGeneric(game)) return true;
        var prefix = game.Config?.mod_filename_prefixes?.FirstOrDefault();
        return string.Equals(prefix, UnsupportedGameLayout.ModPrefix, StringComparison.OrdinalIgnoreCase) ||
               string.Equals(prefix, UnsupportedGameLayout.UE4ModPrefix, StringComparison.OrdinalIgnoreCase);
    }

    public static int? GetConfiguredEngineVersion(Game? game)
    {
        var prefix = game?.Config?.mod_filename_prefixes?.FirstOrDefault();
        if (string.Equals(prefix, UnsupportedGameLayout.UE4ModPrefix, StringComparison.OrdinalIgnoreCase))
            return 4;
        if (string.Equals(prefix, UnsupportedGameLayout.ModPrefix, StringComparison.OrdinalIgnoreCase))
            return 5;
        return null;
    }

    public static UnsupportedGameLayout Detect(string selection)
    {
        if (string.IsNullOrWhiteSpace(selection))
            throw new InvalidOperationException("Select an existing game installation folder or executable (.exe).");

        var executable = Directory.Exists(selection)
            ? GameExecutableResolver.Resolve(new GameExecutableSearchOptions { InstallRootPath = selection })
            : selection;
        return UnsupportedGameLayout.Detect(executable);
    }

    /// <summary>
    /// Resolves the best-known executable path for any game (generic, overridden, or supported),
    /// used to pre-populate the Change Mod Source dialog and locate Binaries/Win* directories.
    /// </summary>
    public static string? ResolveExecutablePath(Game? game)
    {
        if (game == null || string.IsNullOrWhiteSpace(game.Path))
            return null;

        if (!string.IsNullOrWhiteSpace(game.CachedExecutablePath) && File.Exists(game.CachedExecutablePath))
            return game.CachedExecutablePath;

        if (!string.IsNullOrWhiteSpace(game.Config?.exe_path))
        {
            var normalizedExePath = game.Config.exe_path.Replace('\\', Path.DirectorySeparatorChar);
            var candidate = Path.Combine(game.Path, normalizedExePath);
            if (File.Exists(candidate))
                return candidate;

            if (!string.IsNullOrWhiteSpace(game.Config.ue_game_path))
            {
                var underProject = Path.Combine(game.Path, game.Config.ue_game_path, normalizedExePath);
                if (File.Exists(underProject))
                    return underProject;
            }
        }

        if (!Directory.Exists(game.Path))
            return null;

        try
        {
            return GameExecutableResolver.Resolve(new GameExecutableSearchOptions
            {
                InstallRootPath = game.Path,
                Platform = game.Platform,
                ConfiguredExecutablePath = game.Config?.exe_path ?? string.Empty,
                PreferredExecutableName = game.Config?.executable_name ?? string.Empty,
                UnrealProjectPath = game.Config?.ue_game_path ?? string.Empty,
                ExecutableDirectory = game.Config?.executable_directory ?? string.Empty
            });
        }
        catch
        {
            return null;
        }
    }

    public static Game Create(UnsupportedGameLayout layout, int engineVersion, string? savedKey = null)
    {
        if (engineVersion is not (4 or 5)) throw new ArgumentException("Choose UE4 or UE5.");
        // Linux paths are case-sensitive: do not use the Windows layout's uppercased identity.
        var key = savedKey ?? "Manual_Unreal_" + Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(layout.ProjectPath)));
        var prefix = UnsupportedGameLayout.GetModPrefix(engineVersion);
        var appId = SteamManifestIndex.FindAppIdForPath(layout.ProjectPath);
        var config = new GameConfig
        {
            game_name = layout.DisplayName,
            full_name = layout.DisplayName,
            ue_game_path = "",
            exe_path = Path.GetRelativePath(layout.ProjectPath, layout.ExecutablePath),
            executable_name = Path.GetFileName(layout.ExecutablePath),
            mod_filename_prefixes = new List<string> { prefix },
            note = $"Unsupported game using {prefix}. Compatibility is not guaranteed."
        };
        return new Game
        {
            Name = key, DisplayName = layout.DisplayName, Path = layout.ProjectPath,
            Platform = string.IsNullOrEmpty(appId) ? "Manual" : "Steam", SteamAppId = appId,
            CachedExecutablePath = layout.ExecutablePath,
            Config = config, IsInstalled = true, HasManualOverride = true,
            HasUltraPlus = UltraPlusInstallDetector.IsInstalled(layout.ProjectPath, config)
        };
    }

    /// <summary>
    /// Creates a generic-mod view of an existing supported game while preserving its original
    /// identity (Name, DisplayName, Platform, SteamAppId, ThumbnailPath, ProtonDbTier, addons).
    /// Mirrors Windows GameDetectionService.CreateGenericOverride.
    /// </summary>
    public static Game CreateGenericOverride(Game original, GenericModOverride source)
    {
        if (original == null) throw new ArgumentNullException(nameof(original));
        if (source == null) throw new ArgumentNullException(nameof(source));
        if (source.EngineVersion is not (4 or 5))
            throw new ArgumentException("Select Unreal Engine 4 or 5.");

        var layout = Detect(source.ExecutablePath);
        var prefix = UnsupportedGameLayout.GetModPrefix(source.EngineVersion);
        var config = new GameConfig
        {
            game_name = original.DisplayName,
            full_name = original.DisplayName,
            ue_game_path = "",
            exe_path = Path.GetRelativePath(layout.ProjectPath, layout.ExecutablePath),
            executable_name = Path.GetFileName(layout.ExecutablePath),
            mod_filename_prefixes = new List<string> { prefix },
            nexus_url = original.Config?.nexus_url,
            wiki_url = original.Config?.wiki_url,
            addons = original.Config?.addons ?? new List<GameAddon>(),
            note = $"Using generic mod source ({prefix}). Compatibility is not guaranteed."
        };

        return new Game
        {
            Name = original.Name,
            DisplayName = original.DisplayName,
            Path = layout.ProjectPath,
            Platform = original.Platform,
            SteamAppId = original.SteamAppId ?? SteamManifestIndex.FindAppIdForPath(layout.ProjectPath),
            ProtonDbTier = original.ProtonDbTier,
            ThumbnailPath = original.ThumbnailPath,
            CachedExecutablePath = layout.ExecutablePath,
            Config = config,
            IsInstalled = true,
            HasManualOverride = original.HasManualOverride,
            HasUltraPlus = UltraPlusInstallDetector.IsInstalled(layout.ProjectPath, config)
        };
    }

    /// <summary>
    /// Applies saved per-game generic mod source overrides onto the detected game list.
    /// If an explicit override fails to resolve, the game is never silently reverted to its
    /// game-specific archive: its prefix stays on the requested generic mod and ModSourceError
    /// blocks installation until corrected via Change Mod Source.
    /// </summary>
    public static void ApplyGenericModOverrides(
        IList<Game> games,
        Dictionary<string, GenericModOverride>? overrides)
    {
        if (games == null || overrides == null || overrides.Count == 0)
            return;

        for (var index = 0; index < games.Count; index++)
        {
            var game = games[index];
            if (!game.IsInstalled || IsGeneric(game))
                continue;

            if (!overrides.TryGetValue(game.Name, out var source) ||
                source == null ||
                source.EngineVersion is not (4 or 5))
                continue;

            try
            {
                games[index] = CreateGenericOverride(game, source);
            }
            catch (Exception exception)
            {
                System.Diagnostics.Debug.WriteLine($"Generic override unavailable for {game.Name}: {exception.Message}");
                var clonedConfig = game.Config != null
                    ? JsonSerializer.Deserialize<GameConfig>(JsonSerializer.Serialize(game.Config)) ?? new GameConfig()
                    : new GameConfig();
                clonedConfig.mod_filename_prefixes = new List<string>
                {
                    UnsupportedGameLayout.GetModPrefix(source.EngineVersion)
                };
                game.Config = clonedConfig;
                game.ModSourceError =
                    "The saved generic mod executable is unavailable or invalid. Use Change Mod Source to correct it. " +
                    exception.Message;
            }
        }
    }

    public List<Game> LoadGames()
    {
        var games = new List<Game>();
        foreach (var pair in ReadRecords())
        {
            try { games.Add(Create(Detect(pair.Value.Executable), pair.Value.EngineVersion, pair.Key)); }
            catch (Exception ex) { System.Diagnostics.Debug.WriteLine($"Generic game {pair.Key}: {ex.Message}"); }
        }
        return games;
    }

    public void Save(Game game, UnsupportedGameLayout layout, int engineVersion)
    {
        if (!IsGeneric(game) || engineVersion is not (4 or 5)) throw new ArgumentException("Invalid generic game.");
        var records = ReadRecords();
        records[game.Name] = new Record { Executable = layout.ExecutablePath, EngineVersion = engineVersion };
        WriteRecords(records);
    }

    public void Remove(string key)
    {
        var records = ReadRecords();
        if (records.Remove(key)) WriteRecords(records);
    }

    private Dictionary<string, Record> ReadRecords() => File.Exists(_registryPath)
        ? JsonSerializer.Deserialize<Dictionary<string, Record>>(File.ReadAllText(_registryPath))
            ?? throw new InvalidDataException("Invalid generic game registry.")
        : new();

    private void WriteRecords(Dictionary<string, Record> records)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(_registryPath)!);
        var temporary = _registryPath + ".tmp";
        try
        {
            File.WriteAllText(temporary, JsonSerializer.Serialize(records));
            File.Move(temporary, _registryPath, true);
        }
        finally { if (File.Exists(temporary)) File.Delete(temporary); }
    }

    public sealed class Record
    {
        public string Executable { get; set; } = "";
        public int EngineVersion { get; set; } = 5;
    }

    /// <summary>
    /// Attempts to match a user-selected folder or executable against a supported game that
    /// uses an explicit <c>executable_directory</c> outside Binaries/Win* (such as Phantom Blade Zero).
    /// </summary>
    public static (string Key, GameConfig Config, string InstallRoot)? TryFindExecutableDirectoryMatch(
        string selection,
        Dictionary<string, GameConfig>? supported)
    {
        if (string.IsNullOrWhiteSpace(selection) || supported == null)
            return null;

        foreach (var pair in supported)
        {
            var config = pair.Value;
            if (!ExecutableDirectoryLayout.IsConfigured(config.executable_directory))
                continue;

            if (Directory.Exists(selection))
            {
                var executable = ManualGameFolderResolver.TryResolveExecutableInDirectory(
                    selection,
                    "Manual",
                    config.executable_directory,
                    config.exe_path,
                    config.executable_name);
                if (executable != null)
                    return (pair.Key, config, Path.GetFullPath(selection));
            }
            else if (File.Exists(selection))
            {
                var inferredRoot = ExecutableDirectoryLayout.InferInstallRoot(selection, config.executable_directory);
                if (inferredRoot == null)
                    continue;

                var fileName = Path.GetFileName(selection);
                var expectedName = !string.IsNullOrWhiteSpace(config.executable_name)
                    ? config.executable_name
                    : Path.GetFileName(config.exe_path?.Replace('\\', '/'));
                if (string.IsNullOrWhiteSpace(expectedName) ||
                    string.Equals(fileName, expectedName, StringComparison.OrdinalIgnoreCase))
                {
                    return (pair.Key, config, inferredRoot);
                }
            }
        }

        return null;
    }

    public static KeyValuePair<string, GameConfig>? FindSupported(
        UnsupportedGameLayout layout, Dictionary<string, GameConfig> supported)
    {
        var executableName = Path.GetFileName(layout.ExecutablePath);
        var matches = supported.Where(pair =>
            string.Equals(pair.Value.executable_name, executableName, StringComparison.OrdinalIgnoreCase) ||
            string.Equals(Path.GetFileName(pair.Value.exe_path?.Replace('\\', '/')), executableName, StringComparison.OrdinalIgnoreCase) ||
            new[] { pair.Key, pair.Value.game_name, pair.Value.full_name, pair.Value.install_folder }
                .Any(name => !string.IsNullOrWhiteSpace(name) && name.Equals(layout.DisplayName, StringComparison.OrdinalIgnoreCase)))
            .ToList();
        return matches.Count == 1 ? matches[0] : null;
    }
}
