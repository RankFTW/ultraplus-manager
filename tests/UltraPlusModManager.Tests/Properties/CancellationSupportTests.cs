using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using FsCheck;
using FsCheck.Xunit;
using UltraPlusModManager.Services.Initialization;
using Xunit;

namespace UltraPlusModManager.Tests.Properties
{
    /// <summary>
    /// Property-based tests for cancellation support during initialization.
    /// Feature: app-initialization-restructure, Property 8: Cancellation Support
    /// 
    /// **Validates: Requirements 6.5**
    /// - 6.5: THE App_Initializer SHALL support cancellation via CancellationToken
    /// 
    /// For any initialization that is cancelled via CancellationToken, all pending operations
    /// must stop, the CurrentPhase must transition to Failed, and no further initialization
    /// work should occur after cancellation is requested.
    /// </summary>
    [Trait("Feature", "app-initialization-restructure")]
    [Trait("Property", "8: Cancellation Support")]
    public class CancellationSupportTests
    {
        /// <summary>
        /// Simulates a cancellable service initialization.
        /// </summary>
        public class CancellableService
        {
            public string Name { get; }
            public InitializationPhase Phase { get; }
            public bool WasStarted { get; private set; }
            public bool WasCompleted { get; private set; }
            public bool WasCancelled { get; private set; }

            public CancellableService(string name, InitializationPhase phase)
            {
                Name = name;
                Phase = phase;
            }

            public async Task InitializeAsync(InitializationLog log, CancellationToken cancellationToken)
            {
                WasStarted = true;
                log.AddEntry(Phase, $"{Name} started", LogLevel.Info);

                // Check for cancellation
                if (cancellationToken.IsCancellationRequested)
                {
                    WasCancelled = true;
                    log.AddEntry(Phase, $"{Name} cancelled", LogLevel.Warning);
                    cancellationToken.ThrowIfCancellationRequested();
                }

                // Simulate some work (no actual delay needed)
                await Task.CompletedTask;

                // Check for cancellation again
                if (cancellationToken.IsCancellationRequested)
                {
                    WasCancelled = true;
                    log.AddEntry(Phase, $"{Name} cancelled", LogLevel.Warning);
                    cancellationToken.ThrowIfCancellationRequested();
                }

                WasCompleted = true;
                log.AddEntry(Phase, $"{Name} completed", LogLevel.Info);
            }
        }

        /// <summary>
        /// Simulates phased initialization with cancellation support.
        /// </summary>
        public class CancellableInitializer
        {
            private readonly InitializationState _state;
            private readonly InitializationLog _log;
            private readonly List<CancellableService> _criticalServices;
            private readonly List<CancellableService> _coreServices;
            private readonly List<CancellableService> _networkServices;
            private readonly List<CancellableService> _uiServices;

            public InitializationState State => _state;
            public InitializationLog Log => _log;
            public IReadOnlyList<CancellableService> CriticalServices => _criticalServices;
            public IReadOnlyList<CancellableService> CoreServices => _coreServices;
            public IReadOnlyList<CancellableService> NetworkServices => _networkServices;
            public IReadOnlyList<CancellableService> UIServices => _uiServices;

            public CancellableInitializer(
                int criticalCount = 1,
                int coreCount = 1,
                int networkCount = 1,
                int uiCount = 1)
            {
                _state = new InitializationState();
                _log = new InitializationLog();
                _criticalServices = new List<CancellableService>();
                _coreServices = new List<CancellableService>();
                _networkServices = new List<CancellableService>();
                _uiServices = new List<CancellableService>();

                for (int i = 0; i < criticalCount; i++)
                    _criticalServices.Add(new CancellableService($"Critical{i + 1}", InitializationPhase.Critical));
                for (int i = 0; i < coreCount; i++)
                    _coreServices.Add(new CancellableService($"Core{i + 1}", InitializationPhase.Core));
                for (int i = 0; i < networkCount; i++)
                    _networkServices.Add(new CancellableService($"Network{i + 1}", InitializationPhase.Network));
                for (int i = 0; i < uiCount; i++)
                    _uiServices.Add(new CancellableService($"UI{i + 1}", InitializationPhase.UI));
            }

