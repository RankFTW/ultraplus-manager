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

        public static bool IsReShadeAddonFile(string archivePath)
        {
            return archivePath.EndsWith(".addon64", StringComparison.OrdinalIgnoreCase);
        }

        public static bool IsSupportedAddonFile(string archivePath)
        {
            return IsPakFile(archivePath) || IsAsiFile(archivePath) || IsReShadeAddonFile(archivePath);
        }

        public static string? ResolveDestinationPath(
            string archivePath,
            string? pakTargetDirectory,
            string? executableDirectory)
        {
            if (string.IsNullOrWhiteSpace(archivePath))
            {
                return null;
            }

            var normalized = archivePath.Replace('\\', '/');
            if (Path.IsPathRooted(normalized) || normalized.StartsWith('/') || normalized.Contains(':'))
            {
                throw new InvalidDataException($"Add-on archive entry has an absolute path: {archivePath}");
            }

            var segments = normalized.Split('/', StringSplitOptions.RemoveEmptyEntries);
            foreach (var segment in segments)
            {
                if (segment == "..")
                {
                    throw new InvalidDataException($"Add-on archive entry escapes the installation directory: {archivePath}");
                }
            }

            var fileName = segments.Length > 0 ? segments[^1] : string.Empty;
            if (string.IsNullOrEmpty(fileName) || fileName == "." || fileName == "..")
            {
                return null;
            }

            if (IsAsiFile(archivePath) || IsReShadeAddonFile(archivePath))
            {
                return CombineContained(executableDirectory, fileName);
            }

            if (IsPakFile(archivePath))
            {
                return CombineContained(pakTargetDirectory, fileName);
            }

            return null;
        }

        private static string? CombineContained(string? directory, string fileName)
        {
            if (string.IsNullOrWhiteSpace(directory))
            {
                return null;
            }

            var fullDir = Path.GetFullPath(directory);
            var combined = Path.GetFullPath(Path.Combine(fullDir, fileName));
            var prefix = fullDir.EndsWith(Path.DirectorySeparatorChar)
                ? fullDir
                : fullDir + Path.DirectorySeparatorChar;
            var comparison = OperatingSystem.IsWindows() ? StringComparison.OrdinalIgnoreCase : StringComparison.Ordinal;
            if (!combined.StartsWith(prefix, comparison))
            {
                throw new InvalidDataException($"Add-on file escapes target directory: {fileName}");
            }

            return Path.Combine(directory, fileName);
        }
    }
}