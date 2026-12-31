using System;
using System.IO;

namespace UltraPlusManager.Linux.Services;

/// <summary>
/// Determines where an addon archive's entries should be placed on disk based on
/// file extension: .pak/.ucas/.utoc/.sig go into the game's ~mods folder, .asi and
/// .addon64 (ReShade addon) files go next to the game executable, and .archive/.xl
/// (RED Engine resource and ArchiveXL definition files, used by CET games like
/// Cyberpunk 2077) go into bin/x64/archive/pc/mod. Upstream doesn't recognize
/// .archive/.xl at all - without this,
/// Cyberpunk 2077's "Ultra Skin" addon (a .archive file) can never install: every entry in
/// its zip fails IsSupportedAddonFile, so InstallAddonAsync ends up with 0 files and reports
/// failure. This affects the real Windows app too, not just this Linux port.
/// </summary>
public static class AddonFilePlacement
{
    public static bool IsPakFile(string archivePath) =>
        archivePath.EndsWith(".pak", StringComparison.OrdinalIgnoreCase) ||
        archivePath.EndsWith(".ucas", StringComparison.OrdinalIgnoreCase) ||
        archivePath.EndsWith(".sig", StringComparison.OrdinalIgnoreCase) ||
        archivePath.EndsWith(".utoc", StringComparison.OrdinalIgnoreCase);

    public static bool IsAsiFile(string archivePath) =>
        archivePath.EndsWith(".asi", StringComparison.OrdinalIgnoreCase);

    public static bool IsReShadeAddonFile(string archivePath) =>
        archivePath.EndsWith(".addon64", StringComparison.OrdinalIgnoreCase);

    public static bool IsRedArchiveFile(string archivePath) =>
        archivePath.EndsWith(".archive", StringComparison.OrdinalIgnoreCase) ||
        archivePath.EndsWith(".xl", StringComparison.OrdinalIgnoreCase);

    public static bool IsSupportedAddonFile(string archivePath) =>
        IsPakFile(archivePath) || IsAsiFile(archivePath) || IsReShadeAddonFile(archivePath) || IsRedArchiveFile(archivePath);

    public static string? ResolveDestinationPath(
        string archivePath,
        string? pakTargetDirectory,
        string? executableDirectory,
        string? redArchiveModsDirectory = null)
    {
        var fileName = Path.GetFileName(archivePath);
        if (string.IsNullOrEmpty(fileName))
            return null;

        if (IsAsiFile(archivePath) || IsReShadeAddonFile(archivePath))
        {
            return string.IsNullOrEmpty(executableDirectory)
                ? null
                : Path.Combine(executableDirectory, fileName);
        }

        if (IsRedArchiveFile(archivePath))
        {
            return string.IsNullOrEmpty(redArchiveModsDirectory)
                ? null
                : Path.Combine(redArchiveModsDirectory, fileName);
        }

        if (IsPakFile(archivePath))
        {
            return string.IsNullOrEmpty(pakTargetDirectory)
                ? null
                : Path.Combine(pakTargetDirectory, fileName);
        }

        return null;
    }
}
