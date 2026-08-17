using System.Collections.Generic;
using System.Threading.Tasks;
using UltraPlusManager.Linux.Models;

namespace UltraPlusManager.Linux.Services;

/// <summary>
/// Loads the frequently-asked-questions content for the FAQ dialog.
/// </summary>
public interface IFaqService
{
    /// <summary>
    /// Returns the FAQ entries in display order. Never returns null.
    /// </summary>
    IReadOnlyList<FaqEntry> GetEntries();

    /// <summary>
    /// Downloads the latest faq.json from CloudFront, caches it locally, and
    /// reloads the in-memory entries. Returns false (leaving the existing
    /// cache/embedded data in place) on any network or validation failure.
    /// </summary>
    Task<bool> SyncFromCloudAsync();
}
