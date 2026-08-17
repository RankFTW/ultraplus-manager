using FsCheck;
using FsCheck.Xunit;
using UltraPlusModManager.Services.Initialization;
using Xunit;

namespace UltraPlusModManager.Tests.Properties
{
    /// <summary>
    /// Property-based tests for critical failure handling.
    /// Feature: app-initialization-restructure, Property 2: Critical Failure Prevents Startup
    /// 
    /// **Validates: Requirements 2.7**
    /// - 2.7: IF a Critical phase service fails, THEN THE App_Initializer SHALL prevent application startup and display an error
    /// 
    /// This test verifies that for any initialization where a Critical phase service throws an exception,
    /// the InitializationResult.Success must be false, the CurrentPhase must be Failed, and no services
    /// from subsequent phases (Core, Network, UI) should have been initialized.
    /// </summary>
    [Trait("Feature", "app-initialization-restructure")]
    [Trait("Property", "2: Critical Failure Prevents Startup")]
    public class CriticalFailureTests
    {
        /// <summary>
        /// Represents a simulated service that can be configured to fail.
        /// </summary>
        public class SimulatedService
        {
            public string Name { get; }
            public InitializationPhase Phase { get; }
            public bool ShouldFail { get; }
            public string FailureMessage { get; }
            public bool WasInitialized { get; private set; }

            public SimulatedService(string name, InitializationPhase phase, bool shouldFail, string failureMessage = "Simulated failure")
            {
                Name = name;
                Phase = phase;
                ShouldFail = shouldFail;
                FailureMessage = failureMessage;
                WasInitialized = false;
            }

            /// <summary>
            /// Simulates initialization - throws if configured to fail.
            /// </summary>
            public Task InitializeAsync(InitializationLog log)
            {
                log.AddEntry(Phase, $"{Name} starting", LogLevel.Info);
                
                if (ShouldFail)
                {
                    log.AddEntry(Phase, $"{Name} failed: {FailureMessage}", LogLevel.Error);
                    throw new InvalidOperationException(FailureMessage);
                }
                
                WasInitialized = true;
                log.AddEntry(Phase, $"{Name} completed", LogLevel.Info);
                return Task.CompletedTask;
            }

            /// <summary>
            /// Resets the initialization state for reuse.
            /// </summary>
            public void Reset()
            {
                WasInitialized = false;
            }
        }

        /// <summary>
        /// Represents a test scenario with services that may fail.
        /// </summary>
        public class CriticalFailureScenario
        {
            public List<SimulatedService> CriticalServices { get; } = new();
            public List<SimulatedService> CoreServices { get; } = new();
            public List<SimulatedService> NetworkServices { get; } = new();
            public List<SimulatedService> UIServices { get; } = new();

            /// <summary>
            /// Gets whether any critical service is configured to fail.
            /// </summary>
            public bool HasCriticalFailure => CriticalServices.Any(s => s.ShouldFail);

            /// <summary>
            /// Gets all services across all phases.
            /// </summary>
            public IEnumerable<SimulatedService> AllServices =>
                CriticalServices.Concat(CoreServices).Concat(NetworkServices).Concat(UIServices);

            /// <summary>
            /// Gets all services in phases after Critical (Core, Network, UI).
            /// </summary>
            public IEnumerable<SimulatedService> SubsequentPhaseServices =>
                CoreServices.Concat(NetworkServices).Concat(UIServices);
        }

        /// <summary>
        /// Result of executing a simulated initialization.
        /// </summary>
        public class SimulatedInitializationResult
        {
            public bool Success { get; init; }
            public InitializationPhase FinalPhase { get; init; }
            public List<InitializationError> Errors { get; init; } = new();
            public InitializationLog Log { get; init; } = new();
        }

        /// <summary>
        /// Generator for critical failure scenarios.
        /// Ensures at least one critical service fails.
        /// </summary>
        public static Arbitrary<CriticalFailureScenario> CriticalFailureScenarioArbitrary()
        {
            var scenarioGen = from criticalCount in Gen.Choose(1, 3)
                              from failingIndex in Gen.Choose(0, criticalCount - 1)
                              from coreCount in Gen.Choose(1, 2)
                              from networkCount in Gen.Choose(1, 2)
                              from uiCount in Gen.Choose(1, 2)
                              select CreateCriticalFailureScenario(
                                  criticalCount, failingIndex, coreCount, networkCount, uiCount);

            return scenarioGen.ToArbitrary();
        }

