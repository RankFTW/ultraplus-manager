namespace UltraPlusModManager.Services.Initialization
{
    /// <summary>
    /// Represents the discrete phases of application initialization.
    /// Phases must be executed in order, with each phase completing before the next begins.
    /// </summary>
    public enum InitializationPhase
    {
        /// <summary>
        /// Initialization has not yet started.
        /// </summary>
        NotStarted,

        /// <summary>
        /// Critical phase: PathService and DataPersistenceService initialization.
        /// Failure in this phase prevents application startup.
        /// </summary>
        Critical,

        /// <summary>
        /// Core phase: GameDataService and GameDatabase initialization.
        /// </summary>
        Core,

        /// <summary>
        /// Network phase: UpdateService, ThumbnailSyncService, and manifest downloads.
        /// Failures in this phase trigger graceful degradation to offline mode.
        /// </summary>
        Network,

        /// <summary>
        /// UI phase: MainViewModel creation and UI binding.
        /// </summary>
        UI,

        /// <summary>
        /// Initialization completed successfully.
        /// </summary>
        Complete,

        /// <summary>
        /// Initialization failed due to a critical error.
        /// </summary>
        Failed
    }
}
