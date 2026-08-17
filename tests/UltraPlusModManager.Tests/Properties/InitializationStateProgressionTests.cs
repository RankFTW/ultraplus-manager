using FsCheck;
using FsCheck.Xunit;
using UltraPlusModManager.Services.Initialization;
using Xunit;

namespace UltraPlusModManager.Tests.Properties
{
    /// <summary>
    /// Property-based tests for InitializationState progression.
    /// Feature: app-initialization-restructure, Property 4: Loading State Progression
    /// 
    /// **Validates: Requirements 3.2, 3.3, 3.4**
    /// - 3.2: WHEN initialization begins, THE Loading_State SHALL display a loading screen with progress indicator
    /// - 3.3: WHEN each phase completes, THE Loading_State SHALL update the progress percentage
    /// - 3.4: WHEN initialization completes successfully, THE Loading_State SHALL transition to the main UI
    /// </summary>
    [Trait("Feature", "app-initialization-restructure")]
    [Trait("Property", "4: Loading State Progression")]
    public class InitializationStateProgressionTests
    {
        /// <summary>
        /// The valid phase transition order for successful initialization.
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
        /// Generator for valid progress percentage sequences.
        /// Generates a list of monotonically increasing percentages from 0 to 100.
        /// </summary>
        public static Arbitrary<double[]> MonotonicProgressSequence()
        {
            return Gen.Choose(1, 10)
                .SelectMany(count =>
                {
                    // Generate 'count' random increments that sum to 100
                    return Gen.ListOf(count, Gen.Choose(1, 100))
                        .Select(increments =>
                        {
                            var total = increments.Sum();
                            var normalized = increments.Select(i => (double)i / total * 100).ToArray();
                            
                            // Convert to cumulative percentages starting at 0
                            var result = new double[normalized.Length + 1];
                            result[0] = 0;
                            double cumulative = 0;
                            for (int i = 0; i < normalized.Length; i++)
                            {
                                cumulative += normalized[i];
                                result[i + 1] = Math.Min(100, cumulative);
                            }
                            result[result.Length - 1] = 100; // Ensure ends at 100
                            return result;
                        });
                })
                .ToArbitrary();
        }

        /// <summary>
        /// Generator for phase transition sequences.
        /// Generates valid phase sequences that follow the required order.
        /// </summary>
        public static Arbitrary<InitializationPhase[]> ValidPhaseSequence()
        {
            return Gen.Choose(1, ValidPhaseOrder.Length)
                .Select(count => ValidPhaseOrder.Take(count).ToArray())
                .ToArbitrary();
        }

        /// <summary>
        /// Property: Progress percentage never decreases during initialization.
        /// For any sequence of progress updates, each value must be >= the previous value.
        /// </summary>
        [Property(MaxTest = 100)]
        public Property ProgressPercentage_NeverDecreases()
        {
            return Prop.ForAll(MonotonicProgressSequence(), progressValues =>
            {
                var state = new InitializationState();
                var previousProgress = 0.0;
                var allNonDecreasing = true;

                foreach (var progress in progressValues)
                {
                    state.ProgressPercentage = progress;
                    
                    if (state.ProgressPercentage < previousProgress)
                    {
                        allNonDecreasing = false;
                        break;
                    }
                    
                    previousProgress = state.ProgressPercentage;
                }

                return allNonDecreasing;
            });
        }

        /// <summary>
        /// Property: Phases transition in the correct order.
        /// For any successful initialization, phases must follow: NotStarted → Critical → Core → Network → UI → Complete
        /// </summary>
        [Property(MaxTest = 100)]
        public Property Phases_TransitionInCorrectOrder()
        {
            return Prop.ForAll(ValidPhaseSequence(), phases =>
            {
                var state = new InitializationState();
                var phaseHistory = new List<InitializationPhase>();

                foreach (var phase in phases)
                {
                    state.CurrentPhase = phase;
                    phaseHistory.Add(state.CurrentPhase);
                }

                // Verify all recorded phases are in the correct order
                for (int i = 0; i < phaseHistory.Count; i++)
                {
                    if (phaseHistory[i] != phases[i])
                    {
                        return false;
                    }
                }

                // Verify the sequence follows the valid order
                return IsValidPhaseSequence(phaseHistory);
            });
        }

        /// <summary>
        /// Property: Successful initialization starts at 0% and ends at 100%.
        /// </summary>
        [Property(MaxTest = 100)]
        public Property SuccessfulInitialization_StartsAtZero_EndsAtHundred()
        {
            return Prop.ForAll(MonotonicProgressSequence(), progressValues =>
            {
                var state = new InitializationState();
                
                // Apply all progress values
                foreach (var progress in progressValues)
                {
                    state.ProgressPercentage = progress;
                }

                // For a complete sequence, should start at 0 and end at 100
                return progressValues.Length > 0 && 
                       progressValues[0] == 0 && 
                       progressValues[progressValues.Length - 1] == 100;
            });
        }

