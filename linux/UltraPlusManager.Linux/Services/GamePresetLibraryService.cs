using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Text.Json;
using UltraPlusModManager.Models;
using UltraPlusModManager.Services;

namespace UltraPlusManager.Linux.Services;

/// <summary>
/// Linux implementation of the durable per-game saved preset library, using the exact same
/// saved_game_presets.json schema as the Windows manager.
/// </summary>
public sealed class GamePresetLibraryService : IGamePresetLibraryService
{
    public const int MaximumNameLength = 80;
    public const int MaximumDescriptionLength = 1000;
    private const string LibraryFileName = "saved_game_presets.json";

    private static readonly ConcurrentDictionary<string, object> PathLocks =
        new(OperatingSystem.IsWindows() ? StringComparer.OrdinalIgnoreCase : StringComparer.Ordinal);
    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        WriteIndented = true,
        PropertyNameCaseInsensitive = true
    };

    private readonly object _syncRoot;
    private readonly string _libraryPath;

    public GamePresetLibraryService(IPathService pathService)
    {
        if (pathService == null) throw new ArgumentNullException(nameof(pathService));
        var directory = pathService.GetDataPath();
        Directory.CreateDirectory(directory);
        _libraryPath = Path.GetFullPath(Path.Combine(directory, LibraryFileName));
        _syncRoot = PathLocks.GetOrAdd(_libraryPath, _ => new object());
    }

    public IReadOnlyList<SavedGamePreset> GetPresets(string gameKey)
    {
        if (string.IsNullOrWhiteSpace(gameKey)) return Array.Empty<SavedGamePreset>();
        var normalizedGameKey = gameKey.Trim();

        lock (_syncRoot)
        {
            return LoadLibraryForRead().Presets
                .Where(preset => string.Equals(preset.GameKey, normalizedGameKey, StringComparison.OrdinalIgnoreCase))
                .OrderBy(preset => preset.Name, StringComparer.CurrentCultureIgnoreCase)
                .Select(preset => preset.Clone())
                .ToList();
        }
    }

    public IReadOnlyList<string> GetAvailablePresetNames(string gameKey, IEnumerable<string> installedPresetNames)
    {
        return installedPresetNames
            .Concat(GetPresets(gameKey).Select(preset => preset.Name))
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .ToList();
    }

    public IReadOnlyList<SavedGamePreset> GetAllPresets()
    {
        lock (_syncRoot)
        {
            return LoadLibraryForRead().Presets
                .OrderBy(preset => preset.GameDisplayName, StringComparer.CurrentCultureIgnoreCase)
                .ThenBy(preset => preset.Name, StringComparer.CurrentCultureIgnoreCase)
                .Select(preset => preset.Clone())
                .ToList();
        }
    }

    public SavedGamePreset? GetPreset(string gameKey, string presetName)
    {
        if (string.IsNullOrWhiteSpace(gameKey) || string.IsNullOrWhiteSpace(presetName)) return null;
        var normalizedGameKey = gameKey.Trim();
        var normalizedName = presetName.Trim();

        lock (_syncRoot)
        {
            return LoadLibraryForRead().Presets.FirstOrDefault(preset =>
                string.Equals(preset.GameKey, normalizedGameKey, StringComparison.OrdinalIgnoreCase) &&
                string.Equals(preset.Name, normalizedName, StringComparison.OrdinalIgnoreCase))?.Clone();
        }
    }

    public SavedGamePreset SavePreset(
        string gameKey,
        string gameDisplayName,
        string presetName,
        string description,
        IReadOnlyDictionary<string, string> settings)
    {
        var validationError = ValidatePreset(gameKey, presetName, description, settings);
        if (validationError != null) throw new ArgumentException(validationError);

        var normalizedGameKey = gameKey.Trim();
        var normalizedName = presetName.Trim();
        var normalizedDescription = description?.Trim() ?? string.Empty;
        var sanitizedSettings = SanitizeSettings(settings);
        if (sanitizedSettings.Count == 0)
            throw new ArgumentException("The preset must contain at least one setting.");

        var now = DateTimeOffset.UtcNow;

        lock (_syncRoot)
        {
            var library = LoadLibraryForWrite();
            var existing = library.Presets.FirstOrDefault(preset =>
                string.Equals(preset.GameKey, normalizedGameKey, StringComparison.OrdinalIgnoreCase) &&
                string.Equals(preset.Name, normalizedName, StringComparison.OrdinalIgnoreCase));

            if (existing == null)
            {
                existing = new SavedGamePreset
                {
                    GameKey = normalizedGameKey,
                    CreatedAtUtc = now
                };
                library.Presets.Add(existing);
            }

            existing.GameDisplayName = string.IsNullOrWhiteSpace(gameDisplayName)
                ? normalizedGameKey
                : gameDisplayName.Trim();
            existing.Name = normalizedName;
            existing.Description = normalizedDescription;
            existing.UpdatedAtUtc = now;
            existing.Settings = sanitizedSettings;

            SaveLibrary(library);
            return existing.Clone();
        }
    }

    public bool DeletePreset(string gameKey, string presetName)
    {
        if (string.IsNullOrWhiteSpace(gameKey) || string.IsNullOrWhiteSpace(presetName)) return false;
        var normalizedGameKey = gameKey.Trim();
        var normalizedName = presetName.Trim();

        lock (_syncRoot)
        {
            var library = LoadLibraryForWrite();
            var removed = library.Presets.RemoveAll(preset =>
                string.Equals(preset.GameKey, normalizedGameKey, StringComparison.OrdinalIgnoreCase) &&
                string.Equals(preset.Name, normalizedName, StringComparison.OrdinalIgnoreCase)) > 0;
            if (removed) SaveLibrary(library);
            return removed;
        }
    }

    public static string? ValidatePresetName(string? presetName)
    {
        if (string.IsNullOrWhiteSpace(presetName)) return "Enter a preset name.";

        var trimmedName = presetName.Trim();
        if (trimmedName.Length > MaximumNameLength)
            return $"Preset names are limited to {MaximumNameLength} characters.";
        if (PresetNameAlias.IsReservedBuiltInName(trimmedName))
            return "That name is reserved for an Ultra+ built-in preset.";
        if (trimmedName.StartsWith("💾", StringComparison.Ordinal) ||
            trimmedName.StartsWith("📥", StringComparison.Ordinal))
            return "Preset names cannot start with a preset-menu icon.";
        if (trimmedName.Contains('\r') || trimmedName.Contains('\n'))
            return "Preset names must fit on one line.";

        return null;
    }

    private static string? ValidatePreset(
        string? gameKey,
        string? presetName,
        string? description,
        IReadOnlyDictionary<string, string>? settings)
    {
        if (string.IsNullOrWhiteSpace(gameKey)) return "A game key is required.";
        var nameError = ValidatePresetName(presetName);
        if (nameError != null) return nameError;
        if ((description?.Length ?? 0) > MaximumDescriptionLength)
            return $"Preset descriptions are limited to {MaximumDescriptionLength} characters.";
        if (settings == null || settings.Count == 0)
            return "The preset must contain at least one setting.";
        return null;
    }

    private static Dictionary<string, string> SanitizeSettings(IReadOnlyDictionary<string, string> settings)
    {
        var result = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        foreach (var pair in settings)
        {
            if (!string.IsNullOrWhiteSpace(pair.Key) && pair.Value != null)
                result[pair.Key] = pair.Value;
        }
        return result;
    }

    private SavedGamePresetLibrary LoadLibraryForRead()
    {
        try
        {
            return LoadLibraryForWrite();
        }
        catch (Exception ex)
        {
            Debug.WriteLine($"Preset library load failed: {ex.Message}");
            return new SavedGamePresetLibrary();
        }
    }

    private SavedGamePresetLibrary LoadLibraryForWrite()
    {
        if (!File.Exists(_libraryPath)) return new SavedGamePresetLibrary();

        var json = File.ReadAllText(_libraryPath);
        var library = JsonSerializer.Deserialize<SavedGamePresetLibrary>(json, JsonOptions)
            ?? throw new InvalidDataException("Saved preset library is empty or malformed.");

        library.Presets ??= new List<SavedGamePreset>();
        library.Presets = library.Presets
            .Where(preset => preset != null &&
                !string.IsNullOrWhiteSpace(preset.GameKey) &&
                !string.IsNullOrWhiteSpace(preset.Name))
            .ToList();

        foreach (var preset in library.Presets)
        {
            preset.GameDisplayName ??= preset.GameKey;
            preset.Description ??= string.Empty;
            var normalized = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            if (preset.Settings != null)
            {
                foreach (var pair in preset.Settings)
                {
                    if (!string.IsNullOrWhiteSpace(pair.Key) && pair.Value != null)
                        normalized[pair.Key] = pair.Value;
                }
            }
            preset.Settings = normalized;
        }

        return library;
    }

    private void SaveLibrary(SavedGamePresetLibrary library)
    {
        AtomicFile.WriteAllText(_libraryPath, JsonSerializer.Serialize(library, JsonOptions));
    }
}
