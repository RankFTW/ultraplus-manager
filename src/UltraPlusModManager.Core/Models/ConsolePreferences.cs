#nullable enable
using System.Text.Json.Serialization;

namespace UltraPlusModManager.Models;

public sealed class ConsolePreferences
{
    [JsonRequired]
    public bool Enabled { get; set; }

    // Null means only the enabled state is managed; shipped key behavior is untouched.
    [JsonRequired]
    public string[]? Keys { get; set; }
}