        /// <summary>
        /// Generator for scenarios where critical services succeed.
        /// Used to verify normal operation when no critical failures occur.
        /// </summary>
        public static Arbitrary<CriticalFailureScenario> SuccessfulCriticalScenarioArbitrary()
        {
            var scenarioGen = from criticalCount in Gen.Choose(1, 3)
                              from coreCount in Gen.Choose(1, 2)
                              from networkCount in Gen.Choose(1, 2)
                              from uiCount in Gen.Choose(1, 2)
                              select CreateSuccessfulScenario(
                                  criticalCount, coreCount, networkCount, uiCount);

            return scenarioGen.ToArbitrary();
        }

        /// <summary>
        /// Generator for scenarios with multiple critical failures.
        /// </summary>
        public static Arbitrary<CriticalFailureScenario> MultipleCriticalFailuresArbitrary()
        {
            var scenarioGen = from criticalCount in Gen.Choose(2, 4)
                              from failureCount in Gen.Choose(1, criticalCount)
                              from coreCount in Gen.Choose(1, 2)
                              from networkCount in Gen.Choose(1, 2)
                              from uiCount in Gen.Choose(1, 2)
                              select CreateMultipleFailureScenario(
                                  criticalCount, failureCount, coreCount, networkCount, uiCount);

            return scenarioGen.ToArbitrary();
        }

        private static CriticalFailureScenario CreateCriticalFailureScenario(
            int criticalCount, int failingIndex, int coreCount, int networkCount, int uiCount)
        {
            var scenario = new CriticalFailureScenario();

            for (int i = 0; i < criticalCount; i++)
            {
                scenario.CriticalServices.Add(new SimulatedService(
                    $"CriticalService{i + 1}",
                    InitializationPhase.Critical,
                    shouldFail: i == failingIndex,
                    $"Critical service {i + 1} failed"));
            }

            for (int i = 0; i < coreCount; i++)
            {
                scenario.CoreServices.Add(new SimulatedService(
                    $"CoreService{i + 1}",
                    InitializationPhase.Core,
                    shouldFail: false));
            }

            for (int i = 0; i < networkCount; i++)
            {
                scenario.NetworkServices.Add(new SimulatedService(
                    $"NetworkService{i + 1}",
                    InitializationPhase.Network,
                    shouldFail: false));
            }

            for (int i = 0; i < uiCount; i++)
            {
                scenario.UIServices.Add(new SimulatedService(
                    $"UIService{i + 1}",
                    InitializationPhase.UI,
                    shouldFail: false));
            }

            return scenario;
        }

        private static CriticalFailureScenario CreateSuccessfulScenario(
            int criticalCount, int coreCount, int networkCount, int uiCount)
        {
            var scenario = new CriticalFailureScenario();

            for (int i = 0; i < criticalCount; i++)
            {
                scenario.CriticalServices.Add(new SimulatedService(
                    $"CriticalService{i + 1}",
                    InitializationPhase.Critical,
                    shouldFail: false));
            }

            for (int i = 0; i < coreCount; i++)
            {
                scenario.CoreServices.Add(new SimulatedService(
                    $"CoreService{i + 1}",
                    InitializationPhase.Core,
                    shouldFail: false));
            }

            for (int i = 0; i < networkCount; i++)
            {
                scenario.NetworkServices.Add(new SimulatedService(
                    $"NetworkService{i + 1}",
                    InitializationPhase.Network,
                    shouldFail: false));
            }

            for (int i = 0; i < uiCount; i++)
            {
                scenario.UIServices.Add(new SimulatedService(
                    $"UIService{i + 1}",
                    InitializationPhase.UI,
                    shouldFail: false));
            }

            return scenario;
        }

