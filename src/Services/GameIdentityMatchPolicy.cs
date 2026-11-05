#nullable enable

using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;

namespace UltraPlusModManager.Services
{
    /// <summary>
    /// Distinguishes public game-title matches from internal project/folder aliases.
    /// Internal aliases require the resolved executable to agree with game metadata.
    /// </summary>
    public static class GameIdentityMatchPolicy
    {
        private static readonly HashSet<string> SupportedWindowsBinaryDirectories = new(
            new[] { "Win64", "Win32", "WinGDK", "WinGRTS" },
            StringComparer.OrdinalIgnoreCase);

        public static bool HasStrongPublicNameEvidence(
            IEnumerable<string?>? observedNames,
            string? gameKey,
            string? gameName,
            string? fullName)
        {
            var publicNames = new[] { gameKey, gameName, fullName }
                .Select(NormalizeName)
                .Where(name => name.Length > 0)
                .ToHashSet(StringComparer.OrdinalIgnoreCase);

            return observedNames != null && observedNames
                .Where(name => !string.IsNullOrWhiteSpace(name))
                .Select(NormalizeName)
                .Any(publicNames.Contains);
        }

        public static bool DoesExecutableCorroborate(
            string? executablePath,
            string? executableName,
            string? configuredExecutablePath,
            string? gamePassExecutablePath)
        {
            if (string.IsNullOrWhiteSpace(executablePath)) return false;

            var actualName = NormalizeExecutableName(Path.GetFileName(executablePath));
            if (actualName.Length == 0) return false;

            return new[]
                {
                    executableName,
                    Path.GetFileName(configuredExecutablePath),
                    Path.GetFileName(gamePassExecutablePath)
                }
                .Where(name => !string.IsNullOrWhiteSpace(name))
                .Select(NormalizeExecutableName)
                .Any(expectedName => expectedName.Equals(actualName, StringComparison.OrdinalIgnoreCase));
        }

        public static bool IsReasonableUnrealExecutablePath(
            string? executablePath,
            string? configuredUnrealProjectPath,
            string? configuredExecutableDirectory = null)
        {
            if (string.IsNullOrWhiteSpace(executablePath) ||
                !Path.GetExtension(executablePath).Equals(".exe", StringComparison.OrdinalIgnoreCase))
            {
                return false;
            }

            // Games that declare executable_directory keep their executable outside Binaries\Win*;
            // the declared directory is the corroborating evidence instead.
            if (ExecutableDirectoryLayout.IsConfigured(configuredExecutableDirectory))
            {
                return ExecutableDirectoryLayout.InferInstallRoot(executablePath, configuredExecutableDirectory) != null;
            }

            var binaryDirectory = Path.GetDirectoryName(executablePath);
            if (string.IsNullOrEmpty(binaryDirectory) ||
                !SupportedWindowsBinaryDirectories.Contains(Path.GetFileName(binaryDirectory)))
            {
                return false;
            }

            var binariesDirectory = Path.GetDirectoryName(binaryDirectory);
            if (string.IsNullOrEmpty(binariesDirectory) ||
                !Path.GetFileName(binariesDirectory).Equals("Binaries", StringComparison.OrdinalIgnoreCase))
            {
                return false;
            }

            var projectDirectory = Path.GetDirectoryName(binariesDirectory);
            if (string.IsNullOrEmpty(projectDirectory) ||
                projectDirectory.Split(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar)
                    .Any(segment => segment.Equals("Engine", StringComparison.OrdinalIgnoreCase)))
            {
                return false;
            }

            if (string.IsNullOrWhiteSpace(configuredUnrealProjectPath))
                return true;

            var configuredSegments = configuredUnrealProjectPath
                .Replace(Path.AltDirectorySeparatorChar, Path.DirectorySeparatorChar)
                .Split(Path.DirectorySeparatorChar, StringSplitOptions.RemoveEmptyEntries);
            if (configuredSegments.Length == 0) return true;

            var projectSegments = projectDirectory
                .Split(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);
            if (projectSegments.Length < configuredSegments.Length) return false;

            var projectOffset = projectSegments.Length - configuredSegments.Length;
            for (var index = 0; index < configuredSegments.Length; index++)
            {
                if (!projectSegments[projectOffset + index].Equals(
                        configuredSegments[index],
                        StringComparison.OrdinalIgnoreCase))
                {
                    return false;
                }
            }

            return true;
        }

        private static string NormalizeName(string? name)
        {
            if (string.IsNullOrWhiteSpace(name)) return string.Empty;
            return new string(name.Where(char.IsLetterOrDigit).ToArray());
        }

        private static string NormalizeExecutableName(string? executableName)
        {
            var nameWithoutExtension = Path.GetFileNameWithoutExtension(executableName ?? string.Empty);
            return nameWithoutExtension
                .Replace("WinGDK", "WinPlatform", StringComparison.OrdinalIgnoreCase)
                .Replace("WinGRTS", "WinPlatform", StringComparison.OrdinalIgnoreCase)
                .Replace("Win64", "WinPlatform", StringComparison.OrdinalIgnoreCase)
                .Replace("Win32", "WinPlatform", StringComparison.OrdinalIgnoreCase);
        }
    }
}
