using System;
using System.Globalization;

namespace UltraPlusModManager.Services
{
    public static class SettingHighlightPolicy
    {
        public static int NormalizeDuration(int seconds) => seconds switch
        {
            -1 or 5 or 10 or 30 or 60 or 120 => seconds,
            _ => 30
        };

        public static bool DiffersFromDefault(string value, string defaultValue)
        {
            if (value == null || string.IsNullOrWhiteSpace(defaultValue)) return false;
            if (double.TryParse(value, NumberStyles.Float, CultureInfo.InvariantCulture, out var current) &&
                double.TryParse(defaultValue, NumberStyles.Float, CultureInfo.InvariantCulture, out var baseline))
                return current != baseline;
            return !string.Equals(value.Trim(), defaultValue.Trim(), StringComparison.OrdinalIgnoreCase);
        }
    }
}