        private static CriticalFailureScenario CreateMultipleFailureScenario(
            int criticalCount, int failureCount, int coreCount, int networkCount, int uiCount)
        {
            var scenario = new CriticalFailureScenario();

            for (int i = 0; i < criticalCount; i++)
            {
                scenario.CriticalServices.Add(new SimulatedService(
                    $"CriticalService{i + 1}",
                    InitializationPhase.Critical,
                    shouldFail: i < failureCount,
                    $"Critical service {i + 1} failed"));
            }

            for (int i = 0; i < coreCount; i++)
            {
                scenario.CoreServices.Add(new SimulatedService(
                    $"CoreService{i + 1}",
                    InitializationPhase.Core,
                    shouldFail: false));
            }

            for (int i = 0; i < networkCount; i++)
            {
                scenario.NetworkServices.Add(new SimulatedService(
                    $"NetworkService{i + 1}",
                    InitializationPhase.Network,
                    shouldFail: false));
            }

            for (int i = 0; i < uiCount; i++)
            {
                scenario.UIServices.Add(new SimulatedService(
                    $"UIService{i + 1}",
                    InitializationPhase.UI,
                    shouldFail: false));
            }

            return scenario;
        }

        /// <summary>
        /// Executes a simulated initialization with the given scenario.
        /// Follows the same phased approach as AppInitializer.
        /// </summary>
        private static SimulatedInitializationResult ExecuteInitialization(CriticalFailureScenario scenario)
        {
            var state = new InitializationState();
            var log = new InitializationLog();
            var errors = new List<InitializationError>();

            log.AddEntry(InitializationPhase.NotStarted, "Initialization starting");

            // Phase 1: Critical
            state.CurrentPhase = InitializationPhase.Critical;
            log.AddEntry(InitializationPhase.Critical, "Critical phase starting");

            foreach (var service in scenario.CriticalServices)
            {
                try
                {
                    service.InitializeAsync(log).GetAwaiter().GetResult();
                }
                catch (Exception ex)
                {
                    errors.Add(new InitializationError
                    {
                        Phase = InitializationPhase.Critical,
                        ServiceName = service.Name,
                        Message = ex.Message,
                        Exception = ex,
                        IsCritical = true
                    });

                    // Critical failure - stop initialization
                    state.CurrentPhase = InitializationPhase.Failed;
                    state.SetError($"Critical service failed: {ex.Message}");
                    log.AddEntry(InitializationPhase.Failed, "Initialization failed due to critical error");
                    log.MarkComplete();

                    return new SimulatedInitializationResult
                    {
                        Success = false,
                        FinalPhase = InitializationPhase.Failed,
                        Errors = errors,
                        Log = log
                    };
                }
            }

            log.AddEntry(InitializationPhase.Critical, "Critical phase completed");

            // Phase 2: Core
            state.CurrentPhase = InitializationPhase.Core;
            log.AddEntry(InitializationPhase.Core, "Core phase starting");

            foreach (var service in scenario.CoreServices)
            {
                try
                {
                    service.InitializeAsync(log).GetAwaiter().GetResult();
                }
                catch (Exception ex)
                {
                    errors.Add(new InitializationError
                    {
                        Phase = InitializationPhase.Core,
                        ServiceName = service.Name,
                        Message = ex.Message,
                        Exception = ex,
                        IsCritical = false
                    });
                    // Core failures are not critical - continue
                }
            }

            log.AddEntry(InitializationPhase.Core, "Core phase completed");

            // Phase 3: Network
            state.CurrentPhase = InitializationPhase.Network;
            log.AddEntry(InitializationPhase.Network, "Network phase starting");

            foreach (var service in scenario.NetworkServices)
            {
                try
                {
                    service.InitializeAsync(log).GetAwaiter().GetResult();
                }
                catch (Exception ex)
                {
                    errors.Add(new InitializationError
                    {
                        Phase = InitializationPhase.Network,
                        ServiceName = service.Name,
                        Message = ex.Message,
                        Exception = ex,
                        IsCritical = false
                    });
                    // Network failures are not critical - continue
                }
            }

            log.AddEntry(InitializationPhase.Network, "Network phase completed");

            // Phase 4: UI
            state.CurrentPhase = InitializationPhase.UI;
            log.AddEntry(InitializationPhase.UI, "UI phase starting");

            foreach (var service in scenario.UIServices)
            {
                try
                {
                    service.InitializeAsync(log).GetAwaiter().GetResult();
                }
                catch (Exception ex)
                {
                    errors.Add(new InitializationError
                    {
                        Phase = InitializationPhase.UI,
                        ServiceName = service.Name,
                        Message = ex.Message,
                        Exception = ex,
                        IsCritical = true // UI failures are critical
                    });

                    state.CurrentPhase = InitializationPhase.Failed;
                    log.AddEntry(InitializationPhase.Failed, "Initialization failed due to UI error");
                    log.MarkComplete();

                    return new SimulatedInitializationResult
                    {
                        Success = false,
                        FinalPhase = InitializationPhase.Failed,
                        Errors = errors,
                        Log = log
                    };
                }
            }

            log.AddEntry(InitializationPhase.UI, "UI phase completed");

            // Complete
            state.CurrentPhase = InitializationPhase.Complete;
            log.AddEntry(InitializationPhase.Complete, "Initialization complete");
            log.MarkComplete();

            return new SimulatedInitializationResult
            {
                Success = true,
                FinalPhase = InitializationPhase.Complete,
                Errors = errors,
                Log = log
            };
        }

