using System.Threading.Tasks;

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

    /// <summary>
    /// Downloads the latest description_overrides.json from CloudFront, caches it
    /// locally, and reloads the in-memory overrides. Returns false (leaving the
    /// existing cache/embedded data in place) on any network or validation failure.
    /// </summary>
    Task<bool> SyncFromCloudAsync();
}
