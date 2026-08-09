namespace UltraPlusManager.Linux.Services;

/// <summary>
/// Provides friendlier display names for raw config setting keys.
/// </summary>
public interface ISettingNameOverrideService
{
    /// <summary>
    /// Returns the friendly display name for a setting key, or the key itself
    /// when no override exists.
    /// </summary>
    string GetDisplayName(string settingKey);
}
