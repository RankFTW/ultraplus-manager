using System;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Text;

namespace UltraPlusModManager.Services
{
    public sealed class UnsupportedGameLayout
    {
        public const string ModPrefix = "UE5_Generic";
        public const string UE4ModPrefix = "UE4_Generic";
        // Preserve existing installation/preset keys; engine selection is stored separately.
        private const string KeyPrefix = "Manual_UE5_";

        public static string GetModPrefix(int engineVersion) => engineVersion == 4 ? UE4ModPrefix : ModPrefix;

        public string Key { get; private init; } = string.Empty;
        public string ProjectPath { get; private init; } = string.Empty;
        public string ExecutablePath { get; private init; } = string.Empty;
        public string DisplayName { get; private init; } = string.Empty;

        public static bool IsUnsupportedGameKey(string key) =>
            key?.StartsWith(KeyPrefix, StringComparison.Ordinal) == true;

        public static UnsupportedGameLayout Detect(string selectedExecutablePath)
        {
            if (!File.Exists(selectedExecutablePath) ||
                !string.Equals(Path.GetExtension(selectedExecutablePath), ".exe", StringComparison.OrdinalIgnoreCase))
                throw new InvalidOperationException("Select an existing game executable (.exe).");

            selectedExecutablePath = Path.GetFullPath(selectedExecutablePath);
            var selectedDirectory = Path.GetDirectoryName(selectedExecutablePath)
                ?? throw new InvalidOperationException("Could not determine the executable directory.");
            var projectPath = GameExecutableResolver.FindUnrealProjectPath(selectedExecutablePath);
            var executablePath = GameExecutableResolver.Resolve(new GameExecutableSearchOptions
            {
                InstallRootPath = projectPath ?? selectedDirectory,
                PreferredExecutableName = projectPath == null ? string.Empty : Path.GetFileName(selectedExecutablePath)
            });

            var executableDirectory = Path.GetDirectoryName(executablePath);
            var platformDirectory = Path.GetFileName(executableDirectory);
            var binariesDirectory = Path.GetDirectoryName(executableDirectory);
            if (executablePath == null ||
                                !(string.Equals(platformDirectory, "Win64", StringComparison.OrdinalIgnoreCase) ||
                                    string.Equals(platformDirectory, "WinGDK", StringComparison.OrdinalIgnoreCase) ||
                                    string.Equals(platformDirectory, "WinGRTS", StringComparison.OrdinalIgnoreCase)) ||
                !string.Equals(Path.GetFileName(binariesDirectory), "Binaries", StringComparison.OrdinalIgnoreCase))
                throw new InvalidOperationException("Could not detect a game executable under Binaries\\Win64 or Binaries\\WinGDK (WinGRTS is also supported). Select the actual game executable, not a launcher or utility.");

            projectPath = Path.GetDirectoryName(binariesDirectory);
            if (string.IsNullOrEmpty(projectPath) ||
                projectPath.Split(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar)
                    .Any(segment => segment.Equals("Engine", StringComparison.OrdinalIgnoreCase)) ||
                !Directory.Exists(Path.Combine(projectPath, "Content", "Paks")))
                throw new InvalidOperationException("The executable must belong to a game project with a Content\\Paks folder, not the Unreal Engine tools.");

            var identity = Encoding.UTF8.GetBytes(projectPath.ToUpperInvariant());
            return new UnsupportedGameLayout
            {
                Key = KeyPrefix + Convert.ToHexString(SHA256.HashData(identity)),
                ProjectPath = projectPath,
                ExecutablePath = executablePath,
                DisplayName = GetDisplayName(projectPath)
            };
        }

        private static string GetDisplayName(string projectPath)
        {
            // Library boundaries identify the public installation folder, including Xbox's
            // intermediate Content directory. Never change the project used for deployment.
            for (var directory = new DirectoryInfo(projectPath); directory.Parent != null; directory = directory.Parent)
            {
                if (directory.Parent.Name.Equals("common", StringComparison.OrdinalIgnoreCase) &&
                    string.Equals(directory.Parent.Parent?.Name, "steamapps", StringComparison.OrdinalIgnoreCase))
                    return directory.Name;

                if (IsStoreLibraryDirectory(directory.Parent.Name))
                    return directory.Name;

                if (directory.Parent.Name.Equals("games", StringComparison.OrdinalIgnoreCase) &&
                    string.Equals(directory.Parent.Parent?.Name, "Ubisoft Game Launcher", StringComparison.OrdinalIgnoreCase))
                    return directory.Name;
            }

            // Custom library locations have no reliable store name. A sibling Engine folder
            // identifies the packaged Unreal installation root without guessing arbitrary parents.
            for (var directory = new DirectoryInfo(projectPath); directory != null; directory = directory.Parent)
            {
                if (!Directory.Exists(Path.Combine(directory.FullName, "Engine"))) continue;

                if (directory.Name.Equals("Content", StringComparison.OrdinalIgnoreCase) && directory.Parent != null)
                    return directory.Parent.Name;

                return directory.Name;
            }

            return Path.GetFileName(projectPath);
        }

        private static bool IsStoreLibraryDirectory(string name) =>
            name.ToUpperInvariant() is "XBOXGAMES" or "XBOX GAMES" or "EPIC GAMES" or "GOG GAMES" or "EA GAMES";
    }
}