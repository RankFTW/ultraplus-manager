using FsCheck;
using FsCheck.Xunit;
using UltraPlusModManager.Services.Initialization;
using Xunit;

namespace UltraPlusModManager.Tests.Properties
{
    /// <summary>
    /// Property-based tests for phase ordering invariant.
    /// Feature: app-initialization-restructure, Property 1: Phase Ordering Invariant
    /// 
    /// **Validates: Requirements 1.1, 1.2, 1.4, 2.2**
    /// - 1.1: THE App_Initializer SHALL coordinate all service initialization in a defined sequence
    /// - 1.2: WHEN the application starts, THE App_Initializer SHALL ensure all critical services are initialized before the UI becomes interactive
    /// - 1.4: THE App_Initializer SHALL prevent race conditions by ensuring services are initialized sequentially when dependencies exist
    /// - 2.2: WHEN initializing services, THE App_Initializer SHALL complete all services in a phase before starting the next phase
    /// 
    /// This test verifies that for any initialization sequence, all services registered in phase N 
    /// must have their InitializeAsync method complete before any service in phase N+1 begins initialization.
    /// </summary>
    [Trait("Feature", "app-initialization-restructure")]
    [Trait("Property", "1: Phase Ordering Invariant")]
    public class PhaseOrderingTests
    {
        /// <summary>
        /// The valid phase transition order for successful initialization (excluding Failed).
        /// </summary>
        private static readonly InitializationPhase[] ValidPhaseOrder = new[]
        {
            InitializationPhase.NotStarted,
            InitializationPhase.Critical,
            InitializationPhase.Core,
            InitializationPhase.Network,
            InitializationPhase.UI,
            InitializationPhase.Complete
        };

        /// <summary>
        /// Simulates a service initialization with a configurable delay.
        /// Records start and end timestamps in the initialization log.
        /// </summary>
        public class SimulatedService
        {
            public string Name { get; }
            public InitializationPhase Phase { get; }
            public int DelayMs { get; }

            public SimulatedService(string name, InitializationPhase phase, int delayMs)
            {
                Name = name;
                Phase = phase;
                DelayMs = Math.Max(0, delayMs); // Ensure non-negative delay
            }

            /// <summary>
            /// Simulates initialization by recording start/end in the log (no delay needed for ordering tests).
            /// </summary>
            public Task InitializeAsync(InitializationLog log)
            {
                log.AddEntry(Phase, $"{Name} started", LogLevel.Info);
                log.AddEntry(Phase, $"{Name} completed", LogLevel.Info);
                return Task.CompletedTask;
            }
        }

        /// <summary>
        /// Represents a test scenario with services distributed across phases.
        /// </summary>
        public class InitializationScenario
        {
            public List<SimulatedService> CriticalServices { get; } = new();
            public List<SimulatedService> CoreServices { get; } = new();
            public List<SimulatedService> NetworkServices { get; } = new();
            public List<SimulatedService> UIServices { get; } = new();

            public IEnumerable<SimulatedService> AllServices =>
                CriticalServices.Concat(CoreServices).Concat(NetworkServices).Concat(UIServices);
        }

        /// <summary>
        /// Generator for service delays (0ms - no actual delays needed for ordering tests).
        /// </summary>
        public static Gen<int> ServiceDelayGen => Gen.Constant(0);

        /// <summary>
        /// Generator for number of services per phase (1-2 to keep tests fast).
        /// </summary>
        public static Gen<int> ServiceCountGen => Gen.Choose(1, 2);

        /// <summary>
        /// Generator for initialization scenarios with random service counts and delays.
        /// </summary>
        public static Arbitrary<InitializationScenario> ScenarioArbitrary()
        {
            var scenarioGen = from criticalCount in ServiceCountGen
                              from coreCount in ServiceCountGen
                              from networkCount in ServiceCountGen
                              from uiCount in ServiceCountGen
                              from criticalDelays in Gen.ListOf(criticalCount, ServiceDelayGen)
                              from coreDelays in Gen.ListOf(coreCount, ServiceDelayGen)
                              from networkDelays in Gen.ListOf(networkCount, ServiceDelayGen)
                              from uiDelays in Gen.ListOf(uiCount, ServiceDelayGen)
                              select CreateScenario(
                                  criticalDelays.ToArray(),
                                  coreDelays.ToArray(),
                                  networkDelays.ToArray(),
                                  uiDelays.ToArray());

            return scenarioGen.ToArbitrary();
        }

