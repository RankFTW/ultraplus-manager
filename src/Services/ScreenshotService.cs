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

namespace UltraPlusModManager.Services
{
    public class ScreenshotService
    {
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
            var rootGrid = new Grid { Width = 450, Height = compactElement.Height };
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
            var panel = new StackPanel();
            
            var title = new TextBlock 
            { 
                Text = $"{gameName} - Ultra+ Configuration", 
                FontSize = 16, 
                FontWeight = Microsoft.UI.Text.FontWeights.SemiBold, 
                Margin = new Thickness(0, 0, 0, 15),
                HorizontalAlignment = HorizontalAlignment.Center,
                Foreground = (SolidColorBrush)Microsoft.UI.Xaml.Application.Current.Resources["TextFillColorPrimaryBrush"]
            };
            panel.Children.Add(title);
            
            foreach (var setting in settings)
            {
                var settingBorder = new Border
                {
                    Background = (SolidColorBrush)Microsoft.UI.Xaml.Application.Current.Resources["LayerFillColorDefaultBrush"],
                    CornerRadius = new Microsoft.UI.Xaml.CornerRadius(4),
                    Padding = new Thickness(10, 8, 10, 8),
                    Margin = new Thickness(0, 0, 0, 6)
                };
                
                var settingGrid = new Grid();
                settingGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(2, GridUnitType.Star) });
                settingGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
                
                var keyText = new TextBlock 
                { 
                    Text = setting.Key, 
                    FontSize = 13, 
                    FontWeight = Microsoft.UI.Text.FontWeights.SemiBold,
                    Foreground = (SolidColorBrush)Microsoft.UI.Xaml.Application.Current.Resources["TextFillColorPrimaryBrush"]
                };
                Grid.SetColumn(keyText, 0);
                
                var valueText = new TextBlock 
                { 
                    Text = setting.Value, 
                    FontSize = 13, 
                    HorizontalAlignment = HorizontalAlignment.Right,
                    Foreground = (SolidColorBrush)Microsoft.UI.Xaml.Application.Current.Resources["TextFillColorSecondaryBrush"]
                };
                Grid.SetColumn(valueText, 1);
                
                settingGrid.Children.Add(keyText);
                settingGrid.Children.Add(valueText);
                settingBorder.Child = settingGrid;
                panel.Children.Add(settingBorder);
            }
            
            var border = new Border 
            { 
                Background = (SolidColorBrush)Microsoft.UI.Xaml.Application.Current.Resources["CardBackgroundFillColorDefaultBrush"],
                CornerRadius = new Microsoft.UI.Xaml.CornerRadius(8),
                Padding = new Thickness(16, 16, 16, 16),
                Width = 450,
                Child = panel
            };
            
            border.Measure(new Windows.Foundation.Size(450, double.PositiveInfinity));
            border.Height = border.DesiredSize.Height;
            border.Arrange(new Windows.Foundation.Rect(0, 0, 450, border.DesiredSize.Height));
            
            return border;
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