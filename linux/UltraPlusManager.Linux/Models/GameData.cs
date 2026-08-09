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

    /// <summary>
    /// Alias/search-term names per game key, used to match an installed directory
    /// whose actual name differs from the configured install_folder (e.g. regional
    /// or re-released builds). Matches the Windows build's GameSearchTerms.
    /// </summary>
    [JsonPropertyName("GameSearchTerms")]
    public Dictionary<string, string[]> GameSearchTerms { get; set; } = new();
}
