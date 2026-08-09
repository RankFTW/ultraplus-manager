using System;
using System.IO;

namespace UltraPlusManager.Linux.Services;

/// <summary>
/// Determines where an addon archive's entries should be placed on disk based on
/// file extension: .pak/.ucas/.utoc/.sig go into the game's ~mods folder, .asi
/// files go next to the game executable.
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

    public static bool IsSupportedAddonFile(string archivePath) =>
        IsPakFile(archivePath) || IsAsiFile(archivePath);

    public static string? ResolveDestinationPath(string archivePath, string? pakTargetDirectory, string? executableDirectory)
    {
        var fileName = Path.GetFileName(archivePath);
        if (string.IsNullOrEmpty(fileName))
            return null;

        if (IsAsiFile(archivePath))
        {
            return string.IsNullOrEmpty(executableDirectory)
                ? null
                : Path.Combine(executableDirectory, fileName);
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
