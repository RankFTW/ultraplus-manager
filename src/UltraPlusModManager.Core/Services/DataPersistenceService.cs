using System;
using System.Collections.Concurrent;
using System.Diagnostics.CodeAnalysis;
using System.IO;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;

namespace UltraPlusModManager.Services
{
    public class DataPersistenceService
    {
        private static readonly JsonSerializerOptions IndentedOptions = new() { WriteIndented = true };
        private static readonly ConcurrentDictionary<string, object> FileLocks = new(StringComparer.OrdinalIgnoreCase);

        private static readonly string[] CacheFiles =
        {
            "gamedata.json",
            "mods_manifest.json",
            "addons_manifest.json",
            "GAMES_TABLE.html",
            "description_overrides.json",
            "name_overrides.json",
            "ui_categories.json",
            "faq.json",
            "ue4ss_cache.json",
            "detected_games_cache.json"
        };

        private static readonly string[] CacheDirectories =
        {
            "Thumbnails",
            "ue4ss_cache"
        };

        private readonly string _appDataPath;

        public DataPersistenceService() : this(PathService.GetDataPath())
        {
        }

        public DataPersistenceService(string storageDirectory)
        {
            _appDataPath = storageDirectory;
            Directory.CreateDirectory(_appDataPath);
        }

        [UnconditionalSuppressMessage("Trimming", "IL2026:Members annotated with 'RequiresUnreferencedCodeAttribute' require dynamic access otherwise can break functionality when trimming application code", Justification = "Types used are preserved")]
        public async Task SaveDataAsync<T>(string fileName, T data)
        {
            var filePath = Path.Combine(_appDataPath, fileName);
            var json = JsonSerializer.Serialize(data, IndentedOptions);
            await AtomicFile.WriteAllTextAsync(filePath, json).ConfigureAwait(false);
        }

        [UnconditionalSuppressMessage("Trimming", "IL2026:Members annotated with 'RequiresUnreferencedCodeAttribute' require dynamic access otherwise can break functionality when trimming application code", Justification = "Types used are preserved")]
        public async Task<T> LoadDataAsync<T>(string fileName) where T : new()
        {
            var filePath = Path.Combine(_appDataPath, fileName);
            if (!File.Exists(filePath))
                return new T();

            for (var attempt = 0; attempt < 3; attempt++)
            {
                try
                {
                    var json = await File.ReadAllTextAsync(filePath).ConfigureAwait(false);
                    return JsonSerializer.Deserialize<T>(json) ?? new T();
                }
                catch (IOException) when (attempt < 2)
                {
                    await Task.Delay(25 * (attempt + 1)).ConfigureAwait(false);
                }
                catch (Exception ex)
                {
                    System.Diagnostics.Debug.WriteLine($"DataPersistenceService.LoadDataAsync({fileName}) failed: {ex.Message}");
                    return new T();
                }
            }

            return new T();
        }

        [UnconditionalSuppressMessage("Trimming", "IL2026:Members annotated with 'RequiresUnreferencedCodeAttribute' require dynamic access otherwise can break functionality when trimming application code", Justification = "Types used are preserved")]
        public void SaveData<T>(string fileName, T data)
        {
            var filePath = Path.Combine(_appDataPath, fileName);
            var fileLock = FileLocks.GetOrAdd(Path.GetFullPath(filePath), _ => new object());
            var json = JsonSerializer.Serialize(data, IndentedOptions);
            lock (fileLock)
            {
                AtomicFile.WriteAllText(filePath, json);
            }
        }

        [UnconditionalSuppressMessage("Trimming", "IL2026:Members annotated with 'RequiresUnreferencedCodeAttribute' require dynamic access otherwise can break functionality when trimming application code", Justification = "Types used are preserved")]
        public T LoadData<T>(string fileName) where T : new()
        {
            var filePath = Path.Combine(_appDataPath, fileName);
            if (!File.Exists(filePath))
                return new T();

            var fileLock = FileLocks.GetOrAdd(Path.GetFullPath(filePath), _ => new object());
            lock (fileLock)
            {
                for (var attempt = 0; attempt < 3; attempt++)
                {
                    try
                    {
                        var json = File.ReadAllText(filePath);
                        return JsonSerializer.Deserialize<T>(json) ?? new T();
                    }
                    catch (IOException) when (attempt < 2)
                    {
                        Thread.Sleep(25 * (attempt + 1));
                    }
                    catch (Exception ex)
                    {
                        System.Diagnostics.Debug.WriteLine($"DataPersistenceService.LoadData({fileName}) failed: {ex.Message}");
                        return new T();
                    }
                }
            }

            return new T();
        }

        public string GetDataPath(string fileName = "")
        {
            return string.IsNullOrEmpty(fileName) ? _appDataPath : Path.Combine(_appDataPath, fileName);
        }

        /// <summary>
        /// Clears only regenerable downloaded caches (manifests, gamedata, overrides, FAQ,
        /// status table, UE4SS cache, and cached thumbnails). Durable user data — saved presets,
        /// console settings, preferences, manual game overrides, and install registries — is preserved.
        /// </summary>
        public void ClearCache()
        {
            if (!Directory.Exists(_appDataPath))
                return;

            foreach (var file in CacheFiles)
            {
                AtomicFile.SafeDelete(Path.Combine(_appDataPath, file));
            }

            foreach (var dir in CacheDirectories)
            {
                var path = Path.Combine(_appDataPath, dir);
                if (!Directory.Exists(path)) continue;
                try
                {
                    Directory.Delete(path, true);
                }
                catch (Exception ex)
                {
                    System.Diagnostics.Debug.WriteLine($"Error clearing cache directory '{dir}': {ex.Message}");
                }
            }
        }

        /// <summary>
        /// Preserved for compatibility; delegates to <see cref="ClearCache"/> so durable user data
        /// (saved presets, install registries, preferences) is never destroyed.
        /// </summary>
        public void ClearAllData() => ClearCache();
    }
}
