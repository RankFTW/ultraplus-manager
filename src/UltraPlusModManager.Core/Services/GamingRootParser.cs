using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;

namespace UltraPlusModManager.Services
{
    /// <summary>
    /// Parses the versioned binary .GamingRoot marker used by Xbox Gaming Services.
    /// Multiple layouts have existed, so parsing accepts both UTF-16 and legacy byte forms.
    /// </summary>
    public static class GamingRootParser
    {
        public static IReadOnlyList<string> ParseRelativePaths(byte[] bytes)
        {
            var paths = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            if (bytes == null || bytes.Length < 8 ||
                bytes[0] != 'R' || bytes[1] != 'G' || bytes[2] != 'B' || bytes[3] != 'X')
            {
                return paths.ToList();
            }

            // Structured format: RGBX + Int32 path count + UTF-16LE null-terminated paths.
            var pathCount = BitConverter.ToInt32(bytes, 4);
            if (pathCount > 0 && pathCount <= 64)
            {
                var offset = 8;
                for (var pathIndex = 0; pathIndex < pathCount && offset + 1 < bytes.Length; pathIndex++)
                {
                    var start = offset;
                    while (offset + 1 < bytes.Length && (bytes[offset] != 0 || bytes[offset + 1] != 0))
                        offset += 2;

                    var byteCount = Math.Max(0, offset - start);
                    if (byteCount > 0)
                        AddCandidate(paths, Encoding.Unicode.GetString(bytes, start, byteCount));

                    offset += 2;
                }
            }

            // Fallback for older marker revisions: find the first plausible UTF-16 text
            // after the binary header, then split its null-terminated path values.
            if (paths.Count == 0)
            {
                var textStart = -1;
                for (var offset = 4; offset + 1 < bytes.Length; offset += 2)
                {
                    var character = (char)(bytes[offset] | bytes[offset + 1] << 8);
                    if (char.IsLetterOrDigit(character) || character is '\\' or '/')
                    {
                        textStart = offset;
                        break;
                    }
                }

                if (textStart >= 0)
                {
                    var byteCount = bytes.Length - textStart;
                    byteCount -= byteCount % 2;
                    foreach (var value in Encoding.Unicode.GetString(bytes, textStart, byteCount)
                                 .Split('\0', StringSplitOptions.RemoveEmptyEntries))
                    {
                        AddCandidate(paths, value);
                    }
                }
            }

            // Legacy markers can be read as an ASCII-compatible string with null bytes.
            if (paths.Count == 0)
            {
                var legacyBuilder = new StringBuilder();
                for (var index = 5; index < bytes.Length; index++)
                {
                    if (bytes[index] != 0)
                        legacyBuilder.Append((char)bytes[index]);
                }
                AddCandidate(paths, legacyBuilder.ToString());
            }

            return paths
                .OrderByDescending(path => path.Length)
                .ToList();
        }

        private static void AddCandidate(HashSet<string> paths, string value)
        {
            if (string.IsNullOrWhiteSpace(value)) return;

            var candidate = new string(value
                .Where(character => !char.IsControl(character) && character != '\uFEFF' && character != '\u0001')
                .ToArray())
                .Trim()
                .Trim('"')
                .Trim('\\', '/');

            if (candidate.Length == 0 || candidate.Length > 1024) return;
            if (candidate.Any(character => char.IsSurrogate(character) || character == '\uFFFD')) return;

            if (candidate.IndexOfAny(Path.GetInvalidPathChars()) >= 0) return;

            paths.Add(candidate);
        }
    }
}