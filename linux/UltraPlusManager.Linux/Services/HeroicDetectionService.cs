using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Json;
using UltraPlusManager.Linux.Models;

namespace UltraPlusManager.Linux.Services;

/// <inheritdoc cref="IHeroicDetectionService"/>
public class HeroicDetectionService : IHeroicDetectionService
{
    private readonly IPathService _pathService;

    public HeroicDetectionService(IPathService pathService)
    {
        _pathService = pathService;
    }

    public void FillInInstalledGames(List<Game> games, GameData gameData)
    {
        var configRoot = FindConfigRoot();
        if (configRoot == null)
            return;

        var entries = new List<HeroicEntry>();
        entries.AddRange(ReadLegendaryInstalled(configRoot));
        entries.AddRange(ReadGogInstalled(configRoot));

        if (entries.Count == 0)
        {
            Console.WriteLine("Heroic detection: config root found but no installed games parsed - format may have changed");
            return;
        }

        Console.WriteLine($"Found {entries.Count} installed Heroic game(s)");

        var entriesByNormalizedName = new Dictionary<string, HeroicEntry>(StringComparer.Ordinal);
        foreach (var entry in entries)
        {
            var normalized = NormalizeName(entry.Title);
            if (normalized.Length > 0 && !entriesByNormalizedName.ContainsKey(normalized))
                entriesByNormalizedName[normalized] = entry;
        }

        var searchTerms = gameData.GameSearchTerms ?? new Dictionary<string, string[]>();

        foreach (var game in games)
        {
            if (game.IsInstalled)
                continue;

            var config = game.Config;
            var candidateNames = new List<string?> { game.DisplayName, config?.FullName, config?.GameName, game.Name }
                .Where(n => !string.IsNullOrEmpty(n))
                .Cast<string>()
                .ToList();

            if (searchTerms.TryGetValue(game.Name, out var aliases))
                candidateNames.AddRange(aliases);

            HeroicEntry? match = null;
            foreach (var candidate in candidateNames)
            {
                var normalized = NormalizeName(candidate);
                if (normalized.Length <= 3)
                    continue;

                if (entriesByNormalizedName.TryGetValue(normalized, out var found))
                {
                    match = found;
                    break;
                }
            }

            if (match == null || string.IsNullOrEmpty(match.InstallPath) || !Directory.Exists(match.InstallPath))
                continue;

            game.Path = match.InstallPath;
            game.IsInstalled = true;
            game.Platform = $"Heroic ({match.Store})";
            game.HasUltraPlus = UltraPlusInstallDetector.IsInstalled(match.InstallPath, config);

            Console.WriteLine($"Found (Heroic): {game.DisplayName} at {match.InstallPath}, HasUltraPlus: {game.HasUltraPlus}");
        }
    }

    /// <summary>
    /// Heroic's config lives at ~/.config/heroic normally, or under the Flatpak app's data
    /// dir when installed that way.
    /// </summary>
    private string? FindConfigRoot()
    {
        var candidates = new[]
        {
            _pathService.ExpandPath("~/.config/heroic"),
            _pathService.ExpandPath("~/.var/app/com.heroicgameslauncher.hgl/config/heroic")
        };

        return candidates.FirstOrDefault(c => _pathService.DirectoryExists(c));
    }

    /// <summary>
    /// Epic games, installed via Heroic's bundled Legendary CLI. installed.json is a JSON
    /// object keyed by app name, each value carrying at least title/app_name and an install
    /// path (seen as "install_path" in Legendary's own format).
    /// </summary>
    private static List<HeroicEntry> ReadLegendaryInstalled(string configRoot)
    {
        var entries = new List<HeroicEntry>();
        var path = Path.Combine(configRoot, "legendaryConfig", "legendary", "installed.json");
        if (!File.Exists(path))
            return entries;

        try
        {
            using var doc = JsonDocument.Parse(File.ReadAllText(path));
            if (doc.RootElement.ValueKind != JsonValueKind.Object)
                return entries;

            foreach (var property in doc.RootElement.EnumerateObject())
            {
                var obj = property.Value;
                var title = GetStringProperty(obj, "title") ?? GetStringProperty(obj, "app_title") ?? property.Name;
                var installPath = GetStringProperty(obj, "install_path") ?? GetStringProperty(obj, "installPath");

                if (!string.IsNullOrEmpty(installPath))
                    entries.Add(new HeroicEntry(title, installPath, "Epic"));
            }
        }
        catch (Exception ex)
        {
            Console.WriteLine($"Heroic detection: failed to parse {path}: {ex.Message}");
        }

        return entries;
    }

    /// <summary>
    /// GOG games installed via Heroic. Seen documented both as a bare JSON array of entries
    /// and as {"installed": [...]}; this handles either shape defensively since it couldn't
    /// be verified against a real install.
    /// </summary>
    private static List<HeroicEntry> ReadGogInstalled(string configRoot)
    {
        var entries = new List<HeroicEntry>();
        var path = Path.Combine(configRoot, "gog_store", "installed.json");
        if (!File.Exists(path))
            return entries;

        try
        {
            using var doc = JsonDocument.Parse(File.ReadAllText(path));
            var root = doc.RootElement;

            JsonElement list;
            if (root.ValueKind == JsonValueKind.Array)
            {
                list = root;
            }
            else if (root.ValueKind == JsonValueKind.Object && root.TryGetProperty("installed", out var installedProp))
            {
                list = installedProp;
            }
            else
            {
                return entries;
            }

            foreach (var obj in list.EnumerateArray())
            {
                var title = GetStringProperty(obj, "title") ?? GetStringProperty(obj, "appName");
                var installPath = GetStringProperty(obj, "install_path") ?? GetStringProperty(obj, "installPath") ?? GetStringProperty(obj, "installDir");

                if (!string.IsNullOrEmpty(installPath))
                    entries.Add(new HeroicEntry(title ?? Path.GetFileName(installPath), installPath, "GOG"));
            }
        }
        catch (Exception ex)
        {
            Console.WriteLine($"Heroic detection: failed to parse {path}: {ex.Message}");
        }

        return entries;
    }

    private static string? GetStringProperty(JsonElement element, string name) =>
        element.ValueKind == JsonValueKind.Object && element.TryGetProperty(name, out var value) && value.ValueKind == JsonValueKind.String
            ? value.GetString()
            : null;

    private static string NormalizeName(string name)
    {
        if (string.IsNullOrEmpty(name))
            return string.Empty;
        return new string(name.Where(char.IsLetterOrDigit).ToArray()).ToLowerInvariant();
    }

    private record HeroicEntry(string Title, string InstallPath, string Store);
}
