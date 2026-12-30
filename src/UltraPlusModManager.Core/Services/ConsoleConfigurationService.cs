#nullable enable
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using UltraPlusModManager.Models;

namespace UltraPlusModManager.Services;

/// <summary>
/// Only an explicit Apply creates an override. Detection, opening the UI and installing
/// an unmanaged game never create preferences or change its shipped console behavior.
/// </summary>
public sealed class ConsoleConfigurationService
{
    private static readonly object SyncRoot = new();
    private static readonly UTF8Encoding Utf8 = new(false, true);
    private readonly string _storageDirectory;

    public ConsoleConfigurationService(string dataDirectory)
    {
        _storageDirectory = Path.Combine(dataDirectory, "console_preferences");
    }

    public ConsolePreferences? GetSaved(string gameKey)
    {
        lock (SyncRoot)
        {
            var path = GetPreferencePath(gameKey);
            if (!File.Exists(path)) return null;
            try
            {
                var preferences = JsonSerializer.Deserialize<ConsolePreferences>(File.ReadAllText(path))
                    ?? throw new InvalidDataException("Empty console preferences.");
                if (preferences.Keys != null)
                    preferences.Keys = ConsoleModEditor.ValidateKeys(preferences.Keys);
                return preferences;
            }
            catch (Exception exception)
            {
                Debug.WriteLine($"Console preferences load failed for {gameKey}: {exception.Message}");
                throw new InvalidDataException("Saved console preferences could not be read. They have not been overwritten.", exception);
            }
        }
    }

    public static ConsolePreferences ReadInstalled(string ue4ssPath)
    {
        var paths = GetModPaths(ue4ssPath);
        return new ConsolePreferences
        {
            Enabled = ConsoleModEditor.ReadEnabled(File.ReadAllText(paths.ModsList), File.Exists(paths.EnabledFile)),
            Keys = ConsoleModEditor.ReadKeys(File.ReadAllText(paths.Script))
        };
    }

    public static ConsolePreferences CreatePreferences(
        ConsolePreferences installed, ConsolePreferences? saved, bool enabled, string keysText)
    {
        // Unknown scripts can still be enabled/disabled without guessing their key format.
        if (installed.Keys == null)
            return new ConsolePreferences { Enabled = enabled, Keys = saved?.Keys };

        var keys = ConsoleModEditor.ParseKeys(keysText);
        var keysChanged = !keys.SequenceEqual(installed.Keys, StringComparer.OrdinalIgnoreCase);
        return new ConsolePreferences
        {
            Enabled = enabled,
            Keys = keysChanged || saved?.Keys != null ? keys : null
        };
    }

    public void SaveAndApply(string gameKey, string ue4ssPath, ConsolePreferences preferences)
    {
        lock (SyncRoot)
        {
            // Validate all inputs and prepare every change before touching any live file.
            var changes = PrepareChanges(ue4ssPath, preferences);
            var preferencePath = GetPreferencePath(gameKey);
            var json = JsonSerializer.Serialize(preferences, new JsonSerializerOptions { WriteIndented = true });
            changes.Add(new FileChange(preferencePath, Utf8.GetBytes(json)));
            Commit(changes);
            Debug.WriteLine($"Console preferences saved for {gameKey}: enabled={preferences.Enabled}, customKeys={preferences.Keys != null}");
        }
    }

    /// <returns>False for an unmanaged game, with no game files read or written.</returns>
    public bool Reapply(string gameKey, string? ue4ssPath)
    {
        lock (SyncRoot)
        {
            var saved = GetSaved(gameKey);
            if (saved == null) return false;
            if (string.IsNullOrWhiteSpace(ue4ssPath))
                throw new DirectoryNotFoundException("Could not locate UE4SS to restore saved console preferences.");
            Commit(PrepareChanges(ue4ssPath, saved));
            Debug.WriteLine($"Console preferences reapplied for {gameKey}.");
            return true;
        }
    }

    /// <summary>Leaves current game files alone. Subsequent installs use shipped defaults.</summary>
    public void StopManaging(string gameKey)
    {
        lock (SyncRoot)
        {
            File.Delete(GetPreferencePath(gameKey));
            Debug.WriteLine($"Console preference persistence removed for {gameKey}.");
        }
    }

    private string GetPreferencePath(string gameKey)
    {
        if (string.IsNullOrWhiteSpace(gameKey)) throw new ArgumentException("A game key is required.");
        var keyHash = Convert.ToHexString(SHA256.HashData(Utf8.GetBytes(gameKey.ToUpperInvariant())));
        return Path.Combine(_storageDirectory, keyHash + ".json");
    }

