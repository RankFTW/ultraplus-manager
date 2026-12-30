using System;
using System.IO;
using System.Linq;
using UltraPlusManager.Linux.Models;

namespace UltraPlusManager.Linux.Services;

/// <summary>
/// Checks whether the UltraPlus mod is installed at a given game path: UE4SS
/// UltraPlusExtensions, or UltraPlus-named .pak files. Shared by every game-source detector
/// (Steam, Lutris, Heroic, manual overrides) so they don't each reimplement it.
/// </summary>
public static class UltraPlusInstallDetector
{
    public static bool IsInstalled(string gamePath, GameConfig? config)
    {
        if (string.IsNullOrEmpty(gamePath))
            return false;

        var ueGamePath = config?.ue_game_path ?? "";
        var contentPath = Path.Combine(gamePath, ueGamePath);
        var binariesPath = Path.Combine(contentPath, "Binaries");

        string? winFolder = UltraPlusModManager.Services.ExecutableDirectoryLayout.GetDirectory(
            gamePath, config?.executable_directory);
        var isGenericConfig = config?.mod_filename_prefixes?.FirstOrDefault() is string prefix &&
            (string.Equals(prefix, UltraPlusModManager.Services.UnsupportedGameLayout.ModPrefix, StringComparison.OrdinalIgnoreCase) ||
             string.Equals(prefix, UltraPlusModManager.Services.UnsupportedGameLayout.UE4ModPrefix, StringComparison.OrdinalIgnoreCase));
        if (winFolder == null && isGenericConfig && !string.IsNullOrWhiteSpace(config?.exe_path))
        {
            var exeFullPath = Path.Combine(gamePath, config.exe_path.Replace('\\', Path.DirectorySeparatorChar));
            var exeDir = Path.GetDirectoryName(exeFullPath);
            if (!string.IsNullOrEmpty(exeDir) && Directory.Exists(exeDir))
                winFolder = exeDir;
        }
        if (winFolder == null && Directory.Exists(binariesPath))
        {
            try
            {
                winFolder = Directory.GetDirectories(binariesPath, "Win*").FirstOrDefault();
            }
            catch { }
        }

        if (winFolder != null)
        {
            var ue4ssExtensionsPath = Path.Combine(winFolder, "ue4ss", "Mods", "UltraPlusExtensions");
            if (Directory.Exists(ue4ssExtensionsPath))
                return true;
        }

        var paksPath = Path.Combine(contentPath, "Content", "Paks", "~mods");
        if (Directory.Exists(paksPath) && HasUltraPlusPak(paksPath))
            return true;

        var mainPaksPath = Path.Combine(contentPath, "Content", "Paks");
        if (Directory.Exists(mainPaksPath) && HasUltraPlusPak(mainPaksPath))
            return true;

        return false;
    }

    private static bool HasUltraPlusPak(string dir)
    {
        try
        {
            return Directory.GetFiles(dir, "*.pak")
                .Any(f => Path.GetFileName(f).Contains("UltraPlus", StringComparison.OrdinalIgnoreCase));
        }
        catch
        {
            return false;
        }
    }
}
