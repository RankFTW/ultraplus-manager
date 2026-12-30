using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media;
using Microsoft.UI.Xaml.Media.Imaging;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using UltraPlusModManager.Models;
using UltraPlusModManager.Views;
using Windows.ApplicationModel.DataTransfer;
using Windows.Graphics.Imaging;
using Windows.Storage.Streams;
using Windows.UI;

namespace UltraPlusModManager.Services
{
    public class ScreenshotService
    {
        private const double CompactColumnWidth = 418;
        private const double CompactColumnSpacing = 16;
        private const double CompactScreenshotMaxHeight = 1600;
        private const double CompactScreenshotPadding = 16;

        public async Task CaptureElementToClipboard(FrameworkElement element)
        {
            var renderTargetBitmap = new RenderTargetBitmap();
            await renderTargetBitmap.RenderAsync(element).AsTask();

            var pixelBuffer = await renderTargetBitmap.GetPixelsAsync().AsTask();
            using var softwareBitmap = SoftwareBitmap.CreateCopyFromBuffer(
                pixelBuffer,
                BitmapPixelFormat.Bgra8,
                renderTargetBitmap.PixelWidth,
                renderTargetBitmap.PixelHeight);

            using var stream = await ConvertSoftwareBitmapToStream(softwareBitmap);
            var dataPackage = new DataPackage();
            dataPackage.SetBitmap(RandomAccessStreamReference.CreateFromStream(stream));

            Clipboard.SetContent(dataPackage);
            // Flush synchronously copies the bitmap into the Windows clipboard so the image
            // stays available after the stream is disposed and after the app exits.
            Clipboard.Flush();
        }

        public async Task CaptureCompactConfigToClipboard(IEnumerable<ConfigSetting> settings, string gameName)
        {
            var compactElement = CreateCompactConfigElement(settings, gameName);

            var mainWindow = App.MainWindow ?? throw new InvalidOperationException("Main window is not available.");
            var rootGrid = new Grid
            {
                Width = compactElement.Width,
                Height = compactElement.Height,
                Background = CreateBrush(24, 25, 28)
            };
            rootGrid.Children.Add(compactElement);

            // Preferred path: host inside MainPage's hidden offscreen layer so MainPage is never
            // detached from MainWindow.Content (which would fire Unloaded and tear down bindings).
            if (mainWindow.Content is MainPage mainPage && mainPage.ScreenshotRenderHost is Panel host)
            {
                host.Children.Add(rootGrid);
                try
                {
                    rootGrid.UpdateLayout();
                    await Task.Delay(100);
                    await CaptureElementToClipboard(compactElement);
                }
                finally
                {
                    host.Children.Remove(rootGrid);
                }
                return;
            }

            // Fallback when MainPage isn't active: swap content safely inside try/finally.
            var originalContent = mainWindow.Content;
            try
            {
                mainWindow.Content = rootGrid;
                rootGrid.UpdateLayout();
                await Task.Delay(200);
                await CaptureElementToClipboard(compactElement);
            }
            finally
            {
                mainWindow.Content = originalContent;
            }
        }

