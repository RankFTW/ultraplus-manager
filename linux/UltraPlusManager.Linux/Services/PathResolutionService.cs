using System;
using System.Collections.Generic;
using System.IO;

namespace UltraPlusManager.Linux.Services;

/// <inheritdoc cref="IPathResolutionService"/>
/// <remarks>
/// Ported from the Windows app's PathResolutionService, which uses .NET's
/// FileSystemInfo.ResolveLinkTarget - that API is cross-platform, so the resolution logic
/// carries over as-is. The only change is NormalizePath: Windows normalizes to backslashes
/// and treats "C:\" as the un-trimmable root, neither of which applies on Linux.
/// </remarks>
public class PathResolutionService : IPathResolutionService
{
    private readonly Dictionary<string, string> _cache = new(StringComparer.Ordinal);
    private readonly HashSet<string> _resolutionStack = new(StringComparer.Ordinal);
    private const int MaxResolutionDepth = 32;

    /// <inheritdoc/>
    public string? ResolvePath(string path)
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
                // Circular symlink, or a chain deeper than any real mod install would have.
                if (!_resolutionStack.Add(normalized) || _resolutionStack.Count > MaxResolutionDepth)
                {
                    _resolutionStack.Remove(normalized);
                    return null;
                }
            }

            var resolved = ResolvePathInternal(path);
            if (resolved != null)
            {
                resolved = NormalizePath(resolved);
                if (resolved != null)
                {
                    lock (_cache)
                    {
                        _cache[normalized] = resolved;
                    }
                }
            }

            return resolved;
        }
        catch
        {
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

    private string? ResolvePathInternal(string path)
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
            // Path doesn't exist - try to resolve parent, so a not-yet-created destination
            // under a symlinked directory still lands in the right place.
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
    /// the link's final target when that target exists. Returns null for a broken link.
    /// </summary>
    private static string? ResolveEntryTarget(FileSystemInfo entry)
    {
        try
        {
            var target = entry.ResolveLinkTarget(returnFinalTarget: true);
            if (target == null) return entry.FullName;

            return target.Exists ? target.FullName : null;
        }
        catch (IOException)
        {
            // Thrown for cyclic links and for targets that cannot be read at all.
            return null;
        }
    }

    private static string? NormalizePath(string path)
    {
        if (string.IsNullOrEmpty(path)) return null;

        try
        {
            var fullPath = Path.GetFullPath(path);

            // Remove trailing slash unless it's the filesystem root ("/").
            if (fullPath.Length > 1 && fullPath.EndsWith('/'))
                fullPath = fullPath.TrimEnd('/');

            return fullPath;
        }
        catch
        {
            return null;
        }
    }
}
