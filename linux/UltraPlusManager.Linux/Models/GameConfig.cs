using System;
using System.Collections.Generic;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace UltraPlusManager.Linux.Models;

/// <summary>
/// Game configuration metadata from gamedata.json.
/// Matches Windows version structure exactly.
/// </summary>
public class GameConfig
{
    public string? game_name { get; set; }
    public string? full_name { get; set; }
    public string? ue_game_path { get; set; }
    public string? nexus_url { get; set; }
    public string? wiki_url { get; set; }
    public string? note { get; set; }
    public bool gamepass { get; set; }
    public bool no_pak { get; set; }
    public bool no_ue4ss { get; set; }
    public bool install_root_only { get; set; }
    public List<string>? mod_filename_prefixes { get; set; }
    public string? executable_name { get; set; }
    public string? exe_path { get; set; }
    public string? gamepass_exe_path { get; set; }
    public string? install_folder { get; set; }
    public string? gamepass_install_folder { get; set; }
    public string? dlss_dll_path { get; set; }
    public List<GameAddon>? addons { get; set; } = new();

    [JsonConverter(typeof(LaunchOptionsConverter))]
    public LaunchOptions? launch_options { get; set; }

    // Convenience properties for cleaner access
    [JsonIgnore]
    public string? GameName => game_name;
    [JsonIgnore]
    public string? FullName => full_name;
    [JsonIgnore]
    public string? InstallFolder => install_folder;
}

/// <summary>
/// Launch options for a game (dx11/dx12 support).
/// </summary>
public class LaunchOptions
{
    public bool? dx11 { get; set; }
    public bool? dx12 { get; set; }
}

/// <summary>
/// Custom converter to handle launch_options being either a string or an object.
/// </summary>
public class LaunchOptionsConverter : JsonConverter<LaunchOptions>
{
    public override LaunchOptions? Read(ref Utf8JsonReader reader, Type typeToConvert, JsonSerializerOptions options)
    {
        if (reader.TokenType == JsonTokenType.String)
            return null;
        
        return JsonSerializer.Deserialize<LaunchOptions>(ref reader, options);
    }

    public override void Write(Utf8JsonWriter writer, LaunchOptions? value, JsonSerializerOptions options)
    {
        JsonSerializer.Serialize(writer, value, options);
    }
}

/// <summary>
/// Addon configuration for a game.
/// </summary>
public class GameAddon
{
    public string? Name { get; set; }
    public string? FileName { get; set; }
    public string? Description { get; set; }
}
