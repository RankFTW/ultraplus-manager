using System.Collections.Generic;
using System.Text.Json.Serialization;

namespace UltraPlusManager.Linux.Models;

/// <summary>
/// Root structure for gamedata.json.
/// </summary>
public class GameData
{
    [JsonPropertyName("Version")]
    public string Version { get; set; } = string.Empty;

    [JsonPropertyName("SupportedGames")]
    public Dictionary<string, GameConfig> SupportedGames { get; set; } = new();
}
