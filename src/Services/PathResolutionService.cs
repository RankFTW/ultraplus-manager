using System;
using System.Collections.Generic;
using System.IO;

namespace UltraPlusModManager.Services
{
    /// <summary>
    /// Service for resolving symlinks, junctions, and validating paths.
    /// Uses .NET 8's built-in ResolveLinkTarget API for symlink resolution.
    /// </summary>
    public class PathResolutionService : IPathResolutionService
    {
        private readonly Dictionary<string, string> _cache = new(StringComparer.OrdinalIgnoreCase);
        private readonly HashSet<string> _resolutionStack = new(StringComparer.OrdinalIgnoreCase);
        private const int MaxResolutionDepth = 32;

        /// <inheritdoc/>
        public string ResolvePath(string path)
        {
            if (string.IsNullOrEmpty(path)) return null;

            var normalized = NormalizePath(path);
            if (normalized == null) return null;

            lock (_cache)
            {
                if (_cache.TryGetValue(normalized, out var cached))
                    return cached;
            }

            try
            {
                lock (_resolutionStack)
                {
                    // Check for circular reference
                    if (!_resolutionStack.Add(normalized))
                    {
                        LogCircularReference(normalized);
                        return null;
                    }

                    if (_resolutionStack.Count > MaxResolutionDepth)
                    {
                        LogMaxDepthExceeded(normalized);
                        _resolutionStack.Remove(normalized);
                        return null;
                    }
                }

                string resolved = ResolvePathInternal(path);

                if (resolved != null)
                {
                    resolved = NormalizePath(resolved);
                    lock (_cache)
                    {
                        _cache[normalized] = resolved;
                    }
                }

                return resolved;
            }
            catch (Exception ex)
            {
                LogResolutionError(path, ex);
                return null;
            }
            finally
            {
                lock (_resolutionStack)
                {
                    _resolutionStack.Remove(normalized);
                }
            }
        }


        private string ResolvePathInternal(string path)
        {
            // A link entry is reported as existing even when its target is missing, so both of
            // these branches have to verify the target rather than trust the entry.
            if (Directory.Exists(path))
            {
                return ResolveEntryTarget(new DirectoryInfo(path));
            }
            else if (File.Exists(path))
            {
                return ResolveEntryTarget(new FileInfo(path));
            }
            else
            {
                // Path doesn't exist - try to resolve parent
                var parent = Path.GetDirectoryName(path);
                if (!string.IsNullOrEmpty(parent))
                {
                    var resolvedParent = ResolvePath(parent);
                    if (resolvedParent != null)
                    {
                        var fileName = Path.GetFileName(path);
                        if (!string.IsNullOrEmpty(fileName))
                        {
                            return Path.Combine(resolvedParent, fileName);
                        }
                    }
                }
                return null;
            }
        }

        /// <summary>
        /// Resolves an existing entry to a usable path: the entry itself when it is not a link, or
        /// the link's final target when that target exists. Returns null for a broken link, which
        /// cannot be detected from the entry alone because Windows reports a dangling directory
        /// link as an existing directory and a dangling file link as an existing file.
        /// </summary>
        private string ResolveEntryTarget(FileSystemInfo entry)
        {
            try
            {
                var target = entry.ResolveLinkTarget(returnFinalTarget: true);
                if (target == null) return entry.FullName;

                if (!target.Exists)
                {
                    LogBrokenLink(entry.FullName);
                    return null;
                }

                return target.FullName;
            }
            catch (IOException)
            {
                // Thrown for cyclic links and for targets that cannot be read at all.
                LogBrokenLink(entry.FullName);
                return null;
            }
        }

        /// <inheritdoc/>
        public bool IsReparsePoint(string path)
        {
            if (string.IsNullOrEmpty(path)) return false;

            try
            {
                var attributes = File.GetAttributes(path);
                return (attributes & FileAttributes.ReparsePoint) != 0;
            }
            catch
            {
                return false;
            }
        }

        /// <inheritdoc/>
        public bool ExistsResolved(string path, bool isDirectory = true)
        {
            var resolved = ResolvePath(path);
            if (resolved == null) return false;

            return isDirectory ? Directory.Exists(resolved) : File.Exists(resolved);
        }


        /// <inheritdoc/>
        public string NormalizePath(string path)
        {
            if (string.IsNullOrEmpty(path)) return null;

            try
            {
                // Get full path to resolve relative segments (., ..)
                var fullPath = Path.GetFullPath(path);

                // Normalize separators to backslash on Windows
                fullPath = fullPath.Replace('/', '\\');

                // Remove trailing slash unless it's a root (e.g., "C:\")
                if (fullPath.Length > 3 && fullPath.EndsWith('\\'))
                    fullPath = fullPath.TrimEnd('\\');

                return fullPath;
            }
            catch (Exception ex)
            {
                LogResolutionError(path, ex);
                return null;
            }
        }

        /// <inheritdoc/>
        public string GetLinkTarget(string path)
        {
            if (string.IsNullOrEmpty(path)) return null;

            try
            {
                if (Directory.Exists(path))
                {
                    var dirInfo = new DirectoryInfo(path);
                    return dirInfo.LinkTarget;
                }
                else if (File.Exists(path))
                {
                    var fileInfo = new FileInfo(path);
                    return fileInfo.LinkTarget;
                }
            }
            catch { }

            return null;
        }

        /// <inheritdoc/>
        public bool IsWritable(string path)
        {
            var resolved = ResolvePath(path);
            if (resolved == null) return false;

            try
            {
                var dir = Directory.Exists(resolved) ? resolved : Path.GetDirectoryName(resolved);
                if (string.IsNullOrEmpty(dir)) return false;

                // Ensure directory exists
                if (!Directory.Exists(dir)) return false;

                // Try to create a temp file to verify write access
                var testFile = Path.Combine(dir, $".write_test_{Guid.NewGuid():N}");
                File.WriteAllText(testFile, "");
                File.Delete(testFile);
                return true;
            }
            catch
            {
                return false;
            }
        }

        /// <inheritdoc/>
        public void ClearCache()
        {
            lock (_cache)
            {
                _cache.Clear();
            }
        }

        private void LogCircularReference(string path)
        {
            System.Diagnostics.Debug.WriteLine($"[PathResolution] Circular symlink detected: {path}");
        }

        private void LogBrokenLink(string path)
        {
            System.Diagnostics.Debug.WriteLine($"[PathResolution] Broken link target: {path}");
        }

        private void LogMaxDepthExceeded(string path)
        {
            System.Diagnostics.Debug.WriteLine($"[PathResolution] Max resolution depth exceeded: {path}");
        }

        private void LogResolutionError(string path, Exception ex)
        {
            System.Diagnostics.Debug.WriteLine($"[PathResolution] Error resolving {path}: {ex.Message}");
        }
    }
}