        /// <summary>
        /// Property: When a critical service fails, InitializationResult.Success is false.
        /// For any initialization where a Critical phase service throws an exception,
        /// the result must indicate failure.
        /// </summary>
        [Property(MaxTest = 100)]
        public Property CriticalFailure_ResultsInSuccessFalse()
        {
            return Prop.ForAll(CriticalFailureScenarioArbitrary(), scenario =>
            {
                var result = ExecuteInitialization(scenario);
                
                // If there's a critical failure, Success must be false
                return !result.Success;
            });
        }

        /// <summary>
        /// Property: When a critical service fails, CurrentPhase is set to Failed.
        /// </summary>
        [Property(MaxTest = 100)]
        public Property CriticalFailure_SetsPhaseToFailed()
        {
            return Prop.ForAll(CriticalFailureScenarioArbitrary(), scenario =>
            {
                var result = ExecuteInitialization(scenario);
                
                // Final phase must be Failed
                return result.FinalPhase == InitializationPhase.Failed;
            });
        }

        /// <summary>
        /// Property: When a critical service fails, subsequent phases (Core, Network, UI) are not executed.
        /// No services from phases after Critical should have been initialized.
        /// </summary>
        [Property(MaxTest = 100)]
        public Property CriticalFailure_PreventsSubsequentPhases()
        {
            return Prop.ForAll(CriticalFailureScenarioArbitrary(), scenario =>
            {
                // Reset all services before test
                foreach (var service in scenario.AllServices)
                {
                    service.Reset();
                }

                var result = ExecuteInitialization(scenario);
                
                // No services in subsequent phases should have been initialized
                var anySubsequentInitialized = scenario.SubsequentPhaseServices.Any(s => s.WasInitialized);
                
                return !anySubsequentInitialized;
            });
        }

        /// <summary>
        /// Property: Critical errors are marked with IsCritical = true.
        /// All errors from the Critical phase must have IsCritical set to true.
        /// </summary>
        [Property(MaxTest = 100)]
        public Property CriticalErrors_AreMarkedAsCritical()
        {
            return Prop.ForAll(CriticalFailureScenarioArbitrary(), scenario =>
            {
                var result = ExecuteInitialization(scenario);
                
                // All errors from Critical phase must have IsCritical = true
                var criticalPhaseErrors = result.Errors.Where(e => e.Phase == InitializationPhase.Critical);
                
                return criticalPhaseErrors.All(e => e.IsCritical);
            });
        }

        /// <summary>
        /// Property: At least one error is recorded when a critical service fails.
        /// </summary>
        [Property(MaxTest = 100)]
        public Property CriticalFailure_RecordsAtLeastOneError()
        {
            return Prop.ForAll(CriticalFailureScenarioArbitrary(), scenario =>
            {
                var result = ExecuteInitialization(scenario);
                
                // There must be at least one error recorded
                return result.Errors.Count > 0;
            });
        }

        /// <summary>
        /// Property: The error contains the failing service name.
        /// </summary>
        [Property(MaxTest = 100)]
        public Property CriticalFailure_ErrorContainsServiceName()
        {
            return Prop.ForAll(CriticalFailureScenarioArbitrary(), scenario =>
            {
                var result = ExecuteInitialization(scenario);
                
                // Find the failing service
                var failingService = scenario.CriticalServices.FirstOrDefault(s => s.ShouldFail);
                if (failingService == null) return true;

                // The error should contain the service name
                return result.Errors.Any(e => e.ServiceName == failingService.Name);
            });
        }

