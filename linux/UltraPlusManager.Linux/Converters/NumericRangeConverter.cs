using System;
using System.Collections.Generic;
using System.Globalization;
using Avalonia.Data.Converters;
using UltraPlusManager.Linux.Models;

namespace UltraPlusManager.Linux.Converters;

/// <summary>
/// Converts a ConfigSetting with numeric range (Min/Max/Step) to a list of string values.
/// Used to populate ComboBox items for numeric settings.
/// </summary>
public class NumericRangeConverter : IValueConverter
{
    public static readonly NumericRangeConverter Instance = new();

    public object? Convert(object? value, Type targetType, object? parameter, CultureInfo culture)
    {
        if (value is ConfigSetting setting && 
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
                
                // Determine decimal places based on step
                var decimalPlaces = Math.Max(0, -(int)Math.Floor(Math.Log10(setting.Step.Value))) + 1;
                var rounded = Math.Round(i, decimalPlaces);
                var str = rounded.ToString(CultureInfo.InvariantCulture);
                if (str.Contains('.')) str = str.TrimEnd('0').TrimEnd('.');
                
                // Avoid duplicates
                if (!values.Contains(str))
                {
                    values.Add(str);
                }
            }
            return values;
        }
        return new List<string>();
    }

    public object? ConvertBack(object? value, Type targetType, object? parameter, CultureInfo culture)
    {
        throw new NotImplementedException();
    }
}

/// <summary>
/// Returns true if the setting should show a dropdown (has Options or is numeric with range).
/// </summary>
public class HasOptionsConverter : IValueConverter
{
    public static readonly HasOptionsConverter Instance = new();

    public object? Convert(object? value, Type targetType, object? parameter, CultureInfo culture)
    {
        if (value is ConfigSetting setting)
        {
            // Has explicit options
            if (setting.Options != null && setting.Options.Length > 0)
                return true;
            
            // Is numeric with range
            if (setting.Type == "numeric" && setting.Min.HasValue && setting.Max.HasValue && setting.Step.HasValue)
                return true;
        }
        return false;
    }

    public object? ConvertBack(object? value, Type targetType, object? parameter, CultureInfo culture)
    {
        throw new NotImplementedException();
    }
}

/// <summary>
/// Returns the appropriate items source for a setting's ComboBox.
/// Uses Options if available, otherwise generates numeric range.
/// </summary>
public class SettingOptionsConverter : IValueConverter
{
    public static readonly SettingOptionsConverter Instance = new();

    public object? Convert(object? value, Type targetType, object? parameter, CultureInfo culture)
    {
        if (value is ConfigSetting setting)
        {
            // Use explicit options if available
            if (setting.Options != null && setting.Options.Length > 0)
                return setting.Options;
            
            // Generate numeric range
            if (setting.Type == "numeric" && setting.Min.HasValue && setting.Max.HasValue && setting.Step.HasValue)
            {
                return NumericRangeConverter.Instance.Convert(setting, targetType, parameter, culture);
            }
        }
        return null;
    }

    public object? ConvertBack(object? value, Type targetType, object? parameter, CultureInfo culture)
    {
        throw new NotImplementedException();
    }
}
