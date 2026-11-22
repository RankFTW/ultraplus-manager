using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using UltraPlusManager.Linux.Models;
using UltraPlusModManager.Services;

namespace UltraPlusManager.Linux.Services;

/// <summary>
/// Manages the optional per-game addons declared in gamedata.json: fetching
/// available versions, installing/uninstalling, and tracking install state.
/// </summary>
public interface IAddonService
{
    /// <summary>
    /// Returns the game's configured addons enriched with install/version state.
    /// </summary>
    Task<List<GameAddon>> GetAddonsAsync(Game game);

    /// <summary>
    /// Downloads and installs the latest version of an addon for a game, reporting download
    /// and then extraction progress. Cancelling rolls the install back and returns false.
    /// </summary>
    Task<bool> InstallAddonAsync(
        Game game,
        GameAddon addon,
        IProgress<ArchiveTransferProgress>? progress = null,
        CancellationToken cancellationToken = default);

    /// <summary>
    /// Removes a previously installed addon's tracked files.
    /// </summary>
    Task<bool> UninstallAddonAsync(Game game, GameAddon addon);
}
