using System.Collections.Generic;
using UltraPlusManager.Linux.Models;

namespace UltraPlusManager.Linux.Services;

/// <summary>
/// Fills in games installed via Heroic Games Launcher (Epic via bundled Legendary, and GOG)
/// that Steam/Lutris detection didn't find.
///
/// UNVERIFIED: built from Heroic's documented config layout, not tested against a real
/// installation (Heroic isn't installed on the dev machine this was written on). If games
/// aren't being found, check the console log this service writes - it logs which config
/// files it looked for and whether they parsed, which is the fastest way to tell whether
/// Heroic's on-disk format has drifted from what's implemented here.
/// </summary>
public interface IHeroicDetectionService
{
    /// <summary>
    /// For every game in <paramref name="games"/> not already marked installed, tries to
    /// match it against an installed Heroic (Epic/GOG) entry by name and fills in
    /// Path/IsInstalled/Platform/HasUltraPlus if found. No-op if Heroic isn't installed.
    /// </summary>
    void FillInInstalledGames(List<Game> games, GameData gameData);
}
