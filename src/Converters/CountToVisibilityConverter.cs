using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Data;
using System;

namespace UltraPlusModManager.Converters
{
    public class CountToVisibilityConverter : IValueConverter
    {
        public object Convert(object value, Type targetType, object parameter, string language)
        {
            if (value is int count)
            {
                var isVisible = count > 0;
                if (parameter?.ToString() == "inverse")
                    isVisible = !isVisible;
                return isVisible ? Visibility.Visible : Visibility.Collapsed;
            }
            return Visibility.Collapsed;
        }

        public object ConvertBack(object value, Type targetType, object parameter, string language)
        {
            throw new NotImplementedException();
        }
    }
}