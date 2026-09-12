using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Text.Json;
using UltraPlusModManager.Models;

namespace UltraPlusModManager.Services
{
    /// <summary>
    /// Stores user presets in the manager's durable data directory rather than inside a game.
    /// Entries are partitioned by the stable game key in the persisted library.
    /// </summary>
    public class GamePresetLibraryService
    {
        public const int MaximumNameLength = 80;
        public const int MaximumDescriptionLength = 1000;
        private const string LibraryFileName = "saved_game_presets.json";

        private readonly object _syncRoot = new();
        private readonly string _libraryPath;
        private readonly JsonSerializerOptions _jsonOptions = new() { WriteIndented = true };

        public GamePresetLibraryService(string storageDirectory = null)
        {
            var directory = string.IsNullOrWhiteSpace(storageDirectory)
                ? PathService.GetDataPath()
                : storageDirectory;
            Directory.CreateDirectory(directory);
            _libraryPath = Path.Combine(directory, LibraryFileName);
        }

        public IReadOnlyList<SavedGamePreset> GetPresets(string gameKey)
        {
            if (string.IsNullOrWhiteSpace(gameKey)) return Array.Empty<SavedGamePreset>();

            lock (_syncRoot)
            {
                return LoadLibrary().Presets
                    .Where(preset => string.Equals(preset.GameKey, gameKey, StringComparison.OrdinalIgnoreCase))
                    .OrderBy(preset => preset.Name, StringComparer.CurrentCultureIgnoreCase)
                    .Select(preset => preset.Clone())
                    .ToList();
            }
        }

        public IReadOnlyList<SavedGamePreset> GetAllPresets()
        {
            lock (_syncRoot)
            {
                return LoadLibrary().Presets
                    .OrderBy(preset => preset.GameDisplayName, StringComparer.CurrentCultureIgnoreCase)
                    .ThenBy(preset => preset.Name, StringComparer.CurrentCultureIgnoreCase)
                    .Select(preset => preset.Clone())
                    .ToList();
            }
        }

        public SavedGamePreset GetPreset(string gameKey, string presetName)
        {
            if (string.IsNullOrWhiteSpace(gameKey) || string.IsNullOrWhiteSpace(presetName)) return null;

            lock (_syncRoot)
            {
                return LoadLibrary().Presets.FirstOrDefault(preset =>
                    string.Equals(preset.GameKey, gameKey, StringComparison.OrdinalIgnoreCase) &&
                    string.Equals(preset.Name, presetName, StringComparison.OrdinalIgnoreCase))?.Clone();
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

            var normalizedName = presetName.Trim();
            var normalizedDescription = description?.Trim() ?? string.Empty;
            var now = DateTimeOffset.UtcNow;

            lock (_syncRoot)
            {
                var library = LoadLibrary();
                var existing = library.Presets.FirstOrDefault(preset =>
                    string.Equals(preset.GameKey, gameKey, StringComparison.OrdinalIgnoreCase) &&
                    string.Equals(preset.Name, normalizedName, StringComparison.OrdinalIgnoreCase));

                if (existing == null)
                {
                    existing = new SavedGamePreset
                    {
                        GameKey = gameKey.Trim(),
                        CreatedAtUtc = now
                    };
                    library.Presets.Add(existing);
                }

                existing.GameDisplayName = string.IsNullOrWhiteSpace(gameDisplayName)
                    ? gameKey.Trim()
                    : gameDisplayName.Trim();
                existing.Name = normalizedName;
                existing.Description = normalizedDescription;
                existing.UpdatedAtUtc = now;
                existing.Settings = settings
                    .Where(pair => !string.IsNullOrWhiteSpace(pair.Key) && pair.Value != null)
                    .ToDictionary(pair => pair.Key, pair => pair.Value, StringComparer.OrdinalIgnoreCase);

                SaveLibrary(library);
                return existing.Clone();
            }
        }

        public bool ImportPresetIfMissing(
            string gameKey,
            string gameDisplayName,
            string presetName,
            string description,
            IReadOnlyDictionary<string, string> settings)
        {
            if (GetPreset(gameKey, presetName) != null) return false;
            SavePreset(gameKey, gameDisplayName, presetName, description, settings);
            return true;
        }

        public bool DeletePreset(string gameKey, string presetName)
        {
            if (string.IsNullOrWhiteSpace(gameKey) || string.IsNullOrWhiteSpace(presetName)) return false;

            lock (_syncRoot)
            {
                var library = LoadLibrary();
                var removed = library.Presets.RemoveAll(preset =>
                    string.Equals(preset.GameKey, gameKey, StringComparison.OrdinalIgnoreCase) &&
                    string.Equals(preset.Name, presetName, StringComparison.OrdinalIgnoreCase)) > 0;
                if (removed) SaveLibrary(library);
                return removed;
            }
        }

        public static string ValidatePresetName(string presetName)
        {
            if (string.IsNullOrWhiteSpace(presetName)) return "Enter a preset name.";

            var trimmedName = presetName.Trim();
            if (trimmedName.Length > MaximumNameLength)
                return $"Preset names are limited to {MaximumNameLength} characters.";
            if (PresetNameAlias.IsReservedBuiltInName(trimmedName))
                return "That name is reserved for an Ultra+ built-in preset.";
            if (trimmedName.StartsWith("💾", StringComparison.Ordinal) ||
                trimmedName.StartsWith("📥", StringComparison.Ordinal))
            {
                return "Preset names cannot start with a preset-menu icon.";
            }
            if (trimmedName.Contains('\r') || trimmedName.Contains('\n'))
            {
                return "Preset names must fit on one line.";
            }

            return null;
        }

        private static string ValidatePreset(
            string gameKey,
            string presetName,
            string description,
            IReadOnlyDictionary<string, string> settings)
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

        private SavedGamePresetLibrary LoadLibrary()
        {
            if (!File.Exists(_libraryPath)) return new SavedGamePresetLibrary();

            try
            {
                var json = File.ReadAllText(_libraryPath);
                var library = JsonSerializer.Deserialize<SavedGamePresetLibrary>(json) ?? new SavedGamePresetLibrary();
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
                    preset.Settings = preset.Settings == null
                        ? new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
                        : new Dictionary<string, string>(preset.Settings, StringComparer.OrdinalIgnoreCase);
                }
                return library;
            }
            catch (Exception ex)
            {
                Debug.WriteLine($"Preset library load failed: {ex.Message}");
                return new SavedGamePresetLibrary();
            }
        }

        private void SaveLibrary(SavedGamePresetLibrary library)
        {
            var directory = Path.GetDirectoryName(_libraryPath);
            Directory.CreateDirectory(directory!);

            var temporaryPath = _libraryPath + "." + Guid.NewGuid().ToString("N") + ".tmp";
            try
            {
                File.WriteAllText(temporaryPath, JsonSerializer.Serialize(library, _jsonOptions));
                File.Move(temporaryPath, _libraryPath, overwrite: true);
            }
            finally
            {
                if (File.Exists(temporaryPath)) File.Delete(temporaryPath);
            }
        }
    }
}