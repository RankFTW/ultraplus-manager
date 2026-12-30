#nullable enable
using System;
using System.Collections.Generic;
using System.IO;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using UltraPlusModManager.Models;
using UltraPlusModManager.Services.Initialization;

namespace UltraPlusModManager.Services
{
    /// <summary>
    /// Service responsible for loading and managing game configuration data.
    /// Falls back to the bundled gamedata.json whenever the cached S3 copy is missing or corrupt.
    /// </summary>
    public class GameDataService : IInitializableService
    {
        private static readonly JsonSerializerOptions JsonOptions = new() { PropertyNameCaseInsensitive = true };

        private GameDataFile? _gameData;
        private bool _isInitialized;
        private bool _loadedFromCache;

        public event Action? DataUpdated;

        public bool IsInitialized => _isInitialized;

        public GameDataService()
        {
            _gameData = null;
            _isInitialized = false;
            _loadedFromCache = false;
        }

        public Dictionary<string, GameConfig> SupportedGames => _gameData?.SupportedGames ?? new Dictionary<string, GameConfig>();

        public Dictionary<string, string[]> GameSearchTerms => _gameData?.GameSearchTerms ?? new Dictionary<string, string[]>();

        public string Version => _gameData?.Version ?? "none";

        public string DataSource => _loadedFromCache ? "S3" : "Embedded C#";

        public async Task InitializeAsync(CancellationToken cancellationToken = default)
        {
            if (_isInitialized)
                return;

            cancellationToken.ThrowIfCancellationRequested();
            await LoadWithFallbackAsync(cancellationToken).ConfigureAwait(false);
            _isInitialized = true;
            DataUpdated?.Invoke();
        }

        public async Task ReloadAsync(CancellationToken cancellationToken = default)
        {
            await LoadWithFallbackAsync(cancellationToken).ConfigureAwait(false);
            _isInitialized = true;
            DataUpdated?.Invoke();
        }

        [Obsolete("Use ReloadAsync instead for proper async operation.")]
        public void ReloadGameData()
        {
            LoadWithFallbackSync();
            _isInitialized = true;
            DataUpdated?.Invoke();
        }

        private async Task LoadWithFallbackAsync(CancellationToken cancellationToken)
        {
            var writablePath = Path.Combine(PathService.GetDataPath(), "gamedata.json");
            var readOnlyPath = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "gamedata.json");

            if (await TryLoadFileAsync(writablePath, cancellationToken).ConfigureAwait(false))
            {
                _loadedFromCache = true;
                return;
            }

            if (await TryLoadFileAsync(readOnlyPath, cancellationToken).ConfigureAwait(false))
            {
                _loadedFromCache = false;
                return;
            }

            _gameData = null;
            _loadedFromCache = false;
        }

        private void LoadWithFallbackSync()
        {
            var writablePath = Path.Combine(PathService.GetDataPath(), "gamedata.json");
            var readOnlyPath = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "gamedata.json");

            if (TryLoadFileSync(writablePath))
            {
                _loadedFromCache = true;
                return;
            }

            if (TryLoadFileSync(readOnlyPath))
            {
                _loadedFromCache = false;
                return;
            }

            _gameData = null;
            _loadedFromCache = false;
        }

        private async Task<bool> TryLoadFileAsync(string path, CancellationToken cancellationToken)
        {
            if (!File.Exists(path)) return false;

            try
            {
                var json = await File.ReadAllTextAsync(path, cancellationToken).ConfigureAwait(false);
                var parsed = JsonSerializer.Deserialize<GameDataFile>(json, JsonOptions);
                if (parsed?.SupportedGames == null || parsed.SupportedGames.Count == 0)
                    return false;

                _gameData = parsed;
                return true;
            }
            catch (OperationCanceledException)
            {
                throw;
            }
            catch (Exception ex)
            {
                System.Diagnostics.Debug.WriteLine($"GameDataService failed to load '{path}': {ex.Message}");
                return false;
            }
        }

        private bool TryLoadFileSync(string path)
        {
            if (!File.Exists(path)) return false;

            try
            {
                var json = File.ReadAllText(path);
                var parsed = JsonSerializer.Deserialize<GameDataFile>(json, JsonOptions);
                if (parsed?.SupportedGames == null || parsed.SupportedGames.Count == 0)
                    return false;

                _gameData = parsed;
                return true;
            }
            catch (Exception ex)
            {
                System.Diagnostics.Debug.WriteLine($"GameDataService failed to load '{path}': {ex.Message}");
                return false;
            }
        }
    }
}
