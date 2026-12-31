using System;
using System.IO;

namespace UltraPlusModManager.Services
{
    public static class ManualGameFolderResolver
    {
        // File managers can supply a shell item or a quoted path via Copy as path.
        public static string ValidateSelection(string input)
        {
            var path = input?.Trim();
            if (path?.Length >= 2 && path[0] == '"' && path[^1] == '"')
                path = path[1..^1];

            if (!string.IsNullOrWhiteSpace(path) && path.IndexOfAny(new[] { '\r', '\n', '"', '\0' }) < 0
                && Path.IsPathFullyQualified(path))
            {
                path = Path.GetFullPath(path);
                if (Directory.Exists(path) && Directory.GetParent(path) != null) return path;
                if (string.Equals(Path.GetExtension(path), ".exe", StringComparison.OrdinalIgnoreCase)
                    && File.Exists(path)) return path;
            }

            throw new InvalidOperationException("Choose one game installation folder or an existing .exe file.");
        }

        /// <summary>
        /// Finds the executable that loads UE4SS under a user-selected install folder.
        /// When <paramref name="executableDirectory"/> is set (a game's <c>executable_directory</c>),
        /// only that directory counts instead of Binaries\Win*.
        /// </summary>
        public static string ResolveExecutable(
            string installFolder,
            string platform = "GamePass",
            string executableDirectory = null,
            string configuredExecutablePath = null,
            string preferredExecutableName = null)
        {
            if (string.IsNullOrWhiteSpace(installFolder) || !Directory.Exists(installFolder))
                throw new InvalidOperationException("Select an existing game installation folder.");

            if (ExecutableDirectoryLayout.IsConfigured(executableDirectory))
            {
                return TryResolveExecutableInDirectory(
                           installFolder, platform, executableDirectory, configuredExecutablePath, preferredExecutableName)
                       ?? throw new InvalidOperationException(
                           $"No game executable was found under {ExecutableDirectoryLayout.Normalize(executableDirectory)}. Select the game's installation folder (the one that contains that folder) or the executable inside it.");
            }

            var executable = GameExecutableResolver.Resolve(new GameExecutableSearchOptions
            {
                InstallRootPath = installFolder,
                Platform = platform
            });
            var binaryFolder = Path.GetDirectoryName(executable);
            if (string.IsNullOrEmpty(executable) ||
                !string.Equals(Path.GetFileName(Path.GetDirectoryName(binaryFolder)), "Binaries", StringComparison.OrdinalIgnoreCase) ||
                !(Path.GetFileName(binaryFolder)?.StartsWith("Win", StringComparison.OrdinalIgnoreCase) == true))
                throw new InvalidOperationException("No game executable was found under Binaries\\WinGDK, Win64, or another Win* folder. Select the individual game's installation folder (or its Content folder), not the whole Xbox library. Folder listing permission is still required.");

            return executable;
        }

        /// <summary>
        /// Looks for the executable of a game with an <c>executable_directory</c> under
        /// <paramref name="installFolder"/>. Returns null when the folder is not that game's install root.
        /// </summary>
        public static string TryResolveExecutableInDirectory(
            string installFolder,
            string platform,
            string executableDirectory,
            string configuredExecutablePath = null,
            string preferredExecutableName = null)
        {
            if (string.IsNullOrWhiteSpace(installFolder) || !Directory.Exists(installFolder) ||
                !ExecutableDirectoryLayout.IsConfigured(executableDirectory))
                return null;

            var executable = GameExecutableResolver.Resolve(new GameExecutableSearchOptions
            {
                InstallRootPath = installFolder,
                Platform = platform,
                ConfiguredExecutablePath = configuredExecutablePath,
                PreferredExecutableName = preferredExecutableName,
                ExecutableDirectory = executableDirectory
            });

            return executable != null &&
                   string.Equals(
                       ExecutableDirectoryLayout.InferInstallRoot(executable, executableDirectory)?.TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar),
                       Path.GetFullPath(installFolder).TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar),
                       StringComparison.OrdinalIgnoreCase)
                ? executable
                : null;
        }
    }
}