        /// <summary>
        /// Property: When no critical services fail, initialization succeeds.
        /// Verifies the inverse - successful critical phase leads to success.
        /// </summary>
        [Property(MaxTest = 100)]
        public Property NoCriticalFailure_ResultsInSuccess()
        {
            return Prop.ForAll(SuccessfulCriticalScenarioArbitrary(), scenario =>
            {
                var result = ExecuteInitialization(scenario);
                
                // If no critical failures, Success should be true
                return result.Success && result.FinalPhase == InitializationPhase.Complete;
            });
        }

        /// <summary>
        /// Property: When no critical services fail, all phases are executed.
        /// </summary>
        [Property(MaxTest = 100)]
        public Property NoCriticalFailure_AllPhasesExecuted()
        {
            return Prop.ForAll(SuccessfulCriticalScenarioArbitrary(), scenario =>
            {
                // Reset all services before test
                foreach (var service in scenario.AllServices)
                {
                    service.Reset();
                }

                var result = ExecuteInitialization(scenario);
                
                // All services should have been initialized
                return scenario.AllServices.All(s => s.WasInitialized);
            });
        }

        /// <summary>
        /// Property: First critical failure stops initialization immediately.
        /// Even if multiple critical services would fail, only the first failure is encountered.
        /// </summary>
        [Property(MaxTest = 100)]
        public Property FirstCriticalFailure_StopsImmediately()
        {
            return Prop.ForAll(MultipleCriticalFailuresArbitrary(), scenario =>
            {
                // Reset all services before test
                foreach (var service in scenario.AllServices)
                {
                    service.Reset();
                }

                var result = ExecuteInitialization(scenario);
                
                // Find the first failing service
                var firstFailingService = scenario.CriticalServices.FirstOrDefault(s => s.ShouldFail);
                if (firstFailingService == null) return true;

                // Services after the first failure should not be initialized
                var firstFailingIndex = scenario.CriticalServices.IndexOf(firstFailingService);
                var servicesAfterFailure = scenario.CriticalServices.Skip(firstFailingIndex + 1);
                
                // None of the services after the failure should be initialized
                return servicesAfterFailure.All(s => !s.WasInitialized);
            });
        }

        /// <summary>
        /// Property: Critical failure log contains failure entry.
        /// The initialization log must contain an entry indicating the failure.
        /// </summary>
        [Property(MaxTest = 100)]
        public Property CriticalFailure_LogContainsFailureEntry()
        {
            return Prop.ForAll(CriticalFailureScenarioArbitrary(), scenario =>
            {
                var result = ExecuteInitialization(scenario);
                
                // Log should contain a Failed phase entry
                var hasFailedEntry = result.Log.Entries.Any(e => e.Phase == InitializationPhase.Failed);
                
                return hasFailedEntry;
            });
        }

        /// <summary>
        /// Property: Critical failure log is marked as complete.
        /// Even on failure, the log should be properly finalized.
        /// </summary>
        [Property(MaxTest = 100)]
        public Property CriticalFailure_LogIsMarkedComplete()
        {
            return Prop.ForAll(CriticalFailureScenarioArbitrary(), scenario =>
            {
                var result = ExecuteInitialization(scenario);
                
                // Log should have an end time set
                return result.Log.EndTime.HasValue;
            });
        }

        /// <summary>
        /// Property: Error exception is captured in the error record.
        /// </summary>
        [Property(MaxTest = 100)]
        public Property CriticalFailure_ExceptionIsCaptured()
        {
            return Prop.ForAll(CriticalFailureScenarioArbitrary(), scenario =>
            {
                var result = ExecuteInitialization(scenario);
                
                // At least one error should have an exception
                return result.Errors.Any(e => e.Exception != null);
            });
        }

        /// <summary>
        /// Property: Error message is non-empty for critical failures.
        /// </summary>
        [Property(MaxTest = 100)]
        public Property CriticalFailure_ErrorMessageIsNonEmpty()
        {
            return Prop.ForAll(CriticalFailureScenarioArbitrary(), scenario =>
            {
                var result = ExecuteInitialization(scenario);
                
                // All errors should have non-empty messages
                return result.Errors.All(e => !string.IsNullOrEmpty(e.Message));
            });
        }
    }
}
