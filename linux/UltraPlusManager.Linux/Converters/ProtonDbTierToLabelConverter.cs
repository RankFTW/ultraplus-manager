using System;
using System.Globalization;
using Avalonia.Data.Converters;

namespace UltraPlusManager.Linux.Converters;

/// <summary>
/// Converts a ProtonDB compatibility tier string to its display label for the badge
/// (e.g. "platinum" -> "Platinum").
/// </summary>
public class ProtonDbTierToLabelConverter : IValueConverter
{
    public static readonly ProtonDbTierToLabelConverter Instance = new();

    public object? Convert(object? value, Type targetType, object? parameter, CultureInfo culture)
    {
        var tier = value as string;
        if (string.IsNullOrEmpty(tier))
            return string.Empty;

        return char.ToUpperInvariant(tier[0]) + tier.Substring(1).ToLowerInvariant();
    }

    public object? ConvertBack(object? value, Type targetType, object? parameter, CultureInfo culture)
    {
        throw new NotImplementedException();
    }
}
