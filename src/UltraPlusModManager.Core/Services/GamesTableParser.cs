#nullable enable
using System;
using System.Collections.Generic;
using System.Net;
using System.Text.RegularExpressions;

namespace UltraPlusModManager.Services
{
    public sealed record GamesTableEntry(
        string Game,
        string Status,
        string NexusText,
        string? NexusUrl,
        string WikiText,
        string? WikiUrl,
        string Notes)
    {
        public bool HasNexusUrl => !string.IsNullOrEmpty(NexusUrl);
        public bool HasNexusPlainText => !HasNexusUrl && !string.IsNullOrEmpty(NexusText);
        public bool HasWikiUrl => !string.IsNullOrEmpty(WikiUrl);
        public bool HasWikiPlainText => !HasWikiUrl && !string.IsNullOrEmpty(WikiText);
    }

    /// <summary>
    /// Parses the static 5-column GAMES_TABLE.html file into structured entries so it can be
    /// rendered natively without WebView2.
    /// </summary>
    public static class GamesTableParser
    {
        private static readonly Regex RowPattern = new(
            @"<tr\b[^>]*>(?<cells>.*?)</tr>",
            RegexOptions.Compiled | RegexOptions.IgnoreCase | RegexOptions.Singleline);

        private static readonly Regex CellPattern = new(
            @"<td\b[^>]*>(?<content>.*?)</td>",
            RegexOptions.Compiled | RegexOptions.IgnoreCase | RegexOptions.Singleline);

        private static readonly Regex AnchorPattern = new(
            @"<a\b[^>]*\bhref\s*=\s*(?:""(?<href>[^""]*)""|'(?<href>[^']*)')[^>]*>(?<label>.*?)</a>",
            RegexOptions.Compiled | RegexOptions.IgnoreCase | RegexOptions.Singleline);

        private static readonly Regex StripTagsPattern = new(
            @"<[^>]+>",
            RegexOptions.Compiled);

        public static IReadOnlyList<GamesTableEntry> Parse(string? html)
        {
            var entries = new List<GamesTableEntry>();
            if (string.IsNullOrWhiteSpace(html)) return entries;

            foreach (Match rowMatch in RowPattern.Matches(html))
            {
                var cellMatches = CellPattern.Matches(rowMatch.Groups["cells"].Value);
                if (cellMatches.Count < 5) continue;

                var game = CleanText(cellMatches[0].Groups["content"].Value);
                if (string.IsNullOrEmpty(game)) continue;

                var status = CleanText(cellMatches[1].Groups["content"].Value);
                var (nexusText, nexusUrl) = ParseCellLink(cellMatches[2].Groups["content"].Value);
                var (wikiText, wikiUrl) = ParseCellLink(cellMatches[3].Groups["content"].Value);
                var notes = CleanText(cellMatches[4].Groups["content"].Value);

                entries.Add(new GamesTableEntry(game, status, nexusText, nexusUrl, wikiText, wikiUrl, notes));
            }

            return entries;
        }

        private static (string Text, string? Url) ParseCellLink(string rawCell)
        {
            var anchor = AnchorPattern.Match(rawCell);
            if (!anchor.Success)
            {
                return (CleanText(rawCell), null);
            }

            var label = CleanText(anchor.Groups["label"].Value);
            var href = WebUtility.HtmlDecode(anchor.Groups["href"].Value).Trim();
            if (Uri.TryCreate(href, UriKind.Absolute, out var uri) &&
                (uri.Scheme == Uri.UriSchemeHttp || uri.Scheme == Uri.UriSchemeHttps))
            {
                return (string.IsNullOrEmpty(label) ? href : label, uri.AbsoluteUri);
            }

            return (label, null);
        }

        private static string CleanText(string raw)
        {
            if (string.IsNullOrEmpty(raw)) return string.Empty;
            var stripped = StripTagsPattern.Replace(raw, string.Empty);
            return WebUtility.HtmlDecode(stripped).Trim();
        }
    }
}
