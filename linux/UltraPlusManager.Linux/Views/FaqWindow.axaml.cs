using System.Collections.Generic;
using System.Diagnostics;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Layout;
using Avalonia.Media;
using UltraPlusManager.Linux.Models;
using UltraPlusManager.Linux.Services;

namespace UltraPlusManager.Linux.Views;

/// <summary>
/// Read-only FAQ dialog. Answers render inline markdown links ([label](url)) as
/// clickable, underlined text that opens the URL in the default browser.
/// </summary>
public partial class FaqWindow : Window
{
    public FaqWindow()
    {
        InitializeComponent();
    }

    public static void Show(Window owner, IReadOnlyList<FaqEntry> entries)
    {
        var dialog = new FaqWindow();
        dialog.Populate(entries);
        dialog.Show(owner);
    }

    private void Populate(IReadOnlyList<FaqEntry> entries)
    {
        foreach (var entry in entries)
        {
            var questionText = new TextBlock
            {
                Text = entry.Question,
                FontWeight = FontWeight.SemiBold,
                FontSize = 14,
                TextWrapping = Avalonia.Media.TextWrapping.Wrap
            };

            var segments = MarkdownLinkParser.Parse(entry.Answer);
            var hasLink = false;
            foreach (var segment in segments)
            {
                if (segment.IsLink) { hasLink = true; break; }
            }

            // Common case (no links): a single wrapping TextBlock. WrapPanel children don't
            // get width-constrained, so per-segment TextBlocks inside one would just overflow
            // instead of wrapping - only worth it once there's an actual link to make clickable.
            Control answerControl;
            if (!hasLink)
            {
                answerControl = new TextBlock
                {
                    Text = entry.Answer,
                    Opacity = 0.85,
                    TextWrapping = Avalonia.Media.TextWrapping.Wrap
                };
            }
            else
            {
                var answerPanel = new WrapPanel { Orientation = Orientation.Horizontal };
                foreach (var segment in segments)
                {
                    if (segment.IsLink)
                    {
                        var link = new TextBlock
                        {
                            Text = segment.Text,
                            Foreground = new SolidColorBrush(Color.Parse("#8C55F4")),
                            TextDecorations = Avalonia.Media.TextDecorations.Underline,
                            Cursor = new Cursor(StandardCursorType.Hand),
                            Opacity = 0.9
                        };
                        var url = segment.LinkUrl!;
                        link.PointerPressed += (_, _) => OpenUrl(url);
                        answerPanel.Children.Add(link);
                    }
                    else
                    {
                        answerPanel.Children.Add(new TextBlock { Text = segment.Text, Opacity = 0.85 });
                    }
                }
                answerControl = answerPanel;
            }

            EntriesPanel.Children.Add(new StackPanel
            {
                Spacing = 4,
                Children = { questionText, answerControl }
            });
        }
    }

    private static void OpenUrl(string url)
    {
        try
        {
            Process.Start(new ProcessStartInfo { FileName = url, UseShellExecute = true });
        }
        catch
        {
            // Best-effort; nothing meaningful to recover from if the shell can't open a URL.
        }
    }
}
