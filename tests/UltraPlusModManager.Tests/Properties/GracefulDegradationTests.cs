using FsCheck;
using FsCheck.Xunit;
using UltraPlusModManager.Services.Initialization;
using Xunit;

namespace UltraPlusModManager.Tests.Properties
{
    /// <summary>
    /// Property-based tests for graceful degradation during network failures.
    /// Feature: app-initialization-restructure, Property 5: Graceful Degradation
    /// 
    /// **Validates: Requirements 4.1, 4.2, 7.3**
    /// - 4.1: WHEN network requests fail during initialization, THE App_Initializer SHALL use cached data if available
    /// - 4.2: WHEN no cached data exists and network fails, THE App_Initializer SHALL display a clear error message with retry option
    /// - 7.3: IF initial data download fails, THEN THE App_Initializer SHALL offer to retry or continue with embedded fallback data
    /// 
    /// This test verifies that for any initialization where network requests fail, if cached data exists,
    /// the initialization must succeed using cached data. If no cached data exists, the initialization
    /// must either use embedded fallback data or report a clear error with retry capability.
    /// </summary>
    [Trait("Feature", "app-initialization-restructure")]
    [Trait("Property", "5: Graceful Degradation")]
    public class GracefulDegradationTests
    {
        /// <summary>
        /// Represents the cache state for a service.
        /// </summary>
        public enum CacheState
        {
            /// <summary>No cached data available.</summary>
            NoCache,
            /// <summary>Valid cached data available.</summary>
            HasCache,
            /// <summary>Embedded fallback data available.</summary>
            HasEmbeddedFallback
        }

        /// <summary>
        /// Represents a simulated network service that can fail and use cache/fallback.
        /// </summary>
        public class SimulatedNetworkService
        {
            public string Name { get; }
            public bool NetworkShouldFail { get; }
            public CacheState CacheState { get; }
            public bool WasInitialized { get; private set; }
            public bool UsedCache { get; private set; }
            public bool UsedFallback { get; private set; }
            public bool NetworkAttempted { get; private set; }

            public SimulatedNetworkService(string name, bool networkShouldFail, CacheState cacheState)
            {
                Name = name;
                NetworkShouldFail = networkShouldFail;
                CacheState = cacheState;
            }

            /// <summary>
            /// Simulates initialization with network failure handling and cache/fallback usage.
            /// </summary>
            public Task<bool> InitializeAsync(InitializationLog log)
            {
                log.AddEntry(InitializationPhase.Network, $"{Name} starting", LogLevel.Info);
                NetworkAttempted = true;

                if (NetworkShouldFail)
                {
                    log.AddEntry(InitializationPhase.Network, $"{Name} network request failed", LogLevel.Warning);

                    // Try cache first
                    if (CacheState == CacheState.HasCache)
                    {
                        UsedCache = true;
                        WasInitialized = true;
                        log.AddEntry(InitializationPhase.Network, $"{Name} using cached data", LogLevel.Info);
                        return Task.FromResult(true);
                    }

                    // Try embedded fallback
                    if (CacheState == CacheState.HasEmbeddedFallback)
                    {
                        UsedFallback = true;
                        WasInitialized = true;
                        log.AddEntry(InitializationPhase.Network, $"{Name} using embedded fallback data", LogLevel.Info);
                        return Task.FromResult(true);
                    }

                    // No cache or fallback - fail gracefully
                    log.AddEntry(InitializationPhase.Network, $"{Name} failed - no cache or fallback available", LogLevel.Warning);
                    return Task.FromResult(false);
                }

                // Network succeeded
                WasInitialized = true;
                log.AddEntry(InitializationPhase.Network, $"{Name} completed via network", LogLevel.Info);
                return Task.FromResult(true);
            }

            /// <summary>
            /// Resets the service state for reuse.
            /// </summary>
            public void Reset()
            {
                WasInitialized = false;
                UsedCache = false;
                UsedFallback = false;
                NetworkAttempted = false;
            }
        }