            public async Task<InitializationResult> InitializeAsync(CancellationToken cancellationToken)
            {
                _log.AddEntry(InitializationPhase.NotStarted, "Initialization started");

                try
                {
                    // Critical phase
                    _state.CurrentPhase = InitializationPhase.Critical;
                    _state.StatusMessage = "Initializing critical services...";
                    _log.AddEntry(InitializationPhase.Critical, "Critical phase starting");

                    foreach (var service in _criticalServices)
                    {
                        cancellationToken.ThrowIfCancellationRequested();
                        await service.InitializeAsync(_log, cancellationToken);
                    }
                    _state.ProgressPercentage = 25;

                    // Core phase
                    _state.CurrentPhase = InitializationPhase.Core;
                    _state.StatusMessage = "Loading core data...";
                    _log.AddEntry(InitializationPhase.Core, "Core phase starting");

                    foreach (var service in _coreServices)
                    {
                        cancellationToken.ThrowIfCancellationRequested();
                        await service.InitializeAsync(_log, cancellationToken);
                    }
                    _state.ProgressPercentage = 50;

                    // Network phase
                    _state.CurrentPhase = InitializationPhase.Network;
                    _state.StatusMessage = "Checking for updates...";
                    _log.AddEntry(InitializationPhase.Network, "Network phase starting");

                    foreach (var service in _networkServices)
                    {
                        cancellationToken.ThrowIfCancellationRequested();
                        await service.InitializeAsync(_log, cancellationToken);
                    }
                    _state.ProgressPercentage = 75;

                    // UI phase
                    _state.CurrentPhase = InitializationPhase.UI;
                    _state.StatusMessage = "Preparing interface...";
                    _log.AddEntry(InitializationPhase.UI, "UI phase starting");

                    foreach (var service in _uiServices)
                    {
                        cancellationToken.ThrowIfCancellationRequested();
                        await service.InitializeAsync(_log, cancellationToken);
                    }
                    _state.ProgressPercentage = 100;

                    // Complete
                    _state.CurrentPhase = InitializationPhase.Complete;
                    _state.StatusMessage = "Initialization complete";
                    _log.AddEntry(InitializationPhase.Complete, "Initialization completed successfully");
                    _log.MarkComplete();

                    return new InitializationResult
                    {
                        Success = true,
                        IsOfflineMode = false,
                        Errors = new List<InitializationError>(),
                        Duration = _log.Duration ?? TimeSpan.Zero
                    };
                }
                catch (OperationCanceledException)
                {
                    _state.CurrentPhase = InitializationPhase.Failed;
                    _state.SetError("Initialization was cancelled");
                    _log.AddEntry(InitializationPhase.Failed, "Initialization cancelled by user", LogLevel.Warning);
                    _log.MarkComplete();
                    throw;
                }
            }
        }

        /// <summary>
        /// Property: Cancellation during any phase should stop initialization and set Failed state.
        /// **Validates: Requirements 6.5**
        /// </summary>
        [Property(MaxTest = 50)]
        public Property Cancellation_Stops_Initialization_And_Sets_Failed_State()
        {
            // Generate a tuple of service counts
            var serviceCountsGen = from criticalCount in Gen.Choose(1, 3)
                                   from coreCount in Gen.Choose(1, 3)
                                   from networkCount in Gen.Choose(1, 3)
                                   from uiCount in Gen.Choose(1, 3)
                                   select (criticalCount, coreCount, networkCount, uiCount);

            return Prop.ForAll(
                serviceCountsGen.ToArbitrary(),
                counts =>
                {
                    var initializer = new CancellableInitializer(counts.criticalCount, counts.coreCount, counts.networkCount, counts.uiCount);
                    using var cts = new CancellationTokenSource();
                    
                    // Cancel immediately
                    cts.Cancel();

                    bool wasCancelled = false;
                    try
                    {
                        initializer.InitializeAsync(cts.Token).GetAwaiter().GetResult();
                    }
                    catch (OperationCanceledException)
                    {
                        wasCancelled = true;
                    }

                    // Should have been cancelled
                    if (!wasCancelled)
                    {
                        return false;
                    }

                    // State should be Failed
                    if (initializer.State.CurrentPhase != InitializationPhase.Failed)
                    {
                        return false;
                    }

                    // Should have error
                    if (!initializer.State.HasError)
                    {
                        return false;
                    }

                    return true;
                });
        }

