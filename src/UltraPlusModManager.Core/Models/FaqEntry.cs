namespace UltraPlusModManager.Models
{
    /// <summary>
    /// A single frequently-asked-question entry: a question and its answer.
    /// Loaded from the updatable FAQ data file (faq.json) or the embedded fallback.
    /// </summary>
    public class FaqEntry
    {
        public string Question { get; set; } = "";
        public string Answer { get; set; } = "";
    }
}