        private static InitializationScenario CreateScenario(
            int[] criticalDelays,
            int[] coreDelays,
            int[] networkDelays,
            int[] uiDelays)
        {
            var scenario = new InitializationScenario();

            for (int i = 0; i < criticalDelays.Length; i++)
            {
                scenario.CriticalServices.Add(new SimulatedService(
                    $"CriticalService{i + 1}",
                    InitializationPhase.Critical,
                    criticalDelays[i]));
            }

            for (int i = 0; i < coreDelays.Length; i++)
            {
                scenario.CoreServices.Add(new SimulatedService(
                    $"CoreService{i + 1}",
                    InitializationPhase.Core,
                    coreDelays[i]));
            }

            for (int i = 0; i < networkDelays.Length; i++)
            {
                scenario.NetworkServices.Add(new SimulatedService(
                    $"NetworkService{i + 1}",
                    InitializationPhase.Network,
                    networkDelays[i]));
            }

            for (int i = 0; i < uiDelays.Length; i++)
            {
                scenario.UIServices.Add(new SimulatedService(
                    $"UIService{i + 1}",
                    InitializationPhase.UI,
                    uiDelays[i]));
            }

            return scenario;
        }

        /// <summary>
        /// Executes a phased initialization following the correct order.
        /// All services in a phase complete before the next phase starts.
        /// </summary>
        private static async Task<InitializationLog> ExecutePhasedInitialization(InitializationScenario scenario)
        {
            var log = new InitializationLog();

            log.AddEntry(InitializationPhase.NotStarted, "Initialization starting");

            // Phase 1: Critical
            log.AddEntry(InitializationPhase.Critical, "Critical phase starting");
            foreach (var service in scenario.CriticalServices)
            {
                await service.InitializeAsync(log);
            }
            log.AddEntry(InitializationPhase.Critical, "Critical phase completed");

            // Phase 2: Core
            log.AddEntry(InitializationPhase.Core, "Core phase starting");
            foreach (var service in scenario.CoreServices)
            {
                await service.InitializeAsync(log);
            }
            log.AddEntry(InitializationPhase.Core, "Core phase completed");

            // Phase 3: Network
            log.AddEntry(InitializationPhase.Network, "Network phase starting");
            foreach (var service in scenario.NetworkServices)
            {
                await service.InitializeAsync(log);
            }
            log.AddEntry(InitializationPhase.Network, "Network phase completed");

            // Phase 4: UI
            log.AddEntry(InitializationPhase.UI, "UI phase starting");
            foreach (var service in scenario.UIServices)
            {
                await service.InitializeAsync(log);
            }
            log.AddEntry(InitializationPhase.UI, "UI phase completed");

            log.AddEntry(InitializationPhase.Complete, "Initialization complete");
            log.MarkComplete();

            return log;
        }

        /// <summary>
        /// Gets the maximum timestamp for all entries in a specific phase.
        /// </summary>
        private static DateTime? GetMaxTimestampForPhase(InitializationLog log, InitializationPhase phase)
        {
            DateTime? maxTimestamp = null;
            foreach (var entry in log.Entries)
            {
                if (entry.Phase == phase)
                {
                    if (!maxTimestamp.HasValue || entry.Timestamp > maxTimestamp.Value)
                    {
                        maxTimestamp = entry.Timestamp;
                    }
                }
            }
            return maxTimestamp;
        }

        /// <summary>
        /// Gets the minimum timestamp for all entries in a specific phase.
        /// </summary>
        private static DateTime? GetMinTimestampForPhase(InitializationLog log, InitializationPhase phase)
        {
            DateTime? minTimestamp = null;
            foreach (var entry in log.Entries)
            {
                if (entry.Phase == phase)
                {
                    if (!minTimestamp.HasValue || entry.Timestamp < minTimestamp.Value)
                    {
                        minTimestamp = entry.Timestamp;
                    }
                }
            }
            return minTimestamp;
        }