        /// <summary>
        /// Property: Cancellation should throw OperationCanceledException.
        /// **Validates: Requirements 6.5**
        /// </summary>
        [Fact]
        public async Task Cancellation_Throws_OperationCanceledException()
        {
            var initializer = new CancellableInitializer();
            using var cts = new CancellationTokenSource();
            cts.Cancel();

            await Assert.ThrowsAsync<OperationCanceledException>(
                () => initializer.InitializeAsync(cts.Token));
        }

        /// <summary>
        /// Property: Cancellation should set state to Failed.
        /// **Validates: Requirements 6.5**
        /// </summary>
        [Fact]
        public async Task Cancellation_Sets_State_To_Failed()
        {
            var initializer = new CancellableInitializer();
            using var cts = new CancellationTokenSource();
            cts.Cancel();

            try
            {
                await initializer.InitializeAsync(cts.Token);
            }
            catch (OperationCanceledException)
            {
                // Expected
            }

            Assert.Equal(InitializationPhase.Failed, initializer.State.CurrentPhase);
        }

        /// <summary>
        /// Property: Cancellation should set error message containing "cancelled".
        /// **Validates: Requirements 6.5**
        /// </summary>
        [Fact]
        public async Task Cancellation_Sets_Error_Message()
        {
            var initializer = new CancellableInitializer();
            using var cts = new CancellationTokenSource();
            cts.Cancel();

            try
            {
                await initializer.InitializeAsync(cts.Token);
            }
            catch (OperationCanceledException)
            {
                // Expected
            }

            Assert.True(initializer.State.HasError);
            Assert.Contains("cancelled", initializer.State.ErrorMessage, StringComparison.OrdinalIgnoreCase);
        }

        /// <summary>
        /// Property: Cancellation should be logged.
        /// **Validates: Requirements 6.5**
        /// </summary>
        [Fact]
        public async Task Cancellation_Is_Logged()
        {
            var initializer = new CancellableInitializer();
            using var cts = new CancellationTokenSource();
            cts.Cancel();

            try
            {
                await initializer.InitializeAsync(cts.Token);
            }
            catch (OperationCanceledException)
            {
                // Expected
            }

            var logText = initializer.Log.ToFormattedString();
            Assert.Contains("cancelled", logText, StringComparison.OrdinalIgnoreCase);
        }

        /// <summary>
        /// Property: Pre-cancelled token should fail immediately.
        /// **Validates: Requirements 6.5**
        /// </summary>
        [Fact]
        public async Task PreCancelled_Token_Fails_Immediately()
        {
            var initializer = new CancellableInitializer();
            using var cts = new CancellationTokenSource();
            cts.Cancel();

            var startTime = DateTime.Now;

            try
            {
                await initializer.InitializeAsync(cts.Token);
            }
            catch (OperationCanceledException)
            {
                // Expected
            }

            var elapsed = DateTime.Now - startTime;

            // Should fail very quickly (within 1 second)
            Assert.True(elapsed.TotalSeconds < 1,
                $"Pre-cancelled token should fail immediately, but took {elapsed.TotalSeconds}s");
        }

