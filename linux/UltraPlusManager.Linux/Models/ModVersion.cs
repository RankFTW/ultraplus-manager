using System;

namespace UltraPlusManager.Linux.Models;

/// <summary>
/// Represents a specific version of a mod available for download.
/// Used by ModVersionService to track available mod versions from the cloud manifest.
/// </summary>
public class ModVersion
{
    /// <summary>
    /// The game key this mod version is for (e.g., "GameName").
    /// </summary>
    public string GameKey { get; set; } = string.Empty;

    /// <summary>
    /// The filename of the mod ZIP file (e.g., "GameName Ultra v1.2.3.zip").
    /// </summary>
    public string FileName { get; set; } = string.Empty;

    /// <summary>
    /// The full URL to download the mod from CloudFront.
    /// </summary>
    public string DownloadUrl { get; set; } = string.Empty;

    /// <summary>
    /// When the mod file was last modified/updated.
    /// </summary>
    public DateTime LastModified { get; set; }

    /// <summary>
    /// The size of the mod file in bytes.
    /// </summary>
    public long Size { get; set; }

    /// <summary>
    /// The extracted version string (e.g., "1.2.3").
    /// Extracted from the filename pattern "GameName Ultra v1.2.3.zip".
    /// </summary>
    public string Version { get; set; } = string.Empty;

    /// <summary>
    /// Optional description of the mod version.
    /// </summary>
    public string? Description { get; set; }
}
