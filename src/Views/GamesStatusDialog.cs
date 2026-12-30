#nullable enable
using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Microsoft.UI.Text;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media;
using UltraPlusModManager.Services;
using Windows.UI;

namespace UltraPlusModManager.Views
{
    /// <summary>
    /// Native WinUI 3 Supported Games status table dialog replacing the per-click WebView2 popup.
    /// </summary>
    public static class GamesStatusDialog
    {
        public static async Task ShowAsync(IReadOnlyList<GamesTableEntry> entries, XamlRoot xamlRoot)
        {
            var allEntries = entries ?? Array.Empty<GamesTableEntry>();

            var searchBox = new TextBox
            {
                PlaceholderText = "Filter games or notes...",
                Margin = new Thickness(0, 0, 0, 10)
            };

            var countText = new TextBlock
            {
                Text = $"{allEntries.Count} games",
                Opacity = 0.75,
                VerticalAlignment = VerticalAlignment.Center,
                Margin = new Thickness(8, 0, 0, 10)
            };

            var searchRow = new Grid();
            searchRow.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            searchRow.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            Grid.SetColumn(searchBox, 0);
            Grid.SetColumn(countText, 1);
            searchRow.Children.Add(searchBox);
            searchRow.Children.Add(countText);

            var headerBorder = new Border
            {
                Background = new SolidColorBrush(Color.FromArgb(255, 140, 85, 244)),
                CornerRadius = new CornerRadius(6, 6, 0, 0),
                Padding = new Thickness(12, 8, 12, 8),
                Child = CreateRowGrid(
                    new TextBlock { Text = "Game", FontWeight = FontWeights.SemiBold, Foreground = new SolidColorBrush(Microsoft.UI.Colors.White) },
                    new TextBlock { Text = "Status", FontWeight = FontWeights.SemiBold, HorizontalAlignment = HorizontalAlignment.Center, Foreground = new SolidColorBrush(Microsoft.UI.Colors.White) },
                    new TextBlock { Text = "Nexus", FontWeight = FontWeights.SemiBold, HorizontalAlignment = HorizontalAlignment.Center, Foreground = new SolidColorBrush(Microsoft.UI.Colors.White) },
                    new TextBlock { Text = "Wiki", FontWeight = FontWeights.SemiBold, HorizontalAlignment = HorizontalAlignment.Center, Foreground = new SolidColorBrush(Microsoft.UI.Colors.White) },
                    new TextBlock { Text = "Notes", FontWeight = FontWeights.SemiBold, Foreground = new SolidColorBrush(Microsoft.UI.Colors.White) })
            };

            var rowsPanel = new StackPanel();
            void PopulateRows(string query)
            {
                rowsPanel.Children.Clear();
                var trimmed = query?.Trim() ?? string.Empty;
                var filtered = string.IsNullOrEmpty(trimmed)
                    ? allEntries
                    : allEntries.Where(e =>
                        e.Game.Contains(trimmed, StringComparison.OrdinalIgnoreCase) ||
                        e.Notes.Contains(trimmed, StringComparison.OrdinalIgnoreCase) ||
                        e.Status.Contains(trimmed, StringComparison.OrdinalIgnoreCase)).ToList();

                countText.Text = string.IsNullOrEmpty(trimmed)
                    ? $"{allEntries.Count} games"
                    : $"{filtered.Count} of {allEntries.Count}";

                foreach (var entry in filtered)
                {
                    rowsPanel.Children.Add(CreateEntryRow(entry));
                }
            }

            PopulateRows(string.Empty);
            searchBox.TextChanged += (_, _) => PopulateRows(searchBox.Text);

            var scrollViewer = new ScrollViewer
            {
                Content = rowsPanel,
                VerticalScrollBarVisibility = ScrollBarVisibility.Auto
            };

            var availableWidth = xamlRoot.Size.Width > 0 ? xamlRoot.Size.Width - 64 : 960;
            var availableHeight = xamlRoot.Size.Height > 0 ? xamlRoot.Size.Height - 120 : 720;
            var dialogWidth = Math.Clamp(availableWidth, 560, 1040);
            var listHeight = Math.Clamp(availableHeight - 160, 260, 620);

            scrollViewer.Height = listHeight;

            var layout = new Grid { Width = dialogWidth - 48 };
            layout.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            layout.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            layout.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });

