using System.Threading.Tasks;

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

    /// <summary>
    /// Downloads the latest name_overrides.json from CloudFront, caches it
    /// locally, and reloads the in-memory overrides. Returns false (leaving the
    /// existing cache/embedded data in place) on any network or validation failure.
    /// </summary>
    Task<bool> SyncFromCloudAsync();
}
