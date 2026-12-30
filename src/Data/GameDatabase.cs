using System.Collections.Generic;
using UltraPlusModManager.Models;
using UltraPlusModManager.Services;

namespace UltraPlusModManager.Data
{
    public static class GameDatabase
    {
        private static GameDataService _gameDataService = new GameDataService();

        /// <summary>
        /// Replaces the backing <see cref="GameDataService"/> with the instance initialized during
        /// startup so the app loads gamedata.json once instead of keeping two disconnected copies.
        /// </summary>
        public static void UseService(GameDataService service)
        {
            if (service != null)
                _gameDataService = service;
        }

        public static Dictionary<string, GameConfig> SupportedGames
        {
            get
            {
                if (!_gameDataService.IsInitialized)
                {
#pragma warning disable CS0618
                    _gameDataService.ReloadGameData();
#pragma warning restore CS0618
                }
                return _gameDataService.SupportedGames;
            }
        }

        public static Dictionary<string, string[]> GameSearchTerms
        {
            get
            {
                if (!_gameDataService.IsInitialized)
                {
#pragma warning disable CS0618
                    _gameDataService.ReloadGameData();
#pragma warning restore CS0618
                }
                return _gameDataService.GameSearchTerms;
            }
        }

        public static void ReloadGameData()
        {
#pragma warning disable CS0618
            _gameDataService.ReloadGameData();
#pragma warning restore CS0618
        }
    }
}
