using System;
using System.IO;

namespace UltraPlusModManager.Services
{
    public static class ManualGameFolderResolver
    {
        public static string ResolveExecutable(string installFolder, string platform = "GamePass")
        {
            if (string.IsNullOrWhiteSpace(installFolder) || !Directory.Exists(installFolder))
                throw new InvalidOperationException("Select an existing game installation folder.");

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
    }
}