    private static List<FileChange> PrepareChanges(string ue4ssPath, ConsolePreferences preferences)
    {
        var paths = GetModPaths(ue4ssPath);
        var changes = new List<FileChange>();
        if (preferences.Keys != null)
            changes.Add(EditText(paths.Script, text => ConsoleModEditor.SetKeys(text, preferences.Keys)));
        changes.Add(EditText(paths.ModsList, text => ConsoleModEditor.SetEnabled(text, preferences.Enabled)));
        // UE4SS can also discover enabled mods through this sentinel. Do not leave it
        // behind when the user explicitly disables ConsoleEnablerMod.
        if (!preferences.Enabled && File.Exists(paths.EnabledFile))
            changes.Add(new FileChange(paths.EnabledFile, null));
        return changes;
    }

    private static (string Script, string ModsList, string EnabledFile) GetModPaths(string ue4ssPath)
    {
        if (string.IsNullOrWhiteSpace(ue4ssPath))
            throw new DirectoryNotFoundException("Could not locate this game's UE4SS directory.");
        var mods = FindChild(ue4ssPath, "Mods");
        var mod = FindChild(mods, "ConsoleEnablerMod");
        var script = FindChild(FindChild(mod, "Scripts"), "main.lua");
        var modsList = FindChild(mods, "mods.txt");
        if (!File.Exists(script) || !File.Exists(modsList))
            throw new FileNotFoundException("ConsoleEnablerMod/Scripts/main.lua or Mods/mods.txt is missing. Install the game's UE4SS mod first.");
        return (script, modsList, FindChild(mod, "enabled.txt"));
    }

    private static string FindChild(string directory, string name)
    {
        var path = Path.Combine(directory, name);
        if (File.Exists(path) || Directory.Exists(path) || !Directory.Exists(directory)) return path;
        return Directory.EnumerateFileSystemEntries(directory)
            .FirstOrDefault(child => Path.GetFileName(child).Equals(name, StringComparison.OrdinalIgnoreCase)) ?? path;
    }

    private static FileChange EditText(string path, Func<string, string> edit)
    {
        var original = File.ReadAllBytes(path);
        var hasBom = original.Length >= 3 && original[0] == 0xEF && original[1] == 0xBB && original[2] == 0xBF;
        var offset = hasBom ? 3 : 0;
        var updated = Utf8.GetBytes(edit(Utf8.GetString(original, offset, original.Length - offset)));
        if (hasBom) updated = new byte[] { 0xEF, 0xBB, 0xBF }.Concat(updated).ToArray();
        return new FileChange(path, updated, original);
    }

    private static void Commit(List<FileChange> changes)
    {
        var applied = new List<FileChange>();
        try
        {
            foreach (var change in changes)
            {
                if (change.Original != null && change.Updated != null && change.Original.SequenceEqual(change.Updated))
                    continue;
                WriteAtomic(change.Path, change.Updated);
                applied.Add(change);
            }
        }
        catch (Exception exception)
        {
            var failures = new List<Exception> { exception };
            foreach (var change in applied.AsEnumerable().Reverse())
            {
                try { WriteAtomic(change.Path, change.Original); }
                catch (Exception rollbackError) { failures.Add(rollbackError); }
            }
            Debug.WriteLine($"Console configuration write failed: {exception.Message}; rollback failures={failures.Count - 1}");
            if (failures.Count > 1)
                throw new AggregateException("Console configuration failed and some files could not be restored. Check the game's console files before launching.", failures);
            throw new IOException("Console configuration could not be saved. Previous files were restored. " + exception.Message, exception);
        }
    }

    private static void WriteAtomic(string path, byte[]? content)
    {
        if (content == null) { File.Delete(path); return; }
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        var temporaryPath = path + "." + Guid.NewGuid().ToString("N") + ".tmp";
        try
        {
            File.WriteAllBytes(temporaryPath, content);
            File.Move(temporaryPath, path, true);
        }
        finally
        {
            if (File.Exists(temporaryPath)) File.Delete(temporaryPath);
        }
    }

    private sealed class FileChange
    {
        public string Path { get; }
        public byte[]? Original { get; }
        public byte[]? Updated { get; }

        public FileChange(string path, byte[]? updated, byte[]? original = null)
        {
            Path = path;
            Original = original ?? (File.Exists(path) ? File.ReadAllBytes(path) : null);
            Updated = updated;
        }
    }
}