#nullable enable

namespace UltraPlusModManager.Models
{
    public sealed record PerformanceCostRow(
        string SettingKey,
        string Low,
        string Medium,
        string High,
        string VeryHigh);
}
