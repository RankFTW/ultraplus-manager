namespace UltraPlusManager.Linux.Models;

/// <summary>
/// Represents a single mod file entry in the mod manifest.
/// Contains metadata about a downloadable mod file.
/// </summary>
public class ModFileEntry
{
    /// <summary>
    /// The filename of the mod (e.g., "GameName Ultra v1.2.3.zip").
    /// </summary>
    public string filename { get; set; } = string.Empty;

    /// <summary>
    /// The full URL to download the mod from CloudFront.
    /// </summary>
    public string url { get; set; } = string.Empty;

    /// <summary>
    /// The size of the mod file in bytes.
    /// </summary>
    public long size { get; set; }

    /// <summary>
    /// SHA256 hash of the file for integrity verification.
    /// </summary>
    public string sha256 { get; set; } = string.Empty;

    /// <summary>
    /// ISO 8601 timestamp of when the file was last updated (e.g., "2024-01-15T10:30:00Z").
    /// </summary>
    public string updated { get; set; } = string.Empty;

    /// <summary>
    /// Optional description of the mod file.
    /// </summary>
    public string? description { get; set; }
}
