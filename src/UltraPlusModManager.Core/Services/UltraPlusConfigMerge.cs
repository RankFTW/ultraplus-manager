using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;

namespace UltraPlusModManager.Services
{
    /// <summary>
    /// Merges an ini file shipped by Ultra+ over the copy the user has been editing.
    ///
    /// The shipped file is always the base, so settings added by a release appear, settings retired
    /// by a release disappear, and refreshed comments come through. Only the values the user
    /// actually assigned are carried across. Because the merge needs nothing but the two file
    /// contents, an install can extract the shipped file to a staging name and reconcile afterwards
    /// rather than overwriting the user's file and hoping the rest of the install succeeds.
    /// </summary>
    public static class UltraPlusConfigMerge
    {
        /// <summary>
        /// The Ultra+ ini grammar used across the app: an optional indent, a bare word key, '=',
        /// then the value. Comment lines and section headers cannot match, because ';' and '[' are
        /// not word characters, so they fall through untouched.
        /// </summary>
        private static readonly Regex SettingPattern = new(
            @"^(?<indent>[ \t]*)(?<key>\w+)=(?<value>.*)$",
            RegexOptions.Compiled);

        /// <summary>
        /// Ultra+ writes inline comments as "value; comment". The trailing space is what keeps a
        /// bare ';' usable inside a value, and matches how ConfigService reads and writes them.
        /// </summary>
        private const string InlineCommentMarker = "; ";

        /// <summary>
        /// Returns the shipped file with the user's assigned values substituted in.
        /// </summary>
        /// <param name="shippedLines">Lines of the file that came with this Ultra+ release.</param>
        /// <param name="userLines">Lines of the file the user has been editing.</param>
        public static IReadOnlyList<string> Merge(
            IReadOnlyList<string> shippedLines,
            IReadOnlyList<string> userLines)
        {
            if (shippedLines == null) throw new ArgumentNullException(nameof(shippedLines));

            var userValues = ReadValues(userLines);
            if (userValues.Count == 0) return shippedLines.ToList();

            return shippedLines
                .Select(shippedLine => ApplyUserValue(shippedLine, userValues))
                .ToList();
        }

        /// <summary>
        /// Reads every assigned value, keyed case-insensitively so a differently cased key in the
        /// user's file still matches. Comment lines, section headers and blank lines are skipped.
        /// </summary>
        public static IReadOnlyDictionary<string, string> ReadValues(IReadOnlyList<string> lines)
        {
            var values = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            if (lines == null) return values;

            foreach (var line in lines)
            {
                if (line == null) continue;

                var match = SettingPattern.Match(line.TrimEnd());
                if (!match.Success) continue;

                values[match.Groups["key"].Value] =
                    StripInlineComment(match.Groups["value"].Value).Trim();
            }

            return values;
        }

        /// <summary>
        /// Rewrites a shipped assignment with the user's value, keeping the shipped key text and
        /// inline comment because those describe the current release rather than the user's old copy.
        /// Any line that is not an assignment, or whose key the user never set, is returned as-is.
        /// </summary>
        private static string ApplyUserValue(
            string shippedLine,
            IReadOnlyDictionary<string, string> userValues)
        {
            if (shippedLine == null) return null;

            var match = SettingPattern.Match(shippedLine.TrimEnd());
            if (!match.Success) return shippedLine;

            var key = match.Groups["key"].Value;
            if (!userValues.TryGetValue(key, out var userValue)) return shippedLine;

            var indent = match.Groups["indent"].Value;
            var comment = GetInlineComment(match.Groups["value"].Value);
            return $"{indent}{key}={userValue}{comment}";
        }

        /// <summary>
        /// Drops an inline comment from a value. Mirrors ConfigService so a value round-trips the
        /// same way whether it was read by the merge or by the settings UI.
        /// </summary>
        private static string StripInlineComment(string value)
        {
            var commentIndex = value.IndexOf(InlineCommentMarker, StringComparison.Ordinal);
            return commentIndex > 0 ? value.Substring(0, commentIndex).TrimEnd() : value;
        }

        private static string GetInlineComment(string value)
        {
            var commentIndex = value.IndexOf(InlineCommentMarker, StringComparison.Ordinal);
            return commentIndex > 0 ? value.Substring(commentIndex) : string.Empty;
        }
    }
}
