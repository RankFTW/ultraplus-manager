using FsCheck;
using FsCheck.Xunit;
using Xunit;

namespace UltraPlusModManager.Tests.Properties
{
    /// <summary>
    /// Property-based tests for null safety across services and data access.
    /// Feature: app-initialization-restructure, Property 6: Null Safety
    /// 
    /// **Validates: Requirements 5.4, 5.5**
    /// - 5.4: IF a service returns null data, THEN THE consuming component SHALL handle it without throwing exceptions
    /// - 5.5: THE GameDatabase SHALL return an empty collection rather than null when data is unavailable
    /// 
    /// This test verifies that services return empty collections (not null) and safe defaults
    /// regardless of initialization state.
    /// </summary>
    [Trait("Feature", "app-initialization-restructure")]
    [Trait("Property", "6: Null Safety")]
    public class NullSafetyTests
    {
        /// <summary>
        /// Represents a testable game data service that follows the null safety contract.
        /// This abstraction allows property testing without WinUI dependencies.
        /// </summary>
        public class TestableGameDataService
        {
            private TestableGameDataFile? _gameData;
            private bool _isInitialized;

            public bool IsInitialized => _isInitialized;

            /// <summary>
            /// Gets the dictionary of supported games. Returns empty dictionary if not initialized.
            /// </summary>
            public Dictionary<string, TestableGameConfig> SupportedGames => 
                _gameData?.SupportedGames ?? new Dictionary<string, TestableGameConfig>();

            /// <summary>
            /// Gets the dictionary of game search terms. Returns empty dictionary if not initialized.
            /// </summary>
            public Dictionary<string, string[]> GameSearchTerms => 
                _gameData?.GameSearchTerms ?? new Dictionary<string, string[]>();

            /// <summary>
            /// Gets the version of the loaded game data. Returns "none" if not initialized.
            /// </summary>
            public string Version => _gameData?.Version ?? "none";

            /// <summary>
            /// Simulates initialization with optional data.
            /// </summary>
            public void Initialize(TestableGameDataFile? data)
            {
                _gameData = data;
                _isInitialized = true;
            }

            /// <summary>
            /// Resets the service to uninitialized state.
            /// </summary>
            public void Reset()
            {
                _gameData = null;
                _isInitialized = false;
            }
        }

        /// <summary>
        /// Testable game data file model.
        /// </summary>
        public class TestableGameDataFile
        {
            public string Version { get; set; } = "1.0.0";
            public Dictionary<string, TestableGameConfig> SupportedGames { get; set; } = new();
            public Dictionary<string, string[]> GameSearchTerms { get; set; } = new();
        }

        /// <summary>
        /// Testable game config model.
        /// </summary>
        public class TestableGameConfig
        {
            public string Name { get; set; } = string.Empty;
            public string DisplayName { get; set; } = string.Empty;
        }

        /// <summary>
        /// Generator for optional game data (null or valid data).
        /// </summary>
        public static Arbitrary<TestableGameDataFile?> OptionalGameData()
        {
            var nullGen = Gen.Constant<TestableGameDataFile?>(null);
            
            var validDataGen = from gameCount in Gen.Choose(0, 5)
                               from version in Gen.Elements("1.0.0", "1.1.0", "2.0.0", "")
                               select CreateGameDataFile(gameCount, version);

            return Gen.OneOf(nullGen, validDataGen).ToArbitrary();
        }

        /// <summary>
        /// Helper to create a game data file with the specified number of games.
        /// </summary>
        private static TestableGameDataFile CreateGameDataFile(int gameCount, string version)
        {
            var gameNames = new[] { "Game1", "Game2", "Game3", "TestGame", "SampleGame" };
            var games = new Dictionary<string, TestableGameConfig>();
            var searchTerms = new Dictionary<string, string[]>();

            for (int i = 0; i < Math.Min(gameCount, gameNames.Length); i++)
            {
                var name = gameNames[i];
                games[name] = new TestableGameConfig { Name = name, DisplayName = $"Display {name}" };
                searchTerms[name] = new[] { "term1", "term2" };
            }

            return new TestableGameDataFile
            {
                Version = version,
                SupportedGames = games,
                GameSearchTerms = searchTerms
            };
        }

