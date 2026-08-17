using System;
using Microsoft.UI.Xaml.Data;
using Microsoft.UI.Xaml.Media;
using Windows.UI;

namespace UltraPlusModManager.Converters
{
    public class StringToColorConverter : IValueConverter
    {
        public object Convert(object value, Type targetType, object parameter, string language)
        {
            if (value is string colorString && !string.IsNullOrEmpty(colorString))
            {
                try
                {
                    // Remove # if present
                    if (colorString.StartsWith("#"))
                        colorString = colorString.Substring(1);
                    
                    // Parse hex color
                    if (colorString.Length == 6)
                    {
                        var r = System.Convert.ToByte(colorString.Substring(0, 2), 16);
                        var g = System.Convert.ToByte(colorString.Substring(2, 2), 16);
                        var b = System.Convert.ToByte(colorString.Substring(4, 2), 16);
                        
                        return new SolidColorBrush(Color.FromArgb(255, r, g, b));
                    }
                }
                catch { }
            }
            
            return new SolidColorBrush(Color.FromArgb(255, 128, 128, 128));
        }

        public object ConvertBack(object value, Type targetType, object parameter, string language)
        {
            throw new NotImplementedException();
        }
    }
}