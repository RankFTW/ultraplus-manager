using System;
using System.Linq;
using System.Threading.Tasks;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Documents;
using UltraPlusModManager.Models;
using UltraPlusModManager.Services;

namespace UltraPlusModManager.Views
{
    /// <summary>
    /// Tells the user that a game needs its third-party mod enabler installed before Ultra+ can
    /// load, shows where the file belongs, and offers to open the download link from the game note.
    /// </summary>
    public static class ModEnablerNoticeDialog
    {
        public static async Task ShowAsync(Game game, XamlRoot xamlRoot)
        {
            if (game == null || xamlRoot == null) return;

            var downloadUri = GetDownloadUri(game);
            var dialog = new ContentDialog
            {
                Title = "Mod Enabler Required",
                Content = BuildContent(game),
                CloseButtonText = "OK",
                XamlRoot = xamlRoot
            };

            if (downloadUri != null)
            {
                dialog.PrimaryButtonText = "Open Download Page";
                dialog.DefaultButton = ContentDialogButton.Primary;
            }

            var result = await dialog.ShowAsync();
            if (result == ContentDialogResult.Primary && downloadUri != null)
            {
                await Windows.System.Launcher.LaunchUriAsync(downloadUri);
            }
        }

        private static FrameworkElement BuildContent(Game game)
        {
            var panel = new StackPanel { Spacing = 8 };

            panel.Children.Add(new TextBlock
            {
                Text = $"{game.DisplayName} needs a mod enabler installed in the game folder before " +
                       "Ultra+ can load. Install it, then reselect the game.",
                TextWrapping = TextWrapping.Wrap
            });

            var expectedPath = GamePathService.GetExpectedModEnablerPath(game);
            panel.Children.Add(new TextBlock
            {
                // The resolved path is the most useful part, but fall back to the configured
                // relative path so the user still knows which file is missing.
                Text = $"Missing file: {expectedPath ?? game.Config.mod_enabler_path}",
                TextWrapping = TextWrapping.Wrap,
                IsTextSelectionEnabled = true,
                FontFamily = new Microsoft.UI.Xaml.Media.FontFamily("Consolas"),
                Opacity = 0.9
            });

            var note = game.Config?.note;
            if (!string.IsNullOrWhiteSpace(note))
            {
                panel.Children.Add(BuildNoteText(note));
            }

            return panel;
        }

        /// <summary>
        /// Renders the note as real hyperlink inlines. RichTextBlock is used rather than
        /// MarkdownTextBlock because Hyperlink.NavigateUri opens the browser without extra wiring.
        /// </summary>
        private static RichTextBlock BuildNoteText(string note)
        {
            var paragraph = new Paragraph();
            foreach (var segment in MarkdownLinkParser.Parse(note))
            {
                if (!segment.IsLink)
                {
                    paragraph.Inlines.Add(new Run { Text = segment.Text });
                    continue;
                }

                var link = new Hyperlink { NavigateUri = new Uri(segment.LinkUrl) };
                link.Inlines.Add(new Run { Text = segment.Text });
                paragraph.Inlines.Add(link);
            }

            var noteText = new RichTextBlock { TextWrapping = TextWrapping.Wrap };
            noteText.Blocks.Add(paragraph);
            return noteText;
        }

        /// <summary>
        /// Prefers the first link in the game note, since that points at the enabler itself, and
        /// falls back to the game's Nexus page.
        /// </summary>
        private static Uri GetDownloadUri(Game game)
        {
            var noteLink = MarkdownLinkParser.Parse(game.Config?.note)
                .FirstOrDefault(segment => segment.IsLink);
            if (noteLink.IsLink && Uri.TryCreate(noteLink.LinkUrl, UriKind.Absolute, out var noteUri))
            {
                return noteUri;
            }

            return Uri.TryCreate(game.NexusUrl, UriKind.Absolute, out var nexusUri) ? nexusUri : null;
        }
    }
}
