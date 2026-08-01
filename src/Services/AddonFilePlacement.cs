#nullable enable

using System;
using System.IO;

namespace UltraPlusModManager.Services
{
    public static class AddonFilePlacement
    {
        public static bool IsPakFile(string archivePath)
        {
            return archivePath.EndsWith(".pak", StringComparison.OrdinalIgnoreCase) ||
                   archivePath.EndsWith(".ucas", StringComparison.OrdinalIgnoreCase) ||
                   archivePath.EndsWith(".sig", StringComparison.OrdinalIgnoreCase) ||
                   archivePath.EndsWith(".utoc", StringComparison.OrdinalIgnoreCase);
        }

        public static bool IsAsiFile(string archivePath)
        {
            return archivePath.EndsWith(".asi", StringComparison.OrdinalIgnoreCase);
        }

        public static bool IsSupportedAddonFile(string archivePath)
        {
            return IsPakFile(archivePath) || IsAsiFile(archivePath);
        }

        public static string? ResolveDestinationPath(
            string archivePath,
            string? pakTargetDirectory,
            string? executableDirectory)
        {
            var fileName = Path.GetFileName(archivePath);
            if (string.IsNullOrEmpty(fileName))
            {
                return null;
            }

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
}