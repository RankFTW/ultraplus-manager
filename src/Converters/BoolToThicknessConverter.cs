using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Data;
using System;

namespace UltraPlusModManager.Converters
{
    public class BoolToThicknessConverter : IValueConverter
    {
        public object Convert(object value, Type targetType, object parameter, string language)
        {
            var isCollapsed = value is bool b && b;
            return isCollapsed ? new Thickness(0) : new Thickness(0, 0, 0, 10);
        }

        public object ConvertBack(object value, Type targetType, object parameter, string language)
        {
            throw new NotImplementedException();
        }
    }
}