        private Border CreateCompactConfigElement(IEnumerable<ConfigSetting> settings, string gameName)
        {
            // Allocate once per render pass instead of creating a new COM brush per row/cell.
            var canvasBrush = CreateBrush(24, 25, 28);
            var cardBrush = CreateBrush(45, 46, 51);
            var categoryBrush = CreateBrush(48, 44, 60);
            var accentBrush = CreateBrush(151, 126, 240);
            var primaryTextBrush = CreateBrush(244, 244, 245);
            var secondaryTextBrush = CreateBrush(202, 204, 209);

            var title = new TextBlock
            {
                Text = $"{gameName} - Ultra+ Configuration",
                FontSize = 16,
                FontWeight = Microsoft.UI.Text.FontWeights.SemiBold,
                Margin = new Thickness(0, 0, 0, 15),
                HorizontalAlignment = HorizontalAlignment.Center,
                Foreground = primaryTextBrush
            };

            title.Measure(new Windows.Foundation.Size(CompactColumnWidth, double.PositiveInfinity));
            var maximumColumnHeight = CompactScreenshotMaxHeight
                                      - (CompactScreenshotPadding * 2)
                                      - title.DesiredSize.Height;

            var categoryPanels = settings
                .GroupBy(
                    setting => string.IsNullOrWhiteSpace(setting.Category) ? "General" : setting.Category,
                    StringComparer.OrdinalIgnoreCase)
                .Select(category => CreateCategoryPanel(
                    category.Key, category, cardBrush, categoryBrush, accentBrush, primaryTextBrush, secondaryTextBrush))
                .ToList();

            var columns = new List<StackPanel>();
            var currentColumn = CreateCompactColumn();
            columns.Add(currentColumn);
            var currentColumnHeight = 0d;

            foreach (var categoryPanel in categoryPanels)
            {
                categoryPanel.Measure(new Windows.Foundation.Size(CompactColumnWidth, double.PositiveInfinity));
                var categoryHeight = categoryPanel.DesiredSize.Height;

                if (currentColumn.Children.Count > 0 && currentColumnHeight + categoryHeight > maximumColumnHeight)
                {
                    currentColumn = CreateCompactColumn();
                    columns.Add(currentColumn);
                    currentColumnHeight = 0;
                }

                currentColumn.Children.Add(categoryPanel);
                currentColumnHeight += categoryHeight;
            }

            var columnGrid = new Grid { ColumnSpacing = CompactColumnSpacing };
            for (var index = 0; index < columns.Count; index++)
            {
                columnGrid.ColumnDefinitions.Add(new ColumnDefinition
                {
                    Width = new GridLength(CompactColumnWidth)
                });
                Grid.SetColumn(columns[index], index);
                columnGrid.Children.Add(columns[index]);
            }

            var panel = new StackPanel();
            panel.Children.Add(title);
            panel.Children.Add(columnGrid);

            var screenshotWidth = (CompactScreenshotPadding * 2)
                                  + (columns.Count * CompactColumnWidth)
                                  + ((columns.Count - 1) * CompactColumnSpacing);

            var border = new Border
            {
                Background = canvasBrush,
                CornerRadius = new CornerRadius(8),
                Padding = new Thickness(CompactScreenshotPadding),
                Width = screenshotWidth,
                Child = panel
            };

            border.Measure(new Windows.Foundation.Size(screenshotWidth, CompactScreenshotMaxHeight));
            border.Height = border.DesiredSize.Height;
            border.Arrange(new Windows.Foundation.Rect(0, 0, screenshotWidth, border.DesiredSize.Height));

            return border;
        }

        private static StackPanel CreateCompactColumn() => new() { Width = CompactColumnWidth };

        private static StackPanel CreateCategoryPanel(
            string categoryName,
            IEnumerable<ConfigSetting> settings,
            SolidColorBrush cardBrush,
            SolidColorBrush categoryBrush,
            SolidColorBrush accentBrush,
            SolidColorBrush primaryTextBrush,
            SolidColorBrush secondaryTextBrush)
        {
            var panel = new StackPanel { Margin = new Thickness(0, 0, 0, 10) };
            panel.Children.Add(new Border
            {
                Background = categoryBrush,
                BorderBrush = accentBrush,
                BorderThickness = new Thickness(3, 0, 0, 0),
                CornerRadius = new CornerRadius(4),
                Padding = new Thickness(9, 6, 9, 6),
                Margin = new Thickness(0, 0, 0, 6),
                Child = new TextBlock
                {
                    Text = categoryName,
                    FontSize = 14,
                    FontWeight = Microsoft.UI.Text.FontWeights.Bold,
                    Foreground = primaryTextBrush
                }
            });

            foreach (var setting in settings)
            {
                panel.Children.Add(CreateSettingBorder(setting, cardBrush, primaryTextBrush, secondaryTextBrush));
            }

            return panel;
        }

        private static Border CreateSettingBorder(
            ConfigSetting setting,
            SolidColorBrush cardBrush,
            SolidColorBrush primaryTextBrush,
            SolidColorBrush secondaryTextBrush)
        {
            var settingGrid = new Grid();
            settingGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(2, GridUnitType.Star) });
            settingGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });

            var keyText = new TextBlock
            {
                Text = setting.DisplayName,
                FontSize = 13,
                FontWeight = Microsoft.UI.Text.FontWeights.SemiBold,
                Foreground = primaryTextBrush
            };

            var valueText = new TextBlock
            {
                Text = setting.Value,
                FontSize = 13,
                HorizontalAlignment = HorizontalAlignment.Right,
                Foreground = secondaryTextBrush
            };
            Grid.SetColumn(valueText, 1);

            settingGrid.Children.Add(keyText);
            settingGrid.Children.Add(valueText);

            return new Border
            {
                Background = cardBrush,
                CornerRadius = new CornerRadius(4),
                Padding = new Thickness(10, 8, 10, 8),
                Margin = new Thickness(0, 0, 0, 5),
                Child = settingGrid
            };
        }

        private static SolidColorBrush CreateBrush(byte red, byte green, byte blue) =>
            new(Color.FromArgb(255, red, green, blue));

        private static async Task<InMemoryRandomAccessStream> ConvertSoftwareBitmapToStream(SoftwareBitmap softwareBitmap)
        {
            var stream = new InMemoryRandomAccessStream();
            var encoder = await BitmapEncoder.CreateAsync(BitmapEncoder.PngEncoderId, stream).AsTask();
            encoder.SetSoftwareBitmap(softwareBitmap);
            await encoder.FlushAsync().AsTask();
            stream.Seek(0);
            return stream;
        }
    }
}