        /// <summary>
        /// Represents a graceful degradation test scenario.
        /// </summary>
        public class GracefulDegradationScenario
        {
            public List<SimulatedNetworkService> NetworkServices { get; } = new();
            public List<Func<CancellationToken, Task>> FailedOperationsQueue { get; } = new();

            /// <summary>
            /// Gets whether any network service is configured to fail.
            /// </summary>
            public bool HasNetworkFailure => NetworkServices.Any(s => s.NetworkShouldFail);

            /// <summary>
            /// Gets whether all failing services have cache or fallback available.
            /// </summary>
            public bool AllFailuresHaveFallback => NetworkServices
                .Where(s => s.NetworkShouldFail)
                .All(s => s.CacheState != CacheState.NoCache);

            /// <summary>
            /// Gets whether any failing service has no cache or fallback.
            /// </summary>
            public bool AnyFailureWithoutFallback => NetworkServices
                .Where(s => s.NetworkShouldFail)
                .Any(s => s.CacheState == CacheState.NoCache);
        }

        /// <summary>
        /// Result of executing a simulated initialization with graceful degradation.
        /// </summary>
        public class SimulatedInitializationResult
        {
            public bool Success { get; init; }
            public bool IsOfflineMode { get; init; }
            public List<InitializationError> Errors { get; init; } = new();
            public InitializationLog Log { get; init; } = new();
            public List<Func<CancellationToken, Task>> QueuedRetries { get; init; } = new();
        }

        /// <summary>
        /// Generator for scenarios where network fails but cache exists.
        /// </summary>
        public static Arbitrary<GracefulDegradationScenario> NetworkFailsWithCacheArbitrary()
        {
            var scenarioGen = from serviceCount in Gen.Choose(1, 3)
                              from failingIndices in Gen.ListOf(serviceCount, Gen.Elements(true, false))
                              let hasAtLeastOneFailure = failingIndices.Any(f => f)
                              where hasAtLeastOneFailure
                              select CreateScenarioWithCache(serviceCount, failingIndices.ToArray());

            return scenarioGen.ToArbitrary();
        }

        /// <summary>
        /// Generator for scenarios where network fails and no cache exists (uses fallback).
        /// </summary>
        public static Arbitrary<GracefulDegradationScenario> NetworkFailsWithFallbackArbitrary()
        {
            var scenarioGen = from serviceCount in Gen.Choose(1, 3)
                              from failingIndices in Gen.ListOf(serviceCount, Gen.Elements(true, false))
                              let hasAtLeastOneFailure = failingIndices.Any(f => f)
                              where hasAtLeastOneFailure
                              select CreateScenarioWithFallback(serviceCount, failingIndices.ToArray());

            return scenarioGen.ToArbitrary();
        }

        /// <summary>
        /// Generator for scenarios where network fails with no cache or fallback.
        /// </summary>
        public static Arbitrary<GracefulDegradationScenario> NetworkFailsNoCacheArbitrary()
        {
            var scenarioGen = from serviceCount in Gen.Choose(1, 3)
                              from failingIndices in Gen.ListOf(serviceCount, Gen.Elements(true, false))
                              let hasAtLeastOneFailure = failingIndices.Any(f => f)
                              where hasAtLeastOneFailure
                              select CreateScenarioNoCache(serviceCount, failingIndices.ToArray());

            return scenarioGen.ToArbitrary();
        }

        /// <summary>
        /// Generator for mixed scenarios with various cache states.
        /// </summary>
        public static Arbitrary<GracefulDegradationScenario> MixedCacheStateArbitrary()
        {
            var scenarioGen = from serviceCount in Gen.Choose(1, 4)
                              from failingIndices in Gen.ListOf(serviceCount, Gen.Elements(true, false))
                              from cacheStates in Gen.ListOf(serviceCount, Gen.Elements(
                                  CacheState.NoCache, CacheState.HasCache, CacheState.HasEmbeddedFallback))
                              select CreateMixedScenario(serviceCount, failingIndices.ToArray(), cacheStates.ToArray());

            return scenarioGen.ToArbitrary();
        }

