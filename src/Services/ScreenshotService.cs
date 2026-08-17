using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media;
using Microsoft.UI.Xaml.Media.Imaging;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Windows.Graphics.Imaging;
using Windows.Storage.Streams;
using Windows.ApplicationModel.DataTransfer;
using UltraPlusModManager.Models;
using System;
using Windows.UI;

namespace UltraPlusModManager.Services
{
    public class ScreenshotService
    {
        private const double CompactColumnWidth = 418;
        private const double CompactColumnSpacing = 16;
        private const double CompactScreenshotMaxHeight = 1600;
        private const double CompactScreenshotPadding = 16;

        private static SolidColorBrush CompactCanvasBrush => CreateBrush(24, 25, 28);
        private static SolidColorBrush CompactCardBrush => CreateBrush(45, 46, 51);
        private static SolidColorBrush CompactCategoryBrush => CreateBrush(48, 44, 60);
        private static SolidColorBrush CompactAccentBrush => CreateBrush(151, 126, 240);
        private static SolidColorBrush CompactPrimaryTextBrush => CreateBrush(244, 244, 245);
        private static SolidColorBrush CompactSecondaryTextBrush => CreateBrush(202, 204, 209);

        public async Task CaptureElementToClipboard(FrameworkElement element)
        {
            var renderTargetBitmap = new RenderTargetBitmap();
            await renderTargetBitmap.RenderAsync(element).AsTask();

            var pixelBuffer = await renderTargetBitmap.GetPixelsAsync().AsTask();
            var softwareBitmap = SoftwareBitmap.CreateCopyFromBuffer(
                pixelBuffer,
                BitmapPixelFormat.Bgra8,
                renderTargetBitmap.PixelWidth,
                renderTargetBitmap.PixelHeight);

            var dataPackage = new DataPackage();
            dataPackage.SetBitmap(RandomAccessStreamReference.CreateFromStream(
                await ConvertSoftwareBitmapToStream(softwareBitmap)));
            
            Clipboard.SetContent(dataPackage);
        }
        
        public async Task CaptureCompactConfigToClipboard(IEnumerable<ConfigSetting> settings, string gameName)
        {
            var compactElement = CreateCompactConfigElement(settings, gameName);
            
            var mainWindow = (Microsoft.UI.Xaml.Window)App.MainWindow;
            var rootGrid = new Grid
            {
                Width = compactElement.Width,
                Height = compactElement.Height,
                Background = CompactCanvasBrush
            };
            rootGrid.Children.Add(compactElement);
            
            var originalContent = mainWindow.Content;
            mainWindow.Content = rootGrid;
            
            rootGrid.UpdateLayout();
            await Task.Delay(200);
            
            try
            {
                await CaptureElementToClipboard(compactElement);
            }
            finally
            {
                mainWindow.Content = originalContent;
            }
        }
        
        private Border CreateCompactConfigElement(IEnumerable<ConfigSetting> settings, string gameName)
        {
            var title = new TextBlock 
            { 
                Text = $"{gameName} - Ultra+ Configuration", 
                FontSize = 16, 
                FontWeight = Microsoft.UI.Text.FontWeights.SemiBold, 
                Margin = new Thickness(0, 0, 0, 15),
                HorizontalAlignment = HorizontalAlignment.Center,
                Foreground = CompactPrimaryTextBrush
            };

            title.Measure(new Windows.Foundation.Size(CompactColumnWidth, double.PositiveInfinity));
            var maximumColumnHeight = CompactScreenshotMaxHeight
                                      - (CompactScreenshotPadding * 2)
                                      - title.DesiredSize.Height;

            var categoryPanels = settings
                .GroupBy(
                    setting => string.IsNullOrWhiteSpace(setting.Category) ? "General" : setting.Category,
                    StringComparer.OrdinalIgnoreCase)
                .Select(category => CreateCategoryPanel(category.Key, category))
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
                Background = CompactCanvasBrush,
                CornerRadius = new Microsoft.UI.Xaml.CornerRadius(8),
                Padding = new Thickness(CompactScreenshotPadding),
                Width = screenshotWidth,
                Child = panel
            };
            
            border.Measure(new Windows.Foundation.Size(screenshotWidth, CompactScreenshotMaxHeight));
            border.Height = border.DesiredSize.Height;
            border.Arrange(new Windows.Foundation.Rect(0, 0, screenshotWidth, border.DesiredSize.Height));
            
            return border;
        }

        private static StackPanel CreateCompactColumn()
        {
            return new StackPanel { Width = CompactColumnWidth };
        }

        private StackPanel CreateCategoryPanel(string categoryName, IEnumerable<ConfigSetting> settings)
        {
            var panel = new StackPanel { Margin = new Thickness(0, 0, 0, 10) };
            panel.Children.Add(new Border
            {
                Background = CompactCategoryBrush,
                BorderBrush = CompactAccentBrush,
                BorderThickness = new Thickness(3, 0, 0, 0),
                CornerRadius = new CornerRadius(4),
                Padding = new Thickness(9, 6, 9, 6),
                Margin = new Thickness(0, 0, 0, 6),
                Child = new TextBlock
                {
                    Text = categoryName,
                    FontSize = 14,
                    FontWeight = Microsoft.UI.Text.FontWeights.Bold,
                    Foreground = CompactPrimaryTextBrush
                }
            });

            foreach (var setting in settings)
            {
                panel.Children.Add(CreateSettingBorder(setting));
            }

            return panel;
        }

        private Border CreateSettingBorder(ConfigSetting setting)
        {
            var settingGrid = new Grid();
            settingGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(2, GridUnitType.Star) });
            settingGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });

            var keyText = new TextBlock
            {
                Text = setting.DisplayName,
                FontSize = 13,
                FontWeight = Microsoft.UI.Text.FontWeights.SemiBold,
                Foreground = CompactPrimaryTextBrush
            };

            var valueText = new TextBlock
            {
                Text = setting.Value,
                FontSize = 13,
                HorizontalAlignment = HorizontalAlignment.Right,
                Foreground = CompactSecondaryTextBrush
            };
            Grid.SetColumn(valueText, 1);

            settingGrid.Children.Add(keyText);
            settingGrid.Children.Add(valueText);

            return new Border
            {
                Background = CompactCardBrush,
                CornerRadius = new Microsoft.UI.Xaml.CornerRadius(4),
                Padding = new Thickness(10, 8, 10, 8),
                Margin = new Thickness(0, 0, 0, 5),
                Child = settingGrid
            };
        }

        private static SolidColorBrush CreateBrush(byte red, byte green, byte blue)
        {
            return new SolidColorBrush(Color.FromArgb(255, red, green, blue));
        }

        private async Task<IRandomAccessStream> ConvertSoftwareBitmapToStream(SoftwareBitmap softwareBitmap)
        {
            var stream = new InMemoryRandomAccessStream();
            var encoder = await BitmapEncoder.CreateAsync(BitmapEncoder.PngEncoderId, stream).AsTask();
            encoder.SetSoftwareBitmap(softwareBitmap);
            await encoder.FlushAsync().AsTask();
            return stream;
        }
    }
}