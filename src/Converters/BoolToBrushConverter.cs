using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Data;
using Microsoft.UI.Xaml.Media;
using System;

namespace UltraPlusModManager.Converters
{
    public class BoolToBrushConverter : IValueConverter
    {
        public object Convert(object value, Type targetType, object parameter, string language)
        {
            var shouldHighlight = value is bool b && b;
            return shouldHighlight ? new SolidColorBrush(Windows.UI.Color.FromArgb(255, 140, 85, 244)) : Application.Current.Resources["ButtonBackground"];
        }

        public object ConvertBack(object value, Type targetType, object parameter, string language)
        {
            throw new NotImplementedException();
        }
    }
}
