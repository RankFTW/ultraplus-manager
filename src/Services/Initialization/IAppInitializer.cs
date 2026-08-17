using System.Threading;
using System.Threading.Tasks;

namespace UltraPlusModManager.Services.Initialization
{
    /// <summary>
    /// Interface for the centralized application initialization orchestrator.
    /// Coordinates all service initialization in a defined sequence with proper
    /// error handling, loading state management, and graceful degradation.
    /// </summary>
    /// <remarks>
    /// The AppInitializer ensures:
    /// - All critical services are initialized before the UI becomes interactive
    /// - Services are initialized sequentially when dependencies exist
    /// - Race conditions are prevented through phased initialization
    /// - First-time users receive appropriate onboarding experience
    /// </remarks>
    public interface IAppInitializer
    {
        /// <summary>
        /// Gets the current initialization state for UI binding.
        /// Provides observable properties for progress, status, and error information.
        /// </summary>
        InitializationState State { get; }

        /// <summary>
        /// Gets whether initialization has completed successfully.
        /// UI components should check this property before accessing service data.
        /// </summary>
        /// <remarks>
        /// Returns true only when all phases have completed successfully.
        /// Returns false if initialization is in progress, not started, or failed.
        /// </remarks>
        bool IsInitialized { get; }

        /// <summary>
        /// Gets whether this is a first-time user launch.
        /// Determined by checking for existence of the preferences file.
        /// </summary>
        /// <remarks>
        /// When true, the initializer will download required data before showing the main UI.
        /// After successful first-time initialization, subsequent launches will return false.
        /// </remarks>
        bool IsFirstTimeUser { get; }

        /// <summary>
        /// Executes the full initialization sequence through all phases.
        /// </summary>
        /// <param name="cancellationToken">Token to cancel the initialization process.</param>
        /// <returns>
        /// An <see cref="InitializationResult"/> containing success status, 
        /// offline mode indicator, any errors encountered, and timing information.
        /// </returns>
        /// <remarks>
        /// Phases are executed in order: Critical → Core → Network → UI → Complete.
        /// Critical phase failures prevent startup and return Success = false.
        /// Network phase failures trigger graceful degradation to offline mode.
        /// </remarks>
        Task<InitializationResult> InitializeAsync(CancellationToken cancellationToken = default);

        /// <summary>
        /// Retries any operations that failed during the initial initialization.
        /// Typically used to retry network operations when connectivity is restored.
        /// </summary>
        /// <returns>A task representing the retry operation.</returns>
        /// <remarks>
        /// Only retries non-critical operations that were queued for retry.
        /// Does not re-run the full initialization sequence.
        /// </remarks>
        Task RetryFailedOperationsAsync();

        /// <summary>
        /// Resets the initializer state for a fresh initialization attempt.
        /// Clears all cached state and error information.
        /// </summary>
        /// <remarks>
        /// Use this method before calling InitializeAsync again after a failure.
        /// Does not clear application data - use DataPersistenceService.ClearAllData for that.
        /// </remarks>
        void Reset();
    }
}
