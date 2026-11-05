#nullable enable

using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;

namespace UltraPlusModManager.Services
{
    /// <summary>
    /// Single source of truth for games whose UE4SS-loading executable does not live under
    /// <c>&lt;project&gt;/Binaries/Win*</c>. Such games declare <c>executable_directory</c> in
    /// <c>game_config.json</c>: a forward-slash directory relative to the install root
    /// (for example <c>platform/steam</c>). When it is set it replaces every Binaries/Win*
    /// ("win folder") lookup: the UE4SS directory, the Ultra+ config, keybinds, addons that
    /// sit beside the executable and archive entries all hang off that directory.
    /// Games without the field are untouched, so every member treats an unset value as "not configured".
    /// </summary>
    public static class ExecutableDirectoryLayout
    {
        public const string UE4SSDirectoryName = "ue4ss";

        private static readonly string[] ConfigRelativeSegments =
        {
            "Mods", "UltraPlusExtensions", "scripts", "config", "UltraPlusConfig.ini"
        };

        /// <summary>
        /// Returns the configured directory as normalized segments, or an empty array when the
        /// field is unset or invalid (absolute, rooted, drive-qualified or containing "..").
        /// </summary>
        public static string[] GetSegments(string? executableDirectory)
        {
            if (string.IsNullOrWhiteSpace(executableDirectory))
            {
                return Array.Empty<string>();
            }

            var normalized = executableDirectory.Replace('\\', '/');
            if (normalized.StartsWith('/') || normalized.Contains(':'))
            {
                return Array.Empty<string>();
            }

            var segments = normalized
                .Split('/', StringSplitOptions.RemoveEmptyEntries)
                .Select(segment => segment.Trim())
                .Where(segment => segment.Length > 0 && segment != ".")
                .ToArray();

            return segments.Any(segment => segment == "..") ? Array.Empty<string>() : segments;
        }

        public static bool IsConfigured(string? executableDirectory) => GetSegments(executableDirectory).Length > 0;

        /// <summary>Normalized forward-slash form of the field, or an empty string when unset or invalid.</summary>
        public static string Normalize(string? executableDirectory) => string.Join('/', GetSegments(executableDirectory));

        /// <summary>The executable directory under <paramref name="installRoot"/>, or null when not configured.</summary>
        public static string? GetDirectory(string? installRoot, string? executableDirectory)
        {
            var segments = GetSegments(executableDirectory);
            if (segments.Length == 0 || string.IsNullOrWhiteSpace(installRoot))
            {
                return null;
            }

            return Path.Combine(installRoot, Path.Combine(segments));
        }

        /// <summary>The UE4SS directory beside the executable, or null when not configured.</summary>
        public static string? GetUE4SSDirectory(string? installRoot, string? executableDirectory)
        {
            var directory = GetDirectory(installRoot, executableDirectory);
            return directory == null ? null : Path.Combine(directory, UE4SSDirectoryName);
        }

        /// <summary>The Ultra+ config path inside a UE4SS directory.</summary>
        public static string? GetConfigPath(string? ue4ssDirectory)
        {
            return string.IsNullOrWhiteSpace(ue4ssDirectory)
                ? null
                : Path.Combine(ue4ssDirectory, Path.Combine(ConfigRelativeSegments));
        }

        /// <summary>
        /// Infers the install root from an executable path: when the executable's directory ends with the
        /// configured segments (case-insensitive segment match), the root is the part before them.
        /// Returns null when the field is unset or the executable is not in that directory.
        /// </summary>
        public static string? InferInstallRoot(string? executablePath, string? executableDirectory)
        {
            var segments = GetSegments(executableDirectory);
            if (segments.Length == 0 || string.IsNullOrWhiteSpace(executablePath))
            {
                return null;
            }

            string? current;
            try
            {
                current = Path.GetDirectoryName(Path.GetFullPath(executablePath));
            }
            catch
            {
                return null;
            }

            for (var index = segments.Length - 1; index >= 0; index--)
            {
                if (string.IsNullOrEmpty(current))
                {
                    return null;
                }

                var trimmed = current.TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);
                if (!string.Equals(Path.GetFileName(trimmed), segments[index], StringComparison.OrdinalIgnoreCase))
                {
                    return null;
                }

                current = Path.GetDirectoryName(trimmed);
            }

            return string.IsNullOrEmpty(current) ? null : current;
        }

        /// <summary>True when the archive path segments start with the configured directory (case-insensitive).</summary>
        public static bool StartsWithExecutableDirectory(IReadOnlyList<string>? archiveSegments, string? executableDirectory)
        {
            var segments = GetSegments(executableDirectory);
            if (segments.Length == 0 || archiveSegments == null || archiveSegments.Count < segments.Length)
            {
                return false;
            }

            for (var index = 0; index < segments.Length; index++)
            {
                if (!string.Equals(archiveSegments[index], segments[index], StringComparison.OrdinalIgnoreCase))
                {
                    return false;
                }
            }

            return true;
        }
    }
}
