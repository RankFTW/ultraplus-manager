namespace UltraPlusManager.Linux.Models;

/// <summary>
/// Describes a single UE4SS release asset (the downloadable build zip).
/// </summary>
public class UE4SSReleaseAsset
{
    public string FileName { get; set; } = string.Empty;
    public string DownloadUrl { get; set; } = string.Empty;
    public long Size { get; set; }
}

/// <summary>
/// Result of updating UE4SS for a single game.
/// </summary>
public class UE4SSUpdateResult
{
    public bool Success { get; set; }
    public string? GameDisplayName { get; set; }
    public string? Message { get; set; }
}

/// <summary>
/// Persisted record of the most recently downloaded UE4SS build, used to avoid
/// re-downloading the same release zip.
/// </summary>
public class UE4SSCacheInfo
{
    public string? FileName { get; set; }
}
