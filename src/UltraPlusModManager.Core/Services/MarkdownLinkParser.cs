using System;
using System.Collections.Generic;
using System.Text.RegularExpressions;

namespace UltraPlusModManager.Services
{
    /// <summary>A run of note text, either plain or carrying a link target.</summary>
    public readonly struct MarkdownTextSegment
    {
        public MarkdownTextSegment(string text, string linkUrl = null)
        {
            Text = text ?? string.Empty;
            LinkUrl = linkUrl;
        }

        public string Text { get; }

        /// <summary>Absolute link target, or null when the segment is plain text.</summary>
        public string LinkUrl { get; }

        public bool IsLink => !string.IsNullOrEmpty(LinkUrl);
    }

    /// <summary>
    /// Splits inline markdown links out of otherwise plain text so they can be rendered as real
    /// hyperlink inlines. Game notes only ever use inline links, so block-level markdown
    /// (headings, lists, tables) is intentionally out of scope.
    /// </summary>
    public static class MarkdownLinkParser
    {
        // [label](url) - the label may be empty, the target runs to the closing parenthesis.
        private static readonly Regex InlineLinkPattern = new(
            @"\[(?<label>[^\]]*)\]\((?<url>[^)\s]+)\)",
            RegexOptions.Compiled);

        /// <summary>
        /// Returns the text split into ordered plain and link segments. Links whose target is not
        /// an absolute http(s) URL are kept as plain text so nothing becomes silently unclickable
        /// while still reading correctly.
        /// </summary>
        public static IReadOnlyList<MarkdownTextSegment> Parse(string text)
        {
            var segments = new List<MarkdownTextSegment>();
            if (string.IsNullOrEmpty(text)) return segments;

            var plainTextStart = 0;
            foreach (Match match in InlineLinkPattern.Matches(text))
            {
                var label = match.Groups["label"].Value;
                var url = match.Groups["url"].Value;

                if (!IsSupportedLink(url) || label.Length == 0) continue;

                AppendPlainText(segments, text, plainTextStart, match.Index);
                segments.Add(new MarkdownTextSegment(label, url));
                plainTextStart = match.Index + match.Length;
            }

            AppendPlainText(segments, text, plainTextStart, text.Length);
            return segments;
        }

        private static void AppendPlainText(
            List<MarkdownTextSegment> segments,
            string text,
            int start,
            int end)
        {
            if (end <= start) return;

            segments.Add(new MarkdownTextSegment(text[start..end]));
        }

        private static bool IsSupportedLink(string url) =>
            Uri.TryCreate(url, UriKind.Absolute, out var uri)
            && (uri.Scheme == Uri.UriSchemeHttp || uri.Scheme == Uri.UriSchemeHttps);
    }
}
