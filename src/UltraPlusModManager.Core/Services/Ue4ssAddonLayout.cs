#nullable enable
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;

namespace UltraPlusModManager.Services
{
    /// <summary>One standalone UE4SS mod, with no loader or game-specific files alongside it.</summary>
    internal sealed class Ue4ssAddonLayout
    {
        private static readonly Regex ModPath = new(
            @"^(?:[^/]+/)?(?:ue4ss/)?Mods/(?<name>[^/]+)/(?<file>.+)$",
            RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);
        private static readonly Regex RootDocument = new(
            @"^(?:readme|licen[sc]e|changelog|credits|notice)(?:\.(?:txt|md|rst))?$",
            RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);
        private static readonly Regex DeviceName = new(
            @"^(?:con|prn|aux|nul|conin\$|conout\$|com[1-9¹²³]|lpt[1-9¹²³]) *(?:\.|$)",
            RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

        private readonly Dictionary<string, string?> _entries;
        public string Name { get; }

        private Ue4ssAddonLayout(string name, Dictionary<string, string?> entries)
        {
            Name = name;
            _entries = entries;
        }

        public static Ue4ssAddonLayout? Detect(IReadOnlyList<ModArchiveFile> files)
        {
            var entries = new Dictionary<string, string?>(StringComparer.OrdinalIgnoreCase);
            string? prefix = null, name = null;
            bool hasEntryPoint = false;
            foreach (var file in files)
            {
                var path = file.FullName.Replace('\\', '/');
                var segments = path.Split('/');
                if (segments.Any(UnsafeSegment)) return null;

                if (segments.Length <= 2 && RootDocument.IsMatch(segments[^1]))
                {
                    if (!entries.TryAdd(path, null)) return null;
                    continue;
                }

                var match = ModPath.Match(path);
                if (!match.Success) return null;
                name ??= match.Groups["name"].Value;
                var relative = match.Groups["file"].Value;
                var root = path[..^relative.Length];
                prefix ??= root;
                if (!prefix.Equals(root, StringComparison.OrdinalIgnoreCase)
                    || name.Equals("UltraPlusExtensions", StringComparison.OrdinalIgnoreCase)
                    || !entries.TryAdd(path, relative))
                    return null;

                hasEntryPoint |= relative.Equals("dlls/main.dll", StringComparison.OrdinalIgnoreCase)
                    || relative.Equals("scripts/main.lua", StringComparison.OrdinalIgnoreCase);
            }

            return hasEntryPoint && name != null ? new Ue4ssAddonLayout(name, entries) : null;
        }

        public string? Destination(string ue4ssDir, ModArchiveFile entry)
        {
            if (!_entries.TryGetValue(entry.FullName.Replace('\\', '/'), out var relative))
                throw new InvalidDataException("The add-on archive changed after inspection.");
            if (relative == null) return null;

            var path = Path.GetFullPath(ue4ssDir);
            if (!Directory.Exists(path)) throw new DirectoryNotFoundException(path);
            // An existing junction or symlink could redirect even a validated archive path.
            RejectLink(path);
            foreach (var segment in $"Mods/{Name}/{relative}".Split('/'))
            {
                path = Path.Combine(path, segment);
                RejectLink(path);
            }
            return path;
        }

        private static bool UnsafeSegment(string part) =>
            string.IsNullOrEmpty(part) || part.EndsWith('.') || part.EndsWith(' ')
            || part.Any(c => char.IsControl(c) || "<>:\"/\\|?*".Contains(c)) || DeviceName.IsMatch(part);

        // Registry paths come from a previous install and may point to a different game,
        // a renamed folder or a location now redirected by a junction.
        internal static bool IsTrackedPathSafe(string ue4ssDir, string modName, string path)
        {
            if (string.IsNullOrWhiteSpace(ue4ssDir) || string.IsNullOrWhiteSpace(path)
                || UnsafeSegment(modName) || modName.Equals("UltraPlusExtensions", StringComparison.OrdinalIgnoreCase)
                || !Path.IsPathFullyQualified(ue4ssDir) || !Path.IsPathFullyQualified(path))
                return false;

            try
            {
                var root = Path.GetFullPath(ue4ssDir);
                if (!Directory.Exists(root) || root.StartsWith(@"\\?\", StringComparison.Ordinal)
                    || root.StartsWith(@"\\.\", StringComparison.Ordinal)) return false;

                var prefix = Path.Combine(root, "Mods", modName) + Path.DirectorySeparatorChar;
                path = path.Replace(Path.AltDirectorySeparatorChar, Path.DirectorySeparatorChar);
                var comparison = OperatingSystem.IsWindows() ? StringComparison.OrdinalIgnoreCase : StringComparison.Ordinal;
                if (!path.StartsWith(prefix, comparison)) return false;
                var parts = path[prefix.Length..].Split(Path.DirectorySeparatorChar);
                if (parts.Any(UnsafeSegment)) return false;

                RejectLink(root);
                var current = root;
                foreach (var part in new[] { "Mods", modName }.Concat(parts))
                {
                    current = Path.Combine(current, part);
                    RejectLink(current);
                }
                return !Directory.Exists(current);
            }
            catch (Exception ex) when (ex is InvalidDataException or IOException or ArgumentException
                or UnauthorizedAccessException or NotSupportedException or System.Security.SecurityException)
            {
                return false;
            }
        }

        private static void RejectLink(string path)
        {
            FileAttributes attributes;
            try { attributes = File.GetAttributes(path); }
            catch (FileNotFoundException) { return; }
            catch (DirectoryNotFoundException) { return; }

            if ((attributes & FileAttributes.ReparsePoint) != 0)
                throw new InvalidDataException($"An add-on destination is a link: {path}");
        }
    }
}
