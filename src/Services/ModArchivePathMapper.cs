using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;

namespace UltraPlusModManager.Services
{
    /// <summary>
    /// Maps store-specific archive layouts onto authoritative game paths.
    /// Injection files are placed beside the resolved executable, regardless of whether
    /// the archive was built for Win64, WinGDK, WinGRTS, or another Win* target.
    /// </summary>
    public static class ModArchivePathMapper
    {
        private static readonly HashSet<string> RootInjectionFiles = new(StringComparer.OrdinalIgnoreCase)
        {
            "dwmapi.dll",
            "version.dll",
            "winmm.dll",
            "xinput1_3.dll",
            "xinput1_4.dll"
        };

        /// <param name="configuredExecutableDirectory">
        /// Optional <c>executable_directory</c> from game_config.json (relative to the install root).
        /// When set, entries under it install to <c>installRoot/executable_directory/...</c>.
        /// </param>
        public static string ResolveDestinationPath(
            string archivePath,
            string installRootPath,
            string unrealProjectPath,
            string executablePath,
            bool installRootOnly,
            string configuredExecutableDirectory = null)
        {
            var segments = GetSafeSegments(archivePath);
            if (segments.Length == 0)
            {
                return null;
            }

            if (installRootOnly)
            {
                return CombineSafely(installRootPath, segments);
            }

            if (ExecutableDirectoryLayout.StartsWithExecutableDirectory(segments, configuredExecutableDirectory))
            {
                EnsureDirectoryAvailable(installRootPath, "game install directory");
                return CombineSafely(installRootPath, segments);
            }

            var executableDirectory = string.IsNullOrWhiteSpace(executablePath)
                ? null
                : Path.GetDirectoryName(executablePath);

            var binariesIndex = FindGameBinariesIndex(segments);
            if (binariesIndex >= 0)
            {
                EnsureDirectoryAvailable(executableDirectory, "game executable directory");
                return CombineSafely(executableDirectory, segments.Skip(binariesIndex + 2));
            }

            var contentIndex = FindContentPaksIndex(segments);
            if (contentIndex >= 0)
            {
                EnsureDirectoryAvailable(unrealProjectPath, "Unreal project directory");
                return CombineSafely(unrealProjectPath, segments.Skip(contentIndex));
            }

            if (IsRootInjectionPath(segments))
            {
                EnsureDirectoryAvailable(executableDirectory, "game executable directory");
                return CombineSafely(executableDirectory, segments);
            }

            EnsureDirectoryAvailable(installRootPath, "game install directory");
            return CombineSafely(installRootPath, segments);
        }

        private static string[] GetSafeSegments(string archivePath)
        {
            if (string.IsNullOrWhiteSpace(archivePath))
            {
                return Array.Empty<string>();
            }

            var normalizedPath = archivePath.Replace('\\', '/');
            if (Path.IsPathRooted(normalizedPath) || normalizedPath.StartsWith('/') || normalizedPath.Contains(':'))
            {
                throw new InvalidDataException($"Archive entry has an absolute path: {archivePath}");
            }

            normalizedPath = normalizedPath.Trim('/');

            var segments = normalizedPath
                .Split('/', StringSplitOptions.RemoveEmptyEntries)
                .Where(segment => segment != ".")
                .ToArray();

            if (segments.Any(segment => segment == ".."))
            {
                throw new InvalidDataException($"Archive entry escapes the installation directory: {archivePath}");
            }

            return segments;
        }

        private static int FindGameBinariesIndex(IReadOnlyList<string> segments)
        {
            for (var index = 0; index + 1 < segments.Count; index++)
            {
                if (!segments[index].Equals("Binaries", StringComparison.OrdinalIgnoreCase) ||
                    !segments[index + 1].StartsWith("Win", StringComparison.OrdinalIgnoreCase))
                {
                    continue;
                }

                if (index > 0 && segments[index - 1].Equals("Engine", StringComparison.OrdinalIgnoreCase))
                {
                    continue;
                }

                return index;
            }

            return -1;
        }

        private static int FindContentPaksIndex(IReadOnlyList<string> segments)
        {
            for (var index = 0; index + 1 < segments.Count; index++)
            {
                if (segments[index].Equals("Content", StringComparison.OrdinalIgnoreCase) &&
                    segments[index + 1].Equals("Paks", StringComparison.OrdinalIgnoreCase))
                {
                    return index;
                }
            }

            return -1;
        }

        private static bool IsRootInjectionPath(IReadOnlyList<string> segments)
        {
            return segments[0].Equals("ue4ss", StringComparison.OrdinalIgnoreCase) ||
                   (segments.Count == 1 && RootInjectionFiles.Contains(segments[0]));
        }

        private static string CombineSafely(string rootPath, IEnumerable<string> relativeSegments)
        {
            EnsureDirectoryAvailable(rootPath, "destination root");

            var fullRootPath = Path.GetFullPath(rootPath)
                .TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);
            var segments = relativeSegments.ToArray();
            var destinationPath = segments.Length == 0
                ? fullRootPath
                : Path.GetFullPath(Path.Combine(fullRootPath, Path.Combine(segments)));

            var rootPrefix = fullRootPath + Path.DirectorySeparatorChar;
            if (!destinationPath.Equals(fullRootPath, StringComparison.OrdinalIgnoreCase) &&
                !destinationPath.StartsWith(rootPrefix, StringComparison.OrdinalIgnoreCase))
            {
                throw new InvalidDataException($"Archive destination escapes the installation directory: {destinationPath}");
            }

            return destinationPath;
        }

        private static void EnsureDirectoryAvailable(string path, string description)
        {
            if (string.IsNullOrWhiteSpace(path))
            {
                throw new InvalidOperationException($"Could not resolve the {description}.");
            }
        }
    }
}