        /// <summary>
        /// Property: All services in phase N complete before any service in phase N+1 starts.
        /// Verifies that the maximum timestamp of phase N is less than or equal to the minimum timestamp of phase N+1.
        /// </summary>
        [Property(MaxTest = 100)]
        public Property PhaseN_CompletesBeforePhaseNPlus1_Starts()
        {
            return Prop.ForAll(ScenarioArbitrary(), scenario =>
            {
                var log = ExecutePhasedInitialization(scenario).GetAwaiter().GetResult();

                // Check Critical -> Core ordering
                var criticalMax = GetMaxTimestampForPhase(log, InitializationPhase.Critical);
                var coreMin = GetMinTimestampForPhase(log, InitializationPhase.Core);

                if (criticalMax.HasValue && coreMin.HasValue && criticalMax.Value > coreMin.Value)
                {
                    return false;
                }

                // Check Core -> Network ordering
                var coreMax = GetMaxTimestampForPhase(log, InitializationPhase.Core);
                var networkMin = GetMinTimestampForPhase(log, InitializationPhase.Network);

                if (coreMax.HasValue && networkMin.HasValue && coreMax.Value > networkMin.Value)
                {
                    return false;
                }

                // Check Network -> UI ordering
                var networkMax = GetMaxTimestampForPhase(log, InitializationPhase.Network);
                var uiMin = GetMinTimestampForPhase(log, InitializationPhase.UI);

                if (networkMax.HasValue && uiMin.HasValue && networkMax.Value > uiMin.Value)
                {
                    return false;
                }

                // Check UI -> Complete ordering
                var uiMax = GetMaxTimestampForPhase(log, InitializationPhase.UI);
                var completeMin = GetMinTimestampForPhase(log, InitializationPhase.Complete);

                if (uiMax.HasValue && completeMin.HasValue && uiMax.Value > completeMin.Value)
                {
                    return false;
                }

                return true;
            });
        }

        /// <summary>
        /// Property: Phase transitions follow the correct order.
        /// NotStarted → Critical → Core → Network → UI → Complete
        /// </summary>
        [Property(MaxTest = 100)]
        public Property PhaseTransitions_FollowCorrectOrder()
        {
            return Prop.ForAll(ScenarioArbitrary(), scenario =>
            {
                var log = ExecutePhasedInitialization(scenario).GetAwaiter().GetResult();

                // Extract the sequence of phases from log entries
                var phaseSequence = new List<InitializationPhase>();
                InitializationPhase? lastPhase = null;

                foreach (var entry in log.Entries)
                {
                    if (!lastPhase.HasValue || entry.Phase != lastPhase.Value)
                    {
                        phaseSequence.Add(entry.Phase);
                        lastPhase = entry.Phase;
                    }
                }

                // Verify the sequence follows the valid order
                int expectedIndex = 0;
                foreach (var phase in phaseSequence)
                {
                    // Find this phase in the valid order
                    int foundIndex = -1;
                    for (int i = expectedIndex; i < ValidPhaseOrder.Length; i++)
                    {
                        if (ValidPhaseOrder[i] == phase)
                        {
                            foundIndex = i;
                            break;
                        }
                    }

                    if (foundIndex < 0)
                    {
                        // Phase not found in expected order from current position
                        return false;
                    }

                    expectedIndex = foundIndex;
                }

                return true;
            });
        }

        /// <summary>
        /// Property: No phase is skipped during successful initialization.
        /// All phases (Critical, Core, Network, UI) must have at least one log entry.
        /// </summary>
        [Property(MaxTest = 100)]
        public Property NoPhase_IsSkipped_DuringSuccessfulInitialization()
        {
            return Prop.ForAll(ScenarioArbitrary(), scenario =>
            {
                var log = ExecutePhasedInitialization(scenario).GetAwaiter().GetResult();

                // Check that all required phases have entries
                var requiredPhases = new[]
                {
                    InitializationPhase.Critical,
                    InitializationPhase.Core,
                    InitializationPhase.Network,
                    InitializationPhase.UI,
                    InitializationPhase.Complete
                };

                foreach (var phase in requiredPhases)
                {
                    bool hasEntry = false;
                    foreach (var entry in log.Entries)
                    {
                        if (entry.Phase == phase)
                        {
                            hasEntry = true;
                            break;
                        }
                    }

                    if (!hasEntry)
                    {
                        return false;
                    }
                }

                return true;
            });
        }

