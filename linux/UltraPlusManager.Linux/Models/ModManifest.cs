using System.Collections.Generic;

namespace UltraPlusManager.Linux.Models;

/// <summary>
/// Represents the mod manifest downloaded from CloudFront (mods_manifest.json).
/// Contains a list of all available mod files for all supported games.
/// </summary>
public class ModManifest
{
    /// <summary>
    /// List of all available mod files in the manifest.
    /// </summary>
    public List<ModFileEntry> files { get; set; } = new();
}