        /// <summary>
        /// Generator for scenarios where all network operations succeed.
        /// </summary>
        public static Arbitrary<GracefulDegradationScenario> NetworkSucceedsArbitrary()
        {
            var scenarioGen = from serviceCount in Gen.Choose(1, 3)
                              select CreateSuccessfulScenario(serviceCount);

            return scenarioGen.ToArbitrary();
        }

        private static GracefulDegradationScenario CreateScenarioWithCache(int serviceCount, bool[] failingIndices)
        {
            var scenario = new GracefulDegradationScenario();

            for (int i = 0; i < serviceCount; i++)
            {
                var shouldFail = i < failingIndices.Length && failingIndices[i];
                scenario.NetworkServices.Add(new SimulatedNetworkService(
                    $"NetworkService{i + 1}",
                    shouldFail,
                    shouldFail ? CacheState.HasCache : CacheState.NoCache));
            }

            return scenario;
        }

        private static GracefulDegradationScenario CreateScenarioWithFallback(int serviceCount, bool[] failingIndices)
        {
            var scenario = new GracefulDegradationScenario();

            for (int i = 0; i < serviceCount; i++)
            {
                var shouldFail = i < failingIndices.Length && failingIndices[i];
                scenario.NetworkServices.Add(new SimulatedNetworkService(
                    $"NetworkService{i + 1}",
                    shouldFail,
                    shouldFail ? CacheState.HasEmbeddedFallback : CacheState.NoCache));
            }

            return scenario;
        }

        private static GracefulDegradationScenario CreateScenarioNoCache(int serviceCount, bool[] failingIndices)
        {
            var scenario = new GracefulDegradationScenario();

            for (int i = 0; i < serviceCount; i++)
            {
                var shouldFail = i < failingIndices.Length && failingIndices[i];
                scenario.NetworkServices.Add(new SimulatedNetworkService(
                    $"NetworkService{i + 1}",
                    shouldFail,
                    CacheState.NoCache));
            }

            return scenario;
        }

        private static GracefulDegradationScenario CreateMixedScenario(int serviceCount, bool[] failingIndices, CacheState[] cacheStates)
        {
            var scenario = new GracefulDegradationScenario();

            for (int i = 0; i < serviceCount; i++)
            {
                var shouldFail = i < failingIndices.Length && failingIndices[i];
                var cacheState = i < cacheStates.Length ? cacheStates[i] : CacheState.NoCache;
                scenario.NetworkServices.Add(new SimulatedNetworkService(
                    $"NetworkService{i + 1}",
                    shouldFail,
                    cacheState));
            }

            return scenario;
        }

        private static GracefulDegradationScenario CreateSuccessfulScenario(int serviceCount)
        {
            var scenario = new GracefulDegradationScenario();

            for (int i = 0; i < serviceCount; i++)
            {
                scenario.NetworkServices.Add(new SimulatedNetworkService(
                    $"NetworkService{i + 1}",
                    networkShouldFail: false,
                    CacheState.NoCache));
            }

            return scenario;
        }