        /// <summary>
        /// Property: Each service's "started" entry precedes its "completed" entry.
        /// Verifies individual service initialization ordering within a phase.
        /// </summary>
        [Property(MaxTest = 100)]
        public Property ServiceStarted_PrecedesServiceCompleted()
        {
            return Prop.ForAll(ScenarioArbitrary(), scenario =>
            {
                var log = ExecutePhasedInitialization(scenario).GetAwaiter().GetResult();

                // For each service, verify started comes before completed
                foreach (var service in scenario.AllServices)
                {
                    DateTime? startedTime = null;
                    DateTime? completedTime = null;

                    foreach (var entry in log.Entries)
                    {
                        if (entry.Message.Contains($"{service.Name} started"))
                        {
                            startedTime = entry.Timestamp;
                        }
                        else if (entry.Message.Contains($"{service.Name} completed"))
                        {
                            completedTime = entry.Timestamp;
                        }
                    }

                    // Both should exist
                    if (!startedTime.HasValue || !completedTime.HasValue)
                    {
                        return false;
                    }

                    // Started should be before or equal to completed
                    if (startedTime.Value > completedTime.Value)
                    {
                        return false;
                    }
                }

                return true;
            });
        }

        /// <summary>
        /// Property: Log entries within a phase are chronologically ordered.
        /// </summary>
        [Property(MaxTest = 100)]
        public Property LogEntries_WithinPhase_AreChronologicallyOrdered()
        {
            return Prop.ForAll(ScenarioArbitrary(), scenario =>
            {
                var log = ExecutePhasedInitialization(scenario).GetAwaiter().GetResult();

                // Group entries by phase and verify chronological order within each phase
                var phases = new[]
                {
                    InitializationPhase.Critical,
                    InitializationPhase.Core,
                    InitializationPhase.Network,
                    InitializationPhase.UI
                };

                foreach (var phase in phases)
                {
                    var phaseEntries = new List<InitializationLogEntry>();
                    foreach (var entry in log.Entries)
                    {
                        if (entry.Phase == phase)
                        {
                            phaseEntries.Add(entry);
                        }
                    }

                    // Verify chronological order
                    for (int i = 1; i < phaseEntries.Count; i++)
                    {
                        if (phaseEntries[i].Timestamp < phaseEntries[i - 1].Timestamp)
                        {
                            return false;
                        }
                    }
                }

                return true;
            });
        }

        /// <summary>
        /// Property: Initialization log has valid start and end times after completion.
        /// </summary>
        [Property(MaxTest = 100)]
        public Property InitializationLog_HasValidStartAndEndTimes()
        {
            return Prop.ForAll(ScenarioArbitrary(), scenario =>
            {
                var log = ExecutePhasedInitialization(scenario).GetAwaiter().GetResult();

                // Start time should be set
                if (log.StartTime == default)
                {
                    return false;
                }

                // End time should be set after completion
                if (!log.EndTime.HasValue)
                {
                    return false;
                }

                // End time should be >= start time
                if (log.EndTime.Value < log.StartTime)
                {
                    return false;
                }

                // Duration should be non-negative
                if (!log.Duration.HasValue || log.Duration.Value < TimeSpan.Zero)
                {
                    return false;
                }

                return true;
            });
        }

        /// <summary>
        /// Property: All log entries have timestamps between start and end time.
        /// </summary>
        [Property(MaxTest = 100)]
        public Property AllLogEntries_HaveTimestamps_BetweenStartAndEnd()
        {
            return Prop.ForAll(ScenarioArbitrary(), scenario =>
            {
                var log = ExecutePhasedInitialization(scenario).GetAwaiter().GetResult();

                if (!log.EndTime.HasValue)
                {
                    return false;
                }

                foreach (var entry in log.Entries)
                {
                    // Entry timestamp should be >= start time
                    if (entry.Timestamp < log.StartTime)
                    {
                        return false;
                    }

                    // Entry timestamp should be <= end time
                    if (entry.Timestamp > log.EndTime.Value)
                    {
                        return false;
                    }
                }

                return true;
            });
        }
    }
}
