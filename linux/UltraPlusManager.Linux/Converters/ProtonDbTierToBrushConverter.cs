using System;
using System.Globalization;
using Avalonia.Data.Converters;
using Avalonia.Media;

namespace UltraPlusManager.Linux.Converters;

/// <summary>
/// Converts a ProtonDB compatibility tier string ("native", "platinum", "gold",
/// "silver", "bronze", "borked", "pending") to the brush used for its badge,
/// matching the familiar medal-tier colors ProtonDB itself uses.
/// </summary>
public class ProtonDbTierToBrushConverter : IValueConverter
{
    public static readonly ProtonDbTierToBrushConverter Instance = new();

    // Darker variants of the familiar medal colors, chosen so white badge text stays
    // readable on every tier without needing a second (text color) converter.
    private static readonly IBrush Platinum = new SolidColorBrush(Color.Parse("#7C93AD"));
    private static readonly IBrush Gold = new SolidColorBrush(Color.Parse("#B8860B"));
    private static readonly IBrush Silver = new SolidColorBrush(Color.Parse("#8C8C8C"));
    private static readonly IBrush Bronze = new SolidColorBrush(Color.Parse("#8B5A2B"));
    private static readonly IBrush Native = new SolidColorBrush(Color.Parse("#3E8E41"));
    private static readonly IBrush Borked = new SolidColorBrush(Color.Parse("#C0392B"));
    private static readonly IBrush Unknown = new SolidColorBrush(Color.Parse("#6E6E6E"));

    public object? Convert(object? value, Type targetType, object? parameter, CultureInfo culture)
    {
        var tier = (value as string)?.Trim().ToLowerInvariant();
        return tier switch
        {
            "platinum" => Platinum,
            "gold" => Gold,
            "silver" => Silver,
            "bronze" => Bronze,
            "native" => Native,
            "borked" => Borked,
            _ => Unknown
        };
    }

    public object? ConvertBack(object? value, Type targetType, object? parameter, CultureInfo culture)
    {
        throw new NotImplementedException();
    }
}