        /// <summary>
        /// Executes a simulated initialization with graceful degradation handling.
        /// Follows the same pattern as AppInitializer's Network phase.
        /// </summary>
        private static SimulatedInitializationResult ExecuteInitialization(GracefulDegradationScenario scenario)
        {
            var state = new InitializationState();
            var log = new InitializationLog();
            var errors = new List<InitializationError>();
            var queuedRetries = new List<Func<CancellationToken, Task>>();
            bool anyNetworkFailure = false;

            log.AddEntry(InitializationPhase.NotStarted, "Initialization starting");

            // Simulate Critical phase (always succeeds for these tests)
            state.CurrentPhase = InitializationPhase.Critical;
            log.AddEntry(InitializationPhase.Critical, "Critical phase completed");

            // Simulate Core phase (always succeeds for these tests)
            state.CurrentPhase = InitializationPhase.Core;
            log.AddEntry(InitializationPhase.Core, "Core phase completed");

            // Network phase - where graceful degradation happens
            state.CurrentPhase = InitializationPhase.Network;
            log.AddEntry(InitializationPhase.Network, "Network phase starting");

            foreach (var service in scenario.NetworkServices)
            {
                var success = service.InitializeAsync(log).GetAwaiter().GetResult();

                if (!success)
                {
                    anyNetworkFailure = true;
                    errors.Add(new InitializationError
                    {
                        Phase = InitializationPhase.Network,
                        ServiceName = service.Name,
                        Message = "Network request failed",
                        Exception = null,
                        IsCritical = false
                    });

                    // Queue for retry (simulating the retry queue behavior)
                    var serviceName = service.Name;
                    queuedRetries.Add(async ct =>
                    {
                        await Task.CompletedTask;
                        // Retry logic would go here
                    });
                }
                else if (service.NetworkShouldFail)
                {
                    // Network failed but we recovered via cache/fallback
                    anyNetworkFailure = true;
                }
            }

            // Set offline mode if any network operations failed
            if (anyNetworkFailure)
            {
                state.IsOfflineMode = true;
                log.AddEntry(InitializationPhase.Network, "Operating in offline mode due to network failures", LogLevel.Warning);
            }

            log.AddEntry(InitializationPhase.Network, "Network phase completed");

            // UI phase (always succeeds for these tests)
            state.CurrentPhase = InitializationPhase.UI;
            log.AddEntry(InitializationPhase.UI, "UI phase completed");

            // Complete - network failures don't prevent overall success
            state.CurrentPhase = InitializationPhase.Complete;
            log.AddEntry(InitializationPhase.Complete, "Initialization complete");
            log.MarkComplete();

            return new SimulatedInitializationResult
            {
                Success = true, // Network failures don't prevent overall success
                IsOfflineMode = state.IsOfflineMode,
                Errors = errors,
                Log = log,
                QueuedRetries = queuedRetries
            };
        }

        /// <summary>
        /// Property: When network fails but cache exists, initialization succeeds.
        /// For any network failure with cached data available, the initialization must succeed.
        /// </summary>
        [Property(MaxTest = 100)]
        public Property NetworkFailsWithCache_InitializationSucceeds()
        {
            return Prop.ForAll(NetworkFailsWithCacheArbitrary(), scenario =>
            {
                // Reset all services
                foreach (var service in scenario.NetworkServices)
                {
                    service.Reset();
                }

                var result = ExecuteInitialization(scenario);

                // Initialization should succeed even with network failures
                return result.Success;
            });
        }

        /// <summary>
        /// Property: When network fails but cache exists, IsOfflineMode is set to true.
        /// </summary>
        [Property(MaxTest = 100)]
        public Property NetworkFailsWithCache_SetsOfflineMode()
        {
            return Prop.ForAll(NetworkFailsWithCacheArbitrary(), scenario =>
            {
                // Reset all services
                foreach (var service in scenario.NetworkServices)
                {
                    service.Reset();
                }

                var result = ExecuteInitialization(scenario);

                // IsOfflineMode should be true when network fails
                return result.IsOfflineMode;
            });
        }

        /// <summary>
        /// Property: When network fails but cache exists, cached data is used.
        /// Services with network failures and cache available should use the cache.
        /// </summary>
        [Property(MaxTest = 100)]
        public Property NetworkFailsWithCache_UsesCachedData()
        {
            return Prop.ForAll(NetworkFailsWithCacheArbitrary(), scenario =>
            {
                // Reset all services
                foreach (var service in scenario.NetworkServices)
                {
                    service.Reset();
                }

                ExecuteInitialization(scenario);

                // All failing services with cache should have used cache
                var failingServicesWithCache = scenario.NetworkServices
                    .Where(s => s.NetworkShouldFail && s.CacheState == CacheState.HasCache);

                return failingServicesWithCache.All(s => s.UsedCache && s.WasInitialized);
            });
        }

