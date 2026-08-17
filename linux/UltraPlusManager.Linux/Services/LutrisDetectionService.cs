using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Microsoft.Data.Sqlite;
using UltraPlusManager.Linux.Models;

namespace UltraPlusManager.Linux.Services;

/// <inheritdoc cref="ILutrisDetectionService"/>
public class LutrisDetectionService : ILutrisDetectionService
{
    private readonly IPathService _pathService;

    public LutrisDetectionService(IPathService pathService)
    {
        _pathService = pathService;
    }

    public void FillInInstalledGames(List<Game> games, GameData gameData)
    {
        var dbPath = FindDatabasePath();
        if (dbPath == null)
            return;

        List<LutrisEntry> entries;
        try
        {
            entries = ReadInstalledEntries(dbPath);
        }
        catch (Exception ex)
        {
            Console.WriteLine($"Lutris detection: failed to read {dbPath}: {ex.Message}");
            return;
        }

        if (entries.Count == 0)
            return;

        Console.WriteLine($"Found {entries.Count} installed Lutris game(s)");

        var entriesByNormalizedName = new Dictionary<string, LutrisEntry>(StringComparer.Ordinal);
        foreach (var entry in entries)
        {
            var normalized = NormalizeName(entry.Name);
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

            LutrisEntry? match = null;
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

            if (match == null || string.IsNullOrEmpty(match.Directory) || !Directory.Exists(match.Directory))
                continue;

            game.Path = match.Directory;
            game.IsInstalled = true;
            game.Platform = DescribePlatform(match.Service, match.Runner);
            game.HasUltraPlus = UltraPlusInstallDetector.IsInstalled(match.Directory, config);

            Console.WriteLine($"Found (Lutris): {game.DisplayName} at {match.Directory}, HasUltraPlus: {game.HasUltraPlus}");
        }
    }

    private string? FindDatabasePath()
    {
        var dataHome = Environment.GetEnvironmentVariable("XDG_DATA_HOME");
        var candidate = string.IsNullOrEmpty(dataHome)
            ? _pathService.ExpandPath("~/.local/share/lutris/pga.db")
            : Path.Combine(dataHome, "lutris", "pga.db");

        return _pathService.FileExists(candidate) ? candidate : null;
    }

    private static List<LutrisEntry> ReadInstalledEntries(string dbPath)
    {
        var entries = new List<LutrisEntry>();

        // Read-only connection: this is Lutris's live database, and it may have it open too.
        using var connection = new SqliteConnection($"Data Source={dbPath};Mode=ReadOnly");
        connection.Open();

        using var command = connection.CreateCommand();
        command.CommandText =
            "SELECT name, directory, service, runner FROM games " +
            "WHERE installed = 1 AND directory IS NOT NULL AND directory != ''";

        using var reader = command.ExecuteReader();
        while (reader.Read())
        {
            entries.Add(new LutrisEntry(
                Name: reader.IsDBNull(0) ? "" : reader.GetString(0),
                Directory: reader.IsDBNull(1) ? "" : reader.GetString(1),
                Service: reader.IsDBNull(2) ? null : reader.GetString(2),
                Runner: reader.IsDBNull(3) ? null : reader.GetString(3)));
        }

        return entries;
    }

    /// <summary>
    /// Lutris's "service" column names the storefront a game was installed through when
    /// installed via Lutris's own integration (gog, egs, itchio, ...); games installed
    /// directly through Lutris (most native Linux/Wine installs) have no service.
    /// </summary>
    private static string DescribePlatform(string? service, string? runner)
    {
        var storefront = service?.ToLowerInvariant() switch
        {
            "gog" => "GOG",
            "egs" => "Epic",
            "humblebundle" => "Humble",
            "itchio" => "itch.io",
            _ => null
        };

        return storefront != null ? $"Lutris ({storefront})" : "Lutris";
    }

    private static string NormalizeName(string name)
    {
        if (string.IsNullOrEmpty(name))
            return string.Empty;
        return new string(name.Where(char.IsLetterOrDigit).ToArray()).ToLowerInvariant();
    }

    private record LutrisEntry(string Name, string Directory, string? Service, string? Runner);
}