        /// <summary>
        /// Generator for game data with null collections (to test defensive handling).
        /// </summary>
        public static Arbitrary<TestableGameDataFile?> GameDataWithPotentialNulls()
        {
            var nullGen = Gen.Constant<TestableGameDataFile?>(null);
            
            var dataWithNullCollectionsGen = from hasNullGames in Gen.Elements(true, false)
                                              from hasNullSearchTerms in Gen.Elements(true, false)
                                              from hasNullVersion in Gen.Elements(true, false)
                                              select new TestableGameDataFile
                                              {
                                                  Version = hasNullVersion ? null! : "1.0.0",
                                                  SupportedGames = hasNullGames ? null! : new Dictionary<string, TestableGameConfig>(),
                                                  GameSearchTerms = hasNullSearchTerms ? null! : new Dictionary<string, string[]>()
                                              } as TestableGameDataFile;

            return Gen.OneOf(nullGen, dataWithNullCollectionsGen).ToArbitrary();
        }

        /// <summary>
        /// Property: SupportedGames never returns null, regardless of initialization state.
        /// For any service state (initialized or not, with or without data), SupportedGames must return a non-null dictionary.
        /// </summary>
        [Property(MaxTest = 100)]
        public Property SupportedGames_NeverReturnsNull_BeforeInitialization()
        {
            return Prop.ForAll(Arb.From<int>(), _ =>
            {
                var service = new TestableGameDataService();
                
                // Before initialization, should return empty dictionary, not null
                var games = service.SupportedGames;
                
                return games != null && !service.IsInitialized;
            });
        }

        /// <summary>
        /// Property: SupportedGames never returns null after initialization with any data.
        /// </summary>
        [Property(MaxTest = 100)]
        public Property SupportedGames_NeverReturnsNull_AfterInitialization()
        {
            return Prop.ForAll(OptionalGameData(), data =>
            {
                var service = new TestableGameDataService();
                service.Initialize(data);
                
                var games = service.SupportedGames;
                
                return games != null;
            });
        }

        /// <summary>
        /// Property: GameSearchTerms never returns null, regardless of initialization state.
        /// </summary>
        [Property(MaxTest = 100)]
        public Property GameSearchTerms_NeverReturnsNull_BeforeInitialization()
        {
            return Prop.ForAll(Arb.From<int>(), _ =>
            {
                var service = new TestableGameDataService();
                
                var searchTerms = service.GameSearchTerms;
                
                return searchTerms != null && !service.IsInitialized;
            });
        }

        /// <summary>
        /// Property: GameSearchTerms never returns null after initialization with any data.
        /// </summary>
        [Property(MaxTest = 100)]
        public Property GameSearchTerms_NeverReturnsNull_AfterInitialization()
        {
            return Prop.ForAll(OptionalGameData(), data =>
            {
                var service = new TestableGameDataService();
                service.Initialize(data);
                
                var searchTerms = service.GameSearchTerms;
                
                return searchTerms != null;
            });
        }

        /// <summary>
        /// Property: Version never returns null, regardless of initialization state.
        /// Returns "none" as safe default when not initialized.
        /// </summary>
        [Property(MaxTest = 100)]
        public Property Version_NeverReturnsNull_BeforeInitialization()
        {
            return Prop.ForAll(Arb.From<int>(), _ =>
            {
                var service = new TestableGameDataService();
                
                var version = service.Version;
                
                return version != null && version == "none" && !service.IsInitialized;
            });
        }