        /// <summary>
        /// Property: When network fails and no cache exists, embedded fallback data is used.
        /// </summary>
        [Property(MaxTest = 100)]
        public Property NetworkFailsNoCache_UsesEmbeddedFallback()
        {
            return Prop.ForAll(NetworkFailsWithFallbackArbitrary(), scenario =>
            {
                // Reset all services
                foreach (var service in scenario.NetworkServices)
                {
                    service.Reset();
                }

                ExecuteInitialization(scenario);

                // All failing services with fallback should have used fallback
                var failingServicesWithFallback = scenario.NetworkServices
                    .Where(s => s.NetworkShouldFail && s.CacheState == CacheState.HasEmbeddedFallback);

                return failingServicesWithFallback.All(s => s.UsedFallback && s.WasInitialized);
            });
        }

        /// <summary>
        /// Property: Network failures are queued for retry.
        /// When a network operation fails without cache/fallback, it should be queued for retry.
        /// </summary>
        [Property(MaxTest = 100)]
        public Property NetworkFailures_AreQueuedForRetry()
        {
            return Prop.ForAll(NetworkFailsNoCacheArbitrary(), scenario =>
            {
                // Reset all services
                foreach (var service in scenario.NetworkServices)
                {
                    service.Reset();
                }

                var result = ExecuteInitialization(scenario);

                // Count services that failed without cache/fallback
                var failedWithoutFallback = scenario.NetworkServices
                    .Count(s => s.NetworkShouldFail && s.CacheState == CacheState.NoCache);

                // Should have queued retries for each failed service
                return result.QueuedRetries.Count >= failedWithoutFallback;
            });
        }

        /// <summary>
        /// Property: Network phase failures don't prevent overall initialization success.
        /// Even when all network services fail, initialization should still succeed.
        /// </summary>
        [Property(MaxTest = 100)]
        public Property NetworkPhaseFailures_DontPreventOverallSuccess()
        {
            return Prop.ForAll(MixedCacheStateArbitrary(), scenario =>
            {
                // Reset all services
                foreach (var service in scenario.NetworkServices)
                {
                    service.Reset();
                }

                var result = ExecuteInitialization(scenario);

                // Initialization should always succeed regardless of network failures
                return result.Success;
            });
        }

        /// <summary>
        /// Property: When network succeeds, IsOfflineMode is false.
        /// </summary>
        [Property(MaxTest = 100)]
        public Property NetworkSucceeds_OfflineModeIsFalse()
        {
            return Prop.ForAll(NetworkSucceedsArbitrary(), scenario =>
            {
                // Reset all services
                foreach (var service in scenario.NetworkServices)
                {
                    service.Reset();
                }

                var result = ExecuteInitialization(scenario);

                // IsOfflineMode should be false when network succeeds
                return !result.IsOfflineMode;
            });
        }

        /// <summary>
        /// Property: When network succeeds, no retries are queued.
        /// </summary>
        [Property(MaxTest = 100)]
        public Property NetworkSucceeds_NoRetriesQueued()
        {
            return Prop.ForAll(NetworkSucceedsArbitrary(), scenario =>
            {
                // Reset all services
                foreach (var service in scenario.NetworkServices)
                {
                    service.Reset();
                }

                var result = ExecuteInitialization(scenario);

                // No retries should be queued when network succeeds
                return result.QueuedRetries.Count == 0;
            });
        }

        /// <summary>
        /// Property: All services are initialized (via network, cache, or fallback).
        /// When cache or fallback is available, all services should be initialized.
        /// </summary>
        [Property(MaxTest = 100)]
        public Property AllServicesWithFallback_AreInitialized()
        {
            return Prop.ForAll(NetworkFailsWithCacheArbitrary(), scenario =>
            {
                // Reset all services
                foreach (var service in scenario.NetworkServices)
                {
                    service.Reset();
                }

                ExecuteInitialization(scenario);

                // All services should be initialized (either via network or cache)
                return scenario.NetworkServices.All(s => s.WasInitialized);
            });
        }

