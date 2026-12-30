using Microsoft.UI.Xaml.Data;
using System;

namespace UltraPlusModManager.Converters
{
    public class NumericRangeConverter : IValueConverter
    {
        public object Convert(object value, Type targetType, object parameter, string language)
        {
            if (value is Models.ConfigSetting setting &&
                string.Equals(setting.Type, "numeric", StringComparison.OrdinalIgnoreCase))
            {
                return setting.DisplayOptions;
            }
            return Array.Empty<string>();
        }

        public object ConvertBack(object value, Type targetType, object parameter, string language)
        {
            throw new NotImplementedException();
        }
    }
}
