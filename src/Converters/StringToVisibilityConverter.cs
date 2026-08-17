using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Data;
using System;

namespace UltraPlusModManager.Converters
{
    /// <summary>
    /// Returns Visible when the bound string has content, Collapsed when it is null or empty.
    /// </summary>
    public class StringToVisibilityConverter : IValueConverter
    {
        public object Convert(object value, Type targetType, object parameter, string language)
        {
            return string.IsNullOrEmpty(value as string) ? Visibility.Collapsed : Visibility.Visible;
        }

        public object ConvertBack(object value, Type targetType, object parameter, string language)
        {
            throw new NotImplementedException();
        }
    }
}
