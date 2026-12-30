namespace UltraPlusModManager.Services
{
    /// <summary>
    /// Service for resolving symlinks, junctions, and validating paths.
    /// Provides consistent path handling across all file system operations.
    /// </summary>
    public interface IPathResolutionService
    {
        /// <summary>
        /// Resolves a path, following symlinks and junctions to the final target.
        /// Returns the resolved path, or null if resolution fails.
        /// </summary>
        /// <param name="path">The path to resolve</param>
        /// <returns>The resolved path, or null if resolution fails</returns>
        string ResolvePath(string path);

        /// <summary>
        /// Checks if a path is a reparse point (symlink, junction, or mount point).
        /// </summary>
        /// <param name="path">The path to check</param>
        /// <returns>True if the path is a reparse point</returns>
        bool IsReparsePoint(string path);

        /// <summary>
        /// Checks if a path exists after resolving any symlinks.
        /// </summary>
        /// <param name="path">The path to check</param>
        /// <param name="isDirectory">True to check for directory, false for file</param>
        /// <returns>True if the resolved path exists</returns>
        bool ExistsResolved(string path, bool isDirectory = true);

        /// <summary>
        /// Normalizes a path (consistent separators, no trailing slash, resolved relative segments).
        /// </summary>
        /// <param name="path">The path to normalize</param>
        /// <returns>The normalized path</returns>
        string NormalizePath(string path);

        /// <summary>
        /// Gets the link target without following the entire chain.
        /// Returns null if the path is not a link.
        /// </summary>
        /// <param name="path">The path to check</param>
        /// <returns>The immediate link target, or null if not a link</returns>
        string GetLinkTarget(string path);

        /// <summary>
        /// Validates that a path can be written to (resolves and checks permissions).
        /// </summary>
        /// <param name="path">The path to check</param>
        /// <returns>True if the path is writable</returns>
        bool IsWritable(string path);

        /// <summary>
        /// Clears the internal path resolution cache.
        /// </summary>
        void ClearCache();
    }
}