            Grid.SetRow(searchRow, 0);
            Grid.SetRow(headerBorder, 1);
            Grid.SetRow(scrollViewer, 2);
            layout.Children.Add(searchRow);
            layout.Children.Add(headerBorder);
            layout.Children.Add(scrollViewer);

            var dialog = new ContentDialog
            {
                Title = "U+ Supported Games Status",
                Content = layout,
                CloseButtonText = "Close",
                XamlRoot = xamlRoot
            };
            dialog.Resources["ContentDialogMaxWidth"] = dialogWidth;
            dialog.Resources["ContentDialogMaxHeight"] = Math.Clamp(availableHeight, 400, 820);

            await dialog.ShowAsync();
        }

        private static FrameworkElement CreateEntryRow(GamesTableEntry entry)
        {
            var gameText = new TextBlock
            {
                Text = entry.Game,
                TextWrapping = TextWrapping.Wrap,
                VerticalAlignment = VerticalAlignment.Center
            };
            var statusText = new TextBlock
            {
                Text = entry.Status,
                HorizontalAlignment = HorizontalAlignment.Center,
                VerticalAlignment = VerticalAlignment.Center
            };
            var nexusCell = CreateLinkCell(entry.NexusText, entry.NexusUrl);
            var wikiCell = CreateLinkCell(entry.WikiText, entry.WikiUrl);
            var notesText = new TextBlock
            {
                Text = entry.Notes,
                TextWrapping = TextWrapping.Wrap,
                Opacity = 0.85,
                VerticalAlignment = VerticalAlignment.Center
            };

            var dividerBrush = Application.Current?.Resources.TryGetValue("DividerStrokeColorDefaultBrush", out var res) == true && res is Brush brush
                ? brush
                : new SolidColorBrush(Color.FromArgb(40, 128, 128, 128));

            return new Border
            {
                BorderBrush = dividerBrush,
                BorderThickness = new Thickness(0, 0, 0, 1),
                Padding = new Thickness(12, 6, 12, 6),
                Child = CreateRowGrid(gameText, statusText, nexusCell, wikiCell, notesText)
            };
        }

        private static FrameworkElement CreateLinkCell(string text, string? url)
        {
            if (!string.IsNullOrEmpty(url) && Uri.TryCreate(url, UriKind.Absolute, out var uri))
            {
                return new HyperlinkButton
                {
                    Content = string.IsNullOrEmpty(text) ? "Open" : text,
                    NavigateUri = uri,
                    Padding = new Thickness(4, 2, 4, 2),
                    HorizontalAlignment = HorizontalAlignment.Center,
                    VerticalAlignment = VerticalAlignment.Center
                };
            }

            return new TextBlock
            {
                Text = text,
                HorizontalAlignment = HorizontalAlignment.Center,
                VerticalAlignment = VerticalAlignment.Center
            };
        }

        private static Grid CreateRowGrid(
            FrameworkElement col0, FrameworkElement col1, FrameworkElement col2, FrameworkElement col3, FrameworkElement col4)
        {
            var grid = new Grid { ColumnSpacing = 8 };
            grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(2.2, GridUnitType.Star) });
            grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(60) });
            grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(64) });
            grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(64) });
            grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(2.0, GridUnitType.Star) });

            Grid.SetColumn(col0, 0);
            Grid.SetColumn(col1, 1);
            Grid.SetColumn(col2, 2);
            Grid.SetColumn(col3, 3);
            Grid.SetColumn(col4, 4);

            grid.Children.Add(col0);
            grid.Children.Add(col1);
            grid.Children.Add(col2);
            grid.Children.Add(col3);
            grid.Children.Add(col4);
            return grid;
        }
    }
}
