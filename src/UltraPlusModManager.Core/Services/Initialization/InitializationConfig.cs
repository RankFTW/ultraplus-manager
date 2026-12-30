using System;

namespace UltraPlusModManager.Services.Initialization
{
    /// <summary>
    /// Configuration settings for the application initialization process.
    /// Provides timeout values, retry settings, and offline mode configuration.
    /// </summary>
    public class InitializationConfig
    {
        /// <summary>
        /// Gets the timeout duration for individual network requests during initialization.
        /// Default is 10 seconds as per requirement 4.3.
        /// </summary>
        public TimeSpan NetworkTimeout { get; init; } = TimeSpan.FromSeconds(10);

        /// <summary>
        /// Gets the total timeout duration for the entire initialization process.
        /// If initialization exceeds this duration, a timeout warning is displayed.
        /// Default is 30 seconds as per requirement 3.5.
        /// </summary>
        public TimeSpan TotalTimeout { get; init; } = TimeSpan.FromSeconds(30);

        /// <summary>
        /// Gets the maximum number of retry attempts for failed operations.
        /// Default is 3 attempts.
        /// </summary>
        public int MaxRetryAttempts { get; init; } = 3;

        /// <summary>
        /// Gets whether the application is allowed to operate in offline mode
        /// when network resources are unavailable.
        /// Default is true to enable graceful degradation.
        /// </summary>
        public bool AllowOfflineMode { get; init; } = true;

        /// <summary>
        /// Creates a default configuration instance.
        /// </summary>
        public static InitializationConfig Default => new();

        /// <summary>
        /// Creates a configuration optimized for testing with shorter timeouts.
        /// </summary>
        public static InitializationConfig ForTesting => new()
        {
            NetworkTimeout = TimeSpan.FromSeconds(2),
            TotalTimeout = TimeSpan.FromSeconds(5),
            MaxRetryAttempts = 1,
            AllowOfflineMode = true
        };
    }
}