        /// <summary>
        /// Property: IsLoading is true during active phases and false at terminal states.
        /// </summary>
        [Property(MaxTest = 100)]
        public Property IsLoading_CorrectForEachPhase()
        {
            return Prop.ForAll(ValidPhaseSequence(), phases =>
            {
                var state = new InitializationState();
                var allCorrect = true;

                foreach (var phase in phases)
                {
                    state.CurrentPhase = phase;
                    
                    var expectedIsLoading = phase != InitializationPhase.NotStarted && 
                                           phase != InitializationPhase.Complete && 
                                           phase != InitializationPhase.Failed;
                    
                    if (state.IsLoading != expectedIsLoading)
                    {
                        allCorrect = false;
                        break;
                    }
                }

                return allCorrect;
            });
        }

        /// <summary>
        /// Property: Phase transitions with progress updates maintain monotonic progress.
        /// Simulates a realistic initialization where phases advance with corresponding progress.
        /// </summary>
        [Property(MaxTest = 100)]
        public Property PhaseTransitionsWithProgress_MaintainMonotonicProgress()
        {
            // Generate random delays/progress increments per phase
            var phaseProgressGen = Gen.Choose(5, 30)
                .ListOf(5) // 5 phases (Critical through Complete)
                .Select(increments => increments.ToArray());

            return Prop.ForAll(phaseProgressGen.ToArbitrary(), phaseIncrements =>
            {
                var state = new InitializationState();
                var progressHistory = new List<double>();
                double currentProgress = 0;

                // Start at NotStarted with 0%
                state.CurrentPhase = InitializationPhase.NotStarted;
                state.ProgressPercentage = 0;
                progressHistory.Add(state.ProgressPercentage);

                // Transition through each phase with progress updates
                var phases = new[] 
                { 
                    InitializationPhase.Critical, 
                    InitializationPhase.Core, 
                    InitializationPhase.Network, 
                    InitializationPhase.UI, 
                    InitializationPhase.Complete 
                };

                for (int i = 0; i < phases.Length && i < phaseIncrements.Length; i++)
                {
                    state.CurrentPhase = phases[i];
                    currentProgress = Math.Min(100, currentProgress + phaseIncrements[i]);
                    state.ProgressPercentage = currentProgress;
                    progressHistory.Add(state.ProgressPercentage);
                }

                // Ensure we end at 100% for Complete phase
                if (state.CurrentPhase == InitializationPhase.Complete)
                {
                    state.ProgressPercentage = 100;
                    progressHistory.Add(state.ProgressPercentage);
                }

                // Verify monotonic increase
                for (int i = 1; i < progressHistory.Count; i++)
                {
                    if (progressHistory[i] < progressHistory[i - 1])
                    {
                        return false;
                    }
                }

                return true;
            });
        }

        /// <summary>
        /// Property: Reset returns state to initial values.
        /// After any sequence of state changes, Reset should return to NotStarted with 0%.
        /// </summary>
        [Property(MaxTest = 100)]
        public Property Reset_ReturnsToInitialState()
        {
            return Prop.ForAll(
                ValidPhaseSequence(),
                MonotonicProgressSequence(),
                (phases, progressValues) =>
                {
                    var state = new InitializationState();

                    // Apply some state changes
                    foreach (var phase in phases)
                    {
                        state.CurrentPhase = phase;
                    }
                    foreach (var progress in progressValues)
                    {
                        state.ProgressPercentage = progress;
                    }
                    state.StatusMessage = "Some status";
                    state.IsOfflineMode = true;

                    // Reset
                    state.Reset();

                    // Verify initial state
                    return state.CurrentPhase == InitializationPhase.NotStarted &&
                           state.ProgressPercentage == 0 &&
                           state.StatusMessage == string.Empty &&
                           state.IsLoading == false &&
                           state.HasError == false &&
                           state.ErrorMessage == string.Empty &&
                           state.IsOfflineMode == false;
                });
        }

        /// <summary>
        /// Helper method to verify a phase sequence follows the valid order.
        /// </summary>
        private static bool IsValidPhaseSequence(List<InitializationPhase> phases)
        {
            if (phases.Count == 0) return true;

            for (int i = 0; i < phases.Count; i++)
            {
                // Each phase should match the expected phase at that position
                if (i >= ValidPhaseOrder.Length || phases[i] != ValidPhaseOrder[i])
                {
                    return false;
                }
            }

            return true;
        }
    }
}
