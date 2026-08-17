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
    /// Implements IInitializableService for proper async initialization during app startup.
    /// </summary>
    public class GameDataService : IInitializableService
    {
        private readonly DataPersistenceService _dataService;
        private string _gameDataPath;
        private GameDataFile? _gameData;
        private bool _isInitialized;

        /// <summary>
        /// Event raised when game data is loaded or updated.
        /// Subscribers can use this to refresh UI or dependent data.
        /// </summary>
        public event Action? DataUpdated;

        /// <summary>
        /// Gets a value indicating whether the service has been successfully initialized.
        /// </summary>
        public bool IsInitialized => _isInitialized;

        /// <summary>
        /// Creates a new instance of GameDataService.
        /// Note: Call InitializeAsync before accessing data properties.
        /// </summary>
        public GameDataService()
        {
            _dataService = new DataPersistenceService();
            _gameDataPath = string.Empty;
            _gameData = null;
            _isInitialized = false;
        }

        /// <summary>
        /// Gets the dictionary of supported games. Returns empty dictionary if not initialized.
        /// </summary>
        public Dictionary<string, GameConfig> SupportedGames => _gameData?.SupportedGames ?? new Dictionary<string, GameConfig>();

        /// <summary>
        /// Gets the dictionary of game search terms. Returns empty dictionary if not initialized.
        /// </summary>
        public Dictionary<string, string[]> GameSearchTerms => _gameData?.GameSearchTerms ?? new Dictionary<string, string[]>();

        /// <summary>
        /// Gets the version of the loaded game data. Returns "none" if not initialized.
        /// </summary>
        public string Version => _gameData?.Version ?? "none";

        /// <summary>
        /// Gets the source of the game data (S3 or Embedded).
        /// </summary>
        public string DataSource => File.Exists(Path.Combine(PathService.GetDataPath(), "gamedata.json")) ? "S3" : "Embedded C#";

        /// <summary>
        /// Asynchronously initializes the service by loading game data.
        /// This method should be called once during application startup.
        /// </summary>
        /// <param name="cancellationToken">Token to cancel the initialization operation.</param>
        /// <returns>A task representing the asynchronous initialization operation.</returns>
        public async Task InitializeAsync(CancellationToken cancellationToken = default)
        {
            if (_isInitialized)
            {
                return;
            }

            cancellationToken.ThrowIfCancellationRequested();

            var writablePath = Path.Combine(PathService.GetDataPath(), "gamedata.json");
            var readOnlyPath = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "gamedata.json");

            _gameDataPath = File.Exists(writablePath) ? writablePath : readOnlyPath;

            await LoadGameDataAsync(cancellationToken);

            _isInitialized = true;
            DataUpdated?.Invoke();
        }

        /// <summary>
        /// Asynchronously loads game data from the configured path.
        /// </summary>
        private async Task LoadGameDataAsync(CancellationToken cancellationToken = default)
        {
            try
            {
                cancellationToken.ThrowIfCancellationRequested();

                if (File.Exists(_gameDataPath))
                {
                    var json = await File.ReadAllTextAsync(_gameDataPath, cancellationToken);
                    var options = new JsonSerializerOptions { PropertyNameCaseInsensitive = true };
                    _gameData = JsonSerializer.Deserialize<GameDataFile>(json, options);
                }
            }
            catch (OperationCanceledException)
            {
                throw;
            }
            catch
            {
                _gameData = null;
            }
        }

        /// <summary>
        /// Asynchronously reloads game data from disk.
        /// Updates the data path to prefer writable location if available.
        /// </summary>
        /// <returns>A task representing the asynchronous reload operation.</returns>
        public async Task ReloadAsync(CancellationToken cancellationToken = default)
        {
            var writablePath = Path.Combine(PathService.GetDataPath(), "gamedata.json");
            var readOnlyPath = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "gamedata.json");

            _gameDataPath = File.Exists(writablePath) ? writablePath : readOnlyPath;

            await LoadGameDataAsync(cancellationToken);
            DataUpdated?.Invoke();
        }

        /// <summary>
        /// Synchronously reloads game data. Prefer ReloadAsync when possible.
        /// Maintained for backward compatibility.
        /// </summary>
        [Obsolete("Use ReloadAsync instead for proper async operation.")]
        public void ReloadGameData()
        {
            var writablePath = Path.Combine(PathService.GetDataPath(), "gamedata.json");
            var readOnlyPath = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "gamedata.json");

            _gameDataPath = File.Exists(writablePath) ? writablePath : readOnlyPath;
            LoadGameDataSync();
            DataUpdated?.Invoke();
        }

        /// <summary>
        /// Synchronously loads game data. Used for backward compatibility.
        /// </summary>
        private void LoadGameDataSync()
        {
            try
            {
                if (File.Exists(_gameDataPath))
                {
                    var json = File.ReadAllText(_gameDataPath);
                    var options = new JsonSerializerOptions { PropertyNameCaseInsensitive = true };
                    _gameData = JsonSerializer.Deserialize<GameDataFile>(json, options);
                }
            }
            catch
            {
                _gameData = null;
            }
        }
    }
}