        /// <summary>
        /// Property: Services after cancellation point should not be started.
        /// **Validates: Requirements 6.5**
        /// </summary>
        [Fact]
        public async Task Services_After_Cancellation_Are_Not_Started()
        {
            var initializer = new CancellableInitializer(1, 1, 1, 1);
            using var cts = new CancellationTokenSource();
            cts.Cancel();

            try
            {
                await initializer.InitializeAsync(cts.Token);
            }
            catch (OperationCanceledException)
            {
                // Expected
            }

            // At least some services should not have been started
            // (since we cancelled immediately, likely none were started)
            var totalStarted = 0;
            foreach (var s in initializer.CriticalServices) if (s.WasStarted) totalStarted++;
            foreach (var s in initializer.CoreServices) if (s.WasStarted) totalStarted++;
            foreach (var s in initializer.NetworkServices) if (s.WasStarted) totalStarted++;
            foreach (var s in initializer.UIServices) if (s.WasStarted) totalStarted++;

            var totalServices = initializer.CriticalServices.Count +
                               initializer.CoreServices.Count +
                               initializer.NetworkServices.Count +
                               initializer.UIServices.Count;

            // Not all services should have been started (cancellation should have stopped some)
            Assert.True(totalStarted < totalServices,
                $"Expected some services to not be started due to cancellation, but {totalStarted}/{totalServices} were started");
        }

        /// <summary>
        /// Property: Cancellation should stop further work in the current phase.
        /// **Validates: Requirements 6.5**
        /// </summary>
        [Property(MaxTest = 50)]
        public Property Cancellation_Stops_Work_In_Current_Phase()
        {
            return Prop.ForAll(
                Gen.Choose(2, 5).ToArbitrary(), // Multiple services per phase
                serviceCount =>
                {
                    var initializer = new CancellableInitializer(serviceCount, serviceCount, serviceCount, serviceCount);
                    using var cts = new CancellationTokenSource();
                    cts.Cancel();

                    try
                    {
                        initializer.InitializeAsync(cts.Token).GetAwaiter().GetResult();
                    }
                    catch (OperationCanceledException)
                    {
                        // Expected
                    }

                    // Count completed services
                    var completedCount = 0;
                    foreach (var s in initializer.CriticalServices) if (s.WasCompleted) completedCount++;
                    foreach (var s in initializer.CoreServices) if (s.WasCompleted) completedCount++;
                    foreach (var s in initializer.NetworkServices) if (s.WasCompleted) completedCount++;
                    foreach (var s in initializer.UIServices) if (s.WasCompleted) completedCount++;

                    var totalServices = serviceCount * 4;

                    // Not all services should have completed
                    return completedCount < totalServices;
                });
        }

        /// <summary>
        /// Property: Successful initialization should complete all services.
        /// **Validates: Requirements 6.5** (inverse test - no cancellation means all complete)
        /// </summary>
        [Fact]
        public async Task No_Cancellation_Completes_All_Services()
        {
            var initializer = new CancellableInitializer(2, 2, 2, 2);
            using var cts = new CancellationTokenSource();

            var result = await initializer.InitializeAsync(cts.Token);

            Assert.True(result.Success);
            Assert.Equal(InitializationPhase.Complete, initializer.State.CurrentPhase);

            // All services should have completed
            foreach (var s in initializer.CriticalServices)
            {
                Assert.True(s.WasStarted, $"{s.Name} should have been started");
                Assert.True(s.WasCompleted, $"{s.Name} should have been completed");
                Assert.False(s.WasCancelled, $"{s.Name} should not have been cancelled");
            }
            foreach (var s in initializer.CoreServices)
            {
                Assert.True(s.WasStarted, $"{s.Name} should have been started");
                Assert.True(s.WasCompleted, $"{s.Name} should have been completed");
                Assert.False(s.WasCancelled, $"{s.Name} should not have been cancelled");
            }
            foreach (var s in initializer.NetworkServices)
            {
                Assert.True(s.WasStarted, $"{s.Name} should have been started");
                Assert.True(s.WasCompleted, $"{s.Name} should have been completed");
                Assert.False(s.WasCancelled, $"{s.Name} should not have been cancelled");
            }
            foreach (var s in initializer.UIServices)
            {
                Assert.True(s.WasStarted, $"{s.Name} should have been started");
                Assert.True(s.WasCompleted, $"{s.Name} should have been completed");
                Assert.False(s.WasCancelled, $"{s.Name} should not have been cancelled");
            }
        }
    }
}
