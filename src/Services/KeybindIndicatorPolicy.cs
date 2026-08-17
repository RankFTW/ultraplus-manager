#nullable enable

using System;

namespace UltraPlusModManager.Services
{
    public static class KeybindIndicatorPolicy
    {
        public static bool ShouldShow(string? enableKeybindsValue, string? keybind)
        {
            return string.Equals(enableKeybindsValue?.Trim(), "on", StringComparison.OrdinalIgnoreCase) &&
                   !string.IsNullOrWhiteSpace(keybind);
        }
    }
}