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

    public static bool IsGeneric(Game game) => game.Name.StartsWith("Manual_Unreal_", StringComparison.Ordinal);

    public static UnsupportedGameLayout Detect(string selection)
    {
        var executable = Directory.Exists(selection)
            ? GameExecutableResolver.Resolve(new GameExecutableSearchOptions { InstallRootPath = selection })
            : selection;
        return UnsupportedGameLayout.Detect(executable);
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
            Config = config, IsInstalled = true, HasManualOverride = true,
            HasUltraPlus = UltraPlusInstallDetector.IsInstalled(layout.ProjectPath, config)
        };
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