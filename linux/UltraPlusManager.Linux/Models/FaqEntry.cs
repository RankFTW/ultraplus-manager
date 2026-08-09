namespace UltraPlusManager.Linux.Models;

/// <summary>
/// A single frequently-asked-question entry: a question and its answer.
/// Loaded from the embedded FAQ data file, or a local cache override if present.
/// </summary>
public class FaqEntry
{
    public string Question { get; set; } = string.Empty;
    public string Answer { get; set; } = string.Empty;
}
