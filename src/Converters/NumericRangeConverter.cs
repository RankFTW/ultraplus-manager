using Microsoft.UI.Xaml.Data;
using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;

namespace UltraPlusModManager.Converters
{
    public class NumericRangeConverter : IValueConverter
    {
        public object Convert(object value, Type targetType, object parameter, string language)
        {
            if (value is Models.ConfigSetting setting && 
                setting.Type == "numeric" && 
                setting.Min.HasValue && 
                setting.Max.HasValue && 
                setting.Step.HasValue)
            {
                var values = new List<string>();
                
                // Always include special values if they're mentioned in the description or default
                if (setting.Min.Value == -1 || setting.DefaultValue == "-1" || 
                    (setting.Description?.Contains("-1") == true))
                {
                    values.Add("-1");
                }
                
                // Include 'game' if it's the default value
                if (setting.DefaultValue == "game")
                {
                    values.Add("game");
                }
                
                var startValue = setting.Min.Value;
                var steps = (int)Math.Round((setting.Max.Value - startValue) / setting.Step.Value) + 1;
                
                for (int idx = 0; idx < steps; idx++)
                {
                    var i = startValue + (idx * setting.Step.Value);
                    
                    if (setting.ValueType == "int")
                    {
                        values.Add(((int)Math.Round(i)).ToString(CultureInfo.InvariantCulture));
                    }
                    else
                    {
                        var decimalPlaces = Math.Max(0, -(int)Math.Floor(Math.Log10(setting.Step.Value))) + 1;
                        var rounded = Math.Round(i, decimalPlaces);
                        var str = rounded.ToString(CultureInfo.InvariantCulture);
                        if (str.Contains(".")) str = str.TrimEnd('0').TrimEnd('.');
                        values.Add(str);
                    }
                }
                return values;
            }
            return new List<string>();
        }

        public object ConvertBack(object value, Type targetType, object parameter, string language)
        {
            throw new NotImplementedException();
        }
    }
}