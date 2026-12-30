namespace UltraPlusModManager.Models
{
    /// <summary>
    /// Represents the result of a path resolution operation with detailed error information.
    /// </summary>
    public class PathResolutionResult
    {
        /// <summary>
        /// Whether the path resolution was successful.
        /// </summary>
        public bool Success { get; init; }

        /// <summary>
        /// The resolved path (null if resolution failed).
        /// </summary>
        public string ResolvedPath { get; init; }

        /// <summary>
        /// The original path that was attempted to be resolved.
        /// </summary>
        public string OriginalPath { get; init; }

        /// <summary>
        /// The error type if resolution failed.
        /// </summary>
        public PathResolutionError? Error { get; init; }

        /// <summary>
        /// A human-readable error message if resolution failed.
        /// </summary>
        public string ErrorMessage { get; init; }

        /// <summary>
        /// Creates a successful resolution result.
        /// </summary>
        public static PathResolutionResult Ok(string resolved, string original) => new()
        {
            Success = true,
            ResolvedPath = resolved,
            OriginalPath = original
        };

        /// <summary>
        /// Creates a failed resolution result.
        /// </summary>
        public static PathResolutionResult Fail(string original, PathResolutionError error, string message) => new()
        {
            Success = false,
            OriginalPath = original,
            Error = error,
            ErrorMessage = message
        };
    }

    /// <summary>
    /// Types of errors that can occur during path resolution.
    /// </summary>
    public enum PathResolutionError
    {
        /// <summary>
        /// The path does not exist on the file system.
        /// </summary>
        PathNotFound,

        /// <summary>
        /// The symlink or junction target does not exist.
        /// </summary>
        BrokenSymlink,

        /// <summary>
        /// A circular reference was detected in the symlink chain.
        /// </summary>
        CircularReference,

        /// <summary>
        /// Access to the path was denied due to insufficient permissions.
        /// </summary>
        AccessDenied,

        /// <summary>
        /// The maximum symlink resolution depth was exceeded.
        /// </summary>
        MaxDepthExceeded,

        /// <summary>
        /// The path string is malformed or invalid.
        /// </summary>
        InvalidPath
    }
}
