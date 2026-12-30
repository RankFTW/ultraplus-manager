#nullable enable
using System;
using System.Text.RegularExpressions;
using Microsoft.UI.Text;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Documents;
using Microsoft.UI.Xaml.Media;
using UltraPlusModManager.Services;

namespace UltraPlusModManager.Controls
{
    /// <summary>
    /// Native WinUI 3 Markdown renderer for changelogs and short formatted notices, replacing
    /// CommunityToolkit.Labs.WinUI.Controls.MarkdownTextBlock (and its Markdig/HtmlAgilityPack deps).
    /// Supports headings (#, ##, ###), bullet lists (-, *), horizontal rules, bold (**text**),
    /// inline code (`code`), and http(s) markdown links ([label](url)).
    /// </summary>
    public static class MarkdownBlockRenderer
    {
        private static readonly Regex InlineEmphasisPattern = new(
            @"(\*\*(?<bold>[^*\r\n]+)\*\*|`(?<code>[^`\r\n]+)`)",
            RegexOptions.Compiled);

        public static FrameworkElement Create(string? markdown)
        {
            var richText = new RichTextBlock
            {
                TextWrapping = TextWrapping.Wrap,
                IsTextSelectionEnabled = true
            };

            if (string.IsNullOrWhiteSpace(markdown))
                return richText;

            var lines = markdown.Replace("\r\n", "\n").Split('\n');
            foreach (var rawLine in lines)
            {
                var line = rawLine.TrimEnd();
                if (string.IsNullOrWhiteSpace(line))
                    continue;

                var trimmed = line.TrimStart();
                var paragraph = new Paragraph();

                if (trimmed.StartsWith("### ", StringComparison.Ordinal))
                {
                    paragraph.Margin = new Thickness(0, 10, 0, 3);
                    paragraph.FontSize = 15;
                    paragraph.FontWeight = FontWeights.SemiBold;
                    AppendFormattedInlines(paragraph.Inlines, trimmed.Substring(4).Trim());
                }
                else if (trimmed.StartsWith("## ", StringComparison.Ordinal))
                {
                    paragraph.Margin = new Thickness(0, 12, 0, 4);
                    paragraph.FontSize = 17;
                    paragraph.FontWeight = FontWeights.Bold;
                    AppendFormattedInlines(paragraph.Inlines, trimmed.Substring(3).Trim());
                }
                else if (trimmed.StartsWith("# ", StringComparison.Ordinal))
                {
                    paragraph.Margin = new Thickness(0, 14, 0, 6);
                    paragraph.FontSize = 20;
                    paragraph.FontWeight = FontWeights.Bold;
                    AppendFormattedInlines(paragraph.Inlines, trimmed.Substring(2).Trim());
                }
                else if (trimmed is "---" or "***" or "___")
                {
                    paragraph.Margin = new Thickness(0, 6, 0, 6);
                    paragraph.Inlines.Add(new Run { Text = "────────────────────────────────" });
                }
                else if (trimmed.StartsWith("- ", StringComparison.Ordinal) ||
                         trimmed.StartsWith("* ", StringComparison.Ordinal))
                {
                    var leadingSpaces = line.Length - trimmed.Length;
                    var indent = 12 + Math.Min(leadingSpaces, 8) * 6;
                    paragraph.Margin = new Thickness(indent, 2, 0, 2);
                    paragraph.Inlines.Add(new Run { Text = "• " });
                    AppendFormattedInlines(paragraph.Inlines, trimmed.Substring(2).Trim());
                }
                else
                {
                    paragraph.Margin = new Thickness(0, 3, 0, 3);
                    AppendFormattedInlines(paragraph.Inlines, trimmed);
                }

                richText.Blocks.Add(paragraph);
            }

            return richText;
        }

        private static void AppendFormattedInlines(InlineCollection inlines, string text)
        {
            foreach (var segment in MarkdownLinkParser.Parse(text))
            {
                if (segment.IsLink && Uri.TryCreate(segment.LinkUrl, UriKind.Absolute, out var uri))
                {
                    var link = new Hyperlink { NavigateUri = uri };
                    link.Inlines.Add(new Run { Text = segment.Text });
                    inlines.Add(link);
                }
                else
                {
                    AppendInlineEmphasis(inlines, segment.Text);
                }
            }
        }

        private static void AppendInlineEmphasis(InlineCollection inlines, string text)
        {
            var lastIndex = 0;
            foreach (Match match in InlineEmphasisPattern.Matches(text))
            {
                if (match.Index > lastIndex)
                {
                    inlines.Add(new Run { Text = text.Substring(lastIndex, match.Index - lastIndex) });
                }

                if (match.Groups["bold"].Success)
                {
                    inlines.Add(new Run
                    {
                        Text = match.Groups["bold"].Value,
                        FontWeight = FontWeights.SemiBold
                    });
                }
                else if (match.Groups["code"].Success)
                {
                    inlines.Add(new Run
                    {
                        Text = match.Groups["code"].Value,
                        FontFamily = new FontFamily("Consolas")
                    });
                }

                lastIndex = match.Index + match.Length;
            }

            if (lastIndex < text.Length)
            {
                inlines.Add(new Run { Text = text.Substring(lastIndex) });
            }
        }
    }
}
