using System;
using System.IO;
using System.Linq;

namespace UltraPlusManager.Linux.Services;

/// <summary>
/// Guards mod/addon zip extraction against zip-slip: entries with absolute paths,
/// drive-qualified paths, or "../" segments could otherwise write outside the game's
/// install directory. Mirrors the Windows app's ModArchivePathMapper.GetSafeSegments
/// / CombineSafely, which the Linux port's extraction loops previously lacked.
/// </summary>
public static class ArchivePathSafety
{
    /// <summary>
    /// Validates an archive entry's path and returns it normalized to forward slashes.
    /// Throws <see cref="InvalidOperationException"/> if the entry could escape its
    /// extraction root.
    /// </summary>
    public static string ValidateEntryPath(string archivePath)
    {
        var normalized = archivePath.Replace('\\', '/');

        if (Path.IsPathRooted(normalized) || normalized.StartsWith('/') || normalized.Contains(':'))
        {
            throw new InvalidOperationException($"Archive entry has an absolute path: {archivePath}");
        }

        normalized = normalized.Trim('/');

        var segments = normalized
            .Split('/', StringSplitOptions.RemoveEmptyEntries)
            .Where(segment => segment != ".")
            .ToArray();

        if (segments.Length == 0 || segments.Any(segment => segment == ".."))
        {
            throw new InvalidOperationException($"Archive entry escapes the installation directory: {archivePath}");
        }

        return string.Join('/', segments);
    }

    /// <summary>
    /// Defense-in-depth check that a resolved destination is still inside its root,
    /// in case path segments combine in an unexpected way.
    /// </summary>
    public static void EnsureWithinRoot(string rootPath, string targetPath)
    {
        var fullRoot = Path.GetFullPath(rootPath).TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);
        var fullTarget = Path.GetFullPath(targetPath);

        if (!fullTarget.Equals(fullRoot, StringComparison.OrdinalIgnoreCase) &&
            !fullTarget.StartsWith(fullRoot + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase))
        {
            throw new InvalidOperationException($"Archive destination escapes the installation directory: {fullTarget}");
        }
    }
}
