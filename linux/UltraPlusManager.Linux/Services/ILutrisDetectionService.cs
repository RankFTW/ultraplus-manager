using System.Collections.Generic;
using UltraPlusManager.Linux.Models;

namespace UltraPlusManager.Linux.Services;

/// <summary>
/// Fills in games installed via Lutris (native Linux installs, Wine/Proton prefixes, and
/// Lutris's own GOG/Epic/itch.io "service" integrations) that Steam detection didn't find.
/// </summary>
public interface ILutrisDetectionService
{
    /// <summary>
    /// For every game in <paramref name="games"/> not already marked installed, tries to
    /// match it against an installed Lutris entry by name and fills in Path/IsInstalled/
    /// Platform/HasUltraPlus if found. Games already installed (via manual override or
    /// Steam) are left untouched. No-op if Lutris isn't installed or has no database.
    /// </summary>
    void FillInInstalledGames(List<Game> games, GameData gameData);
}
