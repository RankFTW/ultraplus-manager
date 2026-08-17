using System.Collections.Generic;
using System.Threading.Tasks;
using UltraPlusManager.Linux.Models;

namespace UltraPlusManager.Linux.Services;

/// <summary>
/// Service for sharing and importing configuration presets via short codes,
/// backed by the same API the Windows build uses.
/// </summary>
public interface IPresetSharingService
{
    /// <summary>
    /// Uploads the given settings as a shareable preset and returns its code.
    /// </summary>
    Task<string> SharePresetAsync(List<ConfigSetting> settings, string gameName);

    /// <summary>
    /// Downloads the settings for a previously shared preset code.
    /// </summary>
    Task<Dictionary<string, string>> ImportPresetAsync(string code);
}
