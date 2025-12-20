using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Data;
using System;

namespace UltraPlusModManager.Converters
{
    public class IsAdvancedToVisibilityConverter : IValueConverter
    {
        private static bool _advancedHeaderShown = false;
        
        public object Convert(object value, Type targetType, object parameter, string language)
        {
            var isAdvanced = value is bool b && b;
            
            // Handle header visibility - show for first advanced setting regardless of collapsed state
            if (parameter?.ToString() == "header")
            {
                if (isAdvanced && !_advancedHeaderShown)
                {
                    _advancedHeaderShown = true;
                    return Visibility.Visible;
                }
                return Visibility.Collapsed;
            }
            
            return Visibility.Visible;
        }

        public object ConvertBack(object value, Type targetType, object parameter, string language)
        {
            throw new NotImplementedException();
        }
        
        public static void Reset()
        {
            _advancedHeaderShown = false;
        }
    }
}