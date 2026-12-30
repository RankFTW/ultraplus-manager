using System;

namespace UltraPlusManager.Linux.Services;

/// <summary>
/// The shipped "uplus_defaults" preset is shown to users as "uplus_recommended" - this maps
/// between the on-disk storage name and the display name. Ported from the Windows app.
/// </summary>
public static class PresetNameAlias
{
    public const string DefaultsStorageName = "uplus_defaults";
    public const string RecommendedDisplayName = "uplus_recommended";

    public static string ToDisplayName(string presetName) =>
        string.Equals(presetName, DefaultsStorageName, StringComparison.OrdinalIgnoreCase)
            ? RecommendedDisplayName
            : presetName;

    public static string ToStorageName(string presetName) =>
        string.Equals(presetName, RecommendedDisplayName, StringComparison.OrdinalIgnoreCase)
            ? DefaultsStorageName
            : presetName;

    public static bool IsReservedBuiltInName(string presetName) =>
        string.Equals(presetName, DefaultsStorageName, StringComparison.OrdinalIgnoreCase) ||
        string.Equals(presetName, RecommendedDisplayName, StringComparison.OrdinalIgnoreCase);
}
