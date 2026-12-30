using System;
using System.Globalization;
using Avalonia.Data.Converters;
using Avalonia.Media;

namespace UltraPlusManager.Linux.Converters;

/// <summary>
/// Highlights recently changed or non-default config rows with an accent border.
/// </summary>
public sealed class HighlightBorderBrushConverter : IValueConverter
{
    private static readonly SolidColorBrush HighlightedBrush = new(Color.Parse("#8C55F4"));
    private static readonly SolidColorBrush DefaultBrush = new(Colors.Transparent);

    public object Convert(object? value, Type targetType, object? parameter, CultureInfo culture) =>
        value is true ? HighlightedBrush : DefaultBrush;

    public object ConvertBack(object? value, Type targetType, object? parameter, CultureInfo culture) =>
        throw new NotSupportedException();
}
