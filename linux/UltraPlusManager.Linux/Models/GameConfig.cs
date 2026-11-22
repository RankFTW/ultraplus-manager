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
    public string? launch_script { get; set; }
    public string? executable_directory { get; set; }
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
/// Addon configuration for a game, enriched at runtime with install/version state
/// by AddonService (Name/FileName/Description come from gamedata.json; the rest
/// is populated when the addon list is loaded for the selected game).
/// </summary>
public class GameAddon
{
    public string? Name { get; set; }
    public string? FileName { get; set; }
    public string? Description { get; set; }

    /// <summary>Whether this addon is currently installed for the selected game.</summary>
    public bool IsInstalled { get; set; }

    /// <summary>The version currently installed, if any.</summary>
    public string? InstalledVersion { get; set; }

    /// <summary>The latest version available from the addon manifest, if any.</summary>
    public string? AvailableVersion { get; set; }

    /// <summary>Whether AvailableVersion is newer than InstalledVersion.</summary>
    public bool HasVersionMismatch
    {
        get
        {
            if (!IsInstalled || string.IsNullOrEmpty(AvailableVersion))
                return false;
            return IsNewerVersion(AvailableVersion, InstalledVersion);
        }
    }

    private static bool IsNewerVersion(string available, string? installed)
    {
        if (string.IsNullOrEmpty(installed))
            return true;

        var availableParts = available.TrimStart('v').Split('_');
        var installedParts = installed.TrimStart('v').Split('_');
        if (availableParts[0] != installedParts[0])
            return true;
        if (installedParts.Length == 1)
            return false;
        if (availableParts.Length == 1)
            return true;

        return string.Compare(availableParts[1], installedParts[1], StringComparison.OrdinalIgnoreCase) > 0;
    }
}
