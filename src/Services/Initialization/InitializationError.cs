using System;

#nullable enable

namespace UltraPlusModManager.Services.Initialization
{
    /// <summary>
    /// Represents an error that occurred during application initialization.
    /// Contains details about the phase, service, and exception for diagnostics.
    /// </summary>
    public class InitializationError
    {
        /// <summary>
        /// The initialization phase during which the error occurred.
        /// </summary>
        public InitializationPhase Phase { get; init; }

        /// <summary>
        /// The name of the service that failed to initialize.
        /// </summary>
        public string ServiceName { get; init; } = string.Empty;

        /// <summary>
        /// A human-readable message describing the error.
        /// </summary>
        public string Message { get; init; } = string.Empty;

        /// <summary>
        /// The exception that caused the error, if any.
        /// </summary>
        public Exception? Exception { get; init; }

        /// <summary>
        /// Indicates whether this error is critical and should prevent application startup.
        /// Critical errors occur in the Critical phase and prevent further initialization.
        /// </summary>
        public bool IsCritical { get; init; }
    }
}
