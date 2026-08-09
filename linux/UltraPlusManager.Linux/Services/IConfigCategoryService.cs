using System.Collections.Generic;
using System.Threading.Tasks;
using UltraPlusManager.Linux.Models;

namespace UltraPlusManager.Linux.Services;

/// <summary>
/// Groups config settings into named display categories (Lighting, Reflections, etc.)
/// based on the UI category map data.
/// </summary>
public interface IConfigCategoryService
{
    /// <summary>
    /// Groups the given settings into categories, in category-map order, with any
    /// settings not covered by the map collected into a trailing "Other" group.
    /// </summary>
    List<ConfigCategoryGroup> CategorizeSettings(IReadOnlyList<ConfigSetting> settings);

    /// <summary>
    /// Downloads the latest ui_categories.json from CloudFront, caches it
    /// locally, and reloads the in-memory category map. Returns false (leaving the
    /// existing cache/embedded data in place) on any network or validation failure.
    /// </summary>
    Task<bool> SyncFromCloudAsync();
}
