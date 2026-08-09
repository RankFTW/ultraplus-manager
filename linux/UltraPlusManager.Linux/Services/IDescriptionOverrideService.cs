namespace UltraPlusManager.Linux.Services;

/// <summary>
/// Provides friendlier descriptions for config setting keys, overriding the raw
/// description parsed from parser_friendly_settings.ini.
/// </summary>
public interface IDescriptionOverrideService
{
    /// <summary>
    /// Returns the description override for a setting key, or null when no valid
    /// override exists (missing, ignored via a leading '!', or blank).
    /// </summary>
    string? GetOverride(string settingKey);
}
