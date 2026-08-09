using System.Collections.Generic;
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
}
