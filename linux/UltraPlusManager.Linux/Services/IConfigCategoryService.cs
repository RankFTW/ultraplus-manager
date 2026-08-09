using System.Collections.Generic;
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
}