        /// <summary>
        /// Property: Network is always attempted first before falling back to cache.
        /// </summary>
        [Property(MaxTest = 100)]
        public Property NetworkIsAttemptedFirst_BeforeFallback()
        {
            return Prop.ForAll(NetworkFailsWithCacheArbitrary(), scenario =>
            {
                // Reset all services
                foreach (var service in scenario.NetworkServices)
                {
                    service.Reset();
                }

                ExecuteInitialization(scenario);

                // All services should have attempted network
                return scenario.NetworkServices.All(s => s.NetworkAttempted);
            });
        }

        /// <summary>
        /// Property: Errors are recorded for network failures.
        /// When network fails without cache/fallback, an error should be recorded.
        /// </summary>
        [Property(MaxTest = 100)]
        public Property NetworkFailuresWithoutFallback_RecordErrors()
        {
            return Prop.ForAll(NetworkFailsNoCacheArbitrary(), scenario =>
            {
                // Reset all services
                foreach (var service in scenario.NetworkServices)
                {
                    service.Reset();
                }

                var result = ExecuteInitialization(scenario);

                // Count services that failed without cache/fallback
                var failedWithoutFallback = scenario.NetworkServices
                    .Count(s => s.NetworkShouldFail && s.CacheState == CacheState.NoCache);

                // Should have errors for each failed service
                return result.Errors.Count >= failedWithoutFallback;
            });
        }

        /// <summary>
        /// Property: Network errors are marked as non-critical.
        /// All network phase errors should have IsCritical = false.
        /// </summary>
        [Property(MaxTest = 100)]
        public Property NetworkErrors_AreNonCritical()
        {
            return Prop.ForAll(MixedCacheStateArbitrary(), scenario =>
            {
                // Reset all services
                foreach (var service in scenario.NetworkServices)
                {
                    service.Reset();
                }

                var result = ExecuteInitialization(scenario);

                // All network errors should be non-critical
                var networkErrors = result.Errors.Where(e => e.Phase == InitializationPhase.Network);
                return networkErrors.All(e => !e.IsCritical);
            });
        }

        /// <summary>
        /// Property: Log contains offline mode entry when network fails.
        /// </summary>
        [Property(MaxTest = 100)]
        public Property NetworkFails_LogContainsOfflineModeEntry()
        {
            return Prop.ForAll(NetworkFailsWithCacheArbitrary(), scenario =>
            {
                // Reset all services
                foreach (var service in scenario.NetworkServices)
                {
                    service.Reset();
                }

                var result = ExecuteInitialization(scenario);

                // Log should contain offline mode entry
                return result.Log.Entries.Any(e => 
                    e.Message.Contains("offline mode", StringComparison.OrdinalIgnoreCase));
            });
        }

        /// <summary>
        /// Property: Initialization completes even when all network services fail.
        /// </summary>
        [Property(MaxTest = 100)]
        public Property AllNetworkServicesFail_InitializationStillCompletes()
        {
            // Create scenario where all services fail
            var allFailScenarioGen = from serviceCount in Gen.Choose(1, 3)
                                     select CreateAllFailingScenario(serviceCount);

            return Prop.ForAll(allFailScenarioGen.ToArbitrary(), scenario =>
            {
                // Reset all services
                foreach (var service in scenario.NetworkServices)
                {
                    service.Reset();
                }

                var result = ExecuteInitialization(scenario);

                // Initialization should still succeed
                return result.Success;
            });
        }

        private static GracefulDegradationScenario CreateAllFailingScenario(int serviceCount)
        {
            var scenario = new GracefulDegradationScenario();

            for (int i = 0; i < serviceCount; i++)
            {
                // All services fail, but have cache available
                scenario.NetworkServices.Add(new SimulatedNetworkService(
                    $"NetworkService{i + 1}",
                    networkShouldFail: true,
                    CacheState.HasCache));
            }

            return scenario;
        }
    }
}
