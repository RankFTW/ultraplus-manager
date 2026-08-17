namespace UltraPlusModManager.Services
{
    /// <summary>
    /// Service for managing description overrides for UltraPlus settings.
    /// Provides loading, caching, and retrieval of description overrides from
    /// cloud-hosted or embedded resources.
    /// </summary>
    public interface IDescriptionOverrideService
    {
        /// <summary>
        /// Gets the description override for a setting key.
        /// Returns null if no override exists, if the override is marked as ignored
        /// (starts with '!'), or if the override value is empty/whitespace.
        /// </summary>
        /// <param name="settingKey">The setting key to look up</param>
        /// <returns>The override description, or null if no valid override exists</returns>
        string? GetOverride(string settingKey);

        /// <summary>
        /// Checks if an override exists for the given key (regardless of ignore marker).
        /// </summary>
        /// <param name="settingKey">The setting key to check</param>
        /// <returns>True if an override entry exists for the key</returns>
        bool HasOverride(string settingKey);

        /// <summary>
        /// Reloads overrides from the local cache or embedded resource.
        /// Call this after downloading a new version of the overrides file.
        /// </summary>
        void Reload();

        /// <summary>
        /// Gets the source of the currently loaded overrides.
        /// Returns "Cache" if loaded from local cache, "Embedded" if loaded from
        /// embedded resource, or "Empty" if no overrides are loaded.
        /// </summary>
        string DataSource { get; }
    }
}
