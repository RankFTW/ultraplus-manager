using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Data;
using System;

namespace UltraPlusModManager.Converters
{
    public class TypeToVisibilityConverter : IValueConverter
    {
        public object Convert(object value, Type targetType, object parameter, string language)
        {
            var type = value as string;
            var expectedType = parameter as string;
            
            if (string.IsNullOrEmpty(type))
                return expectedType == "enum" ? Visibility.Visible : Visibility.Collapsed;
                
            return type == expectedType ? Visibility.Visible : Visibility.Collapsed;
        }

        public object ConvertBack(object value, Type targetType, object parameter, string language)
        {
            throw new NotImplementedException();
        }
    }
}