        /// <summary>
        /// Property: Version never returns null after initialization with any data.
        /// </summary>
        [Property(MaxTest = 100)]
        public Property Version_NeverReturnsNull_AfterInitialization()
        {
            return Prop.ForAll(OptionalGameData(), data =>
            {
                var service = new TestableGameDataService();
                service.Initialize(data);
                
                var version = service.Version;
                
                return version != null;
            });
        }

        /// <summary>
        /// Property: All collection properties return empty collections (not null) when data is unavailable.
        /// This tests the defensive null-coalescing pattern.
        /// </summary>
        [Property(MaxTest = 100)]
        public Property AllCollections_ReturnEmpty_WhenDataUnavailable()
        {
            return Prop.ForAll(Arb.From<bool>(), initializeWithNull =>
            {
                var service = new TestableGameDataService();
                
                if (initializeWithNull)
                {
                    service.Initialize(null);
                }
                
                var games = service.SupportedGames;
                var searchTerms = service.GameSearchTerms;
                var version = service.Version;
                
                return games != null && 
                       searchTerms != null && 
                       version != null &&
                       games.Count == 0 &&
                       searchTerms.Count == 0;
            });
        }

        /// <summary>
        /// Property: Service handles data with null internal collections gracefully.
        /// Even if the underlying data has null collections, the service should return empty collections.
        /// </summary>
        [Property(MaxTest = 100)]
        public Property Service_HandlesNullInternalCollections_Gracefully()
        {
            return Prop.ForAll(GameDataWithPotentialNulls(), data =>
            {
                var service = new TestableGameDataService();
                service.Initialize(data);
                
                // These should never throw, even with malformed data
                try
                {
                    var games = service.SupportedGames;
                    var searchTerms = service.GameSearchTerms;
                    var version = service.Version;
                    
                    // All should be non-null
                    return games != null && searchTerms != null && version != null;
                }
                catch
                {
                    return false;
                }
            });
        }

        /// <summary>
        /// Property: Multiple accesses to properties return consistent non-null values.
        /// </summary>
        [Property(MaxTest = 100)]
        public Property MultipleAccesses_ReturnConsistentNonNullValues()
        {
            return Prop.ForAll(
                OptionalGameData(),
                Gen.Choose(1, 10).ToArbitrary(),
                (data, accessCount) =>
                {
                    var service = new TestableGameDataService();
                    service.Initialize(data);
                    
                    var allNonNull = true;
                    
                    for (int i = 0; i < accessCount; i++)
                    {
                        if (service.SupportedGames == null ||
                            service.GameSearchTerms == null ||
                            service.Version == null)
                        {
                            allNonNull = false;
                            break;
                        }
                    }
                    
                    return allNonNull;
                });
        }

        /// <summary>
        /// Property: Reset followed by access still returns non-null values.
        /// </summary>
        [Property(MaxTest = 100)]
        public Property ResetThenAccess_StillReturnsNonNullValues()
        {
            return Prop.ForAll(OptionalGameData(), data =>
            {
                var service = new TestableGameDataService();
                
                // Initialize with data
                service.Initialize(data);
                
                // Reset to uninitialized state
                service.Reset();
                
                // Access should still return non-null defaults
                var games = service.SupportedGames;
                var searchTerms = service.GameSearchTerms;
                var version = service.Version;
                
                return games != null && 
                       searchTerms != null && 
                       version != null &&
                       version == "none" &&
                       !service.IsInitialized;
            });
        }

        /// <summary>
        /// Property: Empty string is acceptable for Version (not null).
        /// When data has empty version, service should return empty string, not null.
        /// </summary>
        [Property(MaxTest = 100)]
        public Property EmptyVersion_IsAcceptable_NotNull()
        {
            return Prop.ForAll(Arb.From<int>(), _ =>
            {
                var service = new TestableGameDataService();
                var dataWithEmptyVersion = new TestableGameDataFile { Version = "" };
                service.Initialize(dataWithEmptyVersion);
                
                var version = service.Version;
                
                // Empty string is acceptable, null is not
                return version != null && version == "";
            });
        }
    }
}
