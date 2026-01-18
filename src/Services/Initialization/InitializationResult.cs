using System;
using System.Collections.Generic;

namespace UltraPlusModManager.Services.Initialization
{
    /// <summary>
    /// Represents the result of the application initialization process.
    /// Contains success status, offline mode indicator, errors, and timing information.
    /// </summary>
    public class InitializationResult
    {
        /// <summary>
        /// Indicates whether initialization completed successfully.
        /// False if any critical errors occurred.
        /// </summary>
        public bool Success { get; init; }

        /// <summary>
        /// Indicates whether the application is running in offline mode
        /// due to network failures during initialization.
        /// </summary>
        public bool IsOfflineMode { get; init; }

        /// <summary>
        /// Collection of errors that occurred during initialization.
        /// May contain non-critical errors even when Success is true.
        /// </summary>
        public List<InitializationError> Errors { get; init; } = new();

        /// <summary>
        /// The total duration of the initialization process.
        /// </summary>
        public TimeSpan Duration { get; init; }
    }
}
