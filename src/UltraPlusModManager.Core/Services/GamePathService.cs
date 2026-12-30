using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using UltraPlusModManager.Models;

namespace UltraPlusModManager.Services
{
    public static class GamePathService
    {
        /// <summary>
        /// Gets the Unreal project path that owns Content and Binaries.
        /// The path is derived from the resolved executable whenever possible.
        /// </summary>
        public static string GetGameContentPath(Game game, IPathResolutionService pathService = null)
        {
            if (game == null || string.IsNullOrWhiteSpace(game.Path)) return null;

            // The project folder cannot be derived from an executable outside Binaries\Win*.
            if (HasExecutableDirectory(game))
                return GetConfiguredProjectPath(game, pathService);

            var executablePath = GetExecutablePath(game, pathService);
            var projectPath = GameExecutableResolver.FindUnrealProjectPath(executablePath);
            if (!string.IsNullOrEmpty(projectPath) && Directory.Exists(projectPath))
                return ResolveExistingPath(projectPath, pathService);

            return GetConfiguredProjectPath(game, pathService);
        }

        /// <summary>
        /// Gets the install path for the game, optionally resolving symlinks.
        /// </summary>
        /// <param name="game">The game to get the install path for.</param>
        /// <param name="pathService">Optional path resolution service. If null, returns unresolved path.</param>
        /// <returns>The resolved install path, or null if resolution fails.</returns>
        public static string GetInstallPath(Game game, IPathResolutionService pathService = null)
        {
            if (game == null || string.IsNullOrWhiteSpace(game.Path)) return null;

            if (game.Config?.install_root_only == true)
                return ResolveExistingPath(game.Path, pathService);

            if (HasExecutableDirectory(game))
                return ResolveExistingPath(game.Path, pathService);

            var projectPath = GetGameContentPath(game, pathService);
            if (string.IsNullOrEmpty(projectPath)) return null;

            var relativeProjectPath = NormalizeRelativePath(game.Config?.ue_game_path);
            if (string.IsNullOrEmpty(relativeProjectPath))
                return projectPath;

            var installPath = RemovePathSuffix(projectPath, relativeProjectPath);
            if (IsGamePassPlatform(game.Platform) &&
                string.Equals(Path.GetFileName(installPath), "Content", StringComparison.OrdinalIgnoreCase))
            {
                installPath = Path.GetDirectoryName(installPath);
            }

            return ResolveExistingPath(installPath, pathService);
        }

        public static string GetPakModsPath(Game game, IPathResolutionService pathService = null)
        {
            var contentPath = GetGameContentPath(game, pathService);
            if (contentPath == null) return null;
            return Path.Combine(contentPath, "Content", "Paks", "~mods");
        }

        /// <summary>True when the game declares <c>executable_directory</c> (its executable is outside Binaries\Win*).</summary>
        public static bool HasExecutableDirectory(Game game) =>
            game != null && ExecutableDirectoryLayout.IsConfigured(game.Config?.executable_directory);

        /// <summary>
        /// The configured <c>executable_directory</c> under the install root, resolved through symlinks,
        /// or null for games using the standard Binaries\Win* layout.
        /// </summary>
        public static string GetConfiguredExecutableDirectory(Game game, IPathResolutionService pathService = null)
        {
            if (game == null || string.IsNullOrWhiteSpace(game.Path)) return null;

            var directory = ExecutableDirectoryLayout.GetDirectory(game.Path, game.Config?.executable_directory);
            return directory == null ? null : ResolveExistingPath(directory, pathService);
        }

        public static string GetBinariesPath(Game game, IPathResolutionService pathService = null)
        {
            var executablePath = GetExecutablePath(game, pathService);
            var winFolder = string.IsNullOrEmpty(executablePath) ? null : Path.GetDirectoryName(executablePath);
            if (!string.IsNullOrEmpty(winFolder) &&
                Path.GetFileName(winFolder).StartsWith("Win", StringComparison.OrdinalIgnoreCase) &&
                string.Equals(Path.GetFileName(Path.GetDirectoryName(winFolder)), "Binaries", StringComparison.OrdinalIgnoreCase))
            {
                return Path.GetDirectoryName(winFolder);
            }

            var contentPath = GetGameContentPath(game, pathService);
            return contentPath == null ? null : Path.Combine(contentPath, "Binaries");
        }

        /// <summary>
        /// Finds the folder that holds the game's UE4SS injection files: the configured
        /// <c>executable_directory</c> when the game declares one, otherwise the Win folder (Win64, WinGDK, etc.)
        /// in the game's binaries directory.
        /// </summary>
        /// <param name="game">The game to search.</param>
        /// <param name="pathService">Optional path resolution service for resolving symlinks.</param>
        /// <returns>The resolved Win folder path, or null if not found.</returns>
        public static string FindWinFolder(Game game, IPathResolutionService pathService = null)
        {
            var configuredExecutableDirectory = GetConfiguredExecutableDirectory(game, pathService);
            if (configuredExecutableDirectory != null)
                return Directory.Exists(configuredExecutableDirectory) ? configuredExecutableDirectory : null;

            var executablePath = GetExecutablePath(game, pathService);
            var executableDirectory = string.IsNullOrEmpty(executablePath) ? null : Path.GetDirectoryName(executablePath);
            if (!string.IsNullOrEmpty(executableDirectory) &&
                Path.GetFileName(executableDirectory).StartsWith("Win", StringComparison.OrdinalIgnoreCase) &&
                string.Equals(Path.GetFileName(Path.GetDirectoryName(executableDirectory)), "Binaries", StringComparison.OrdinalIgnoreCase))
            {
                return ResolveExistingPath(executableDirectory, pathService);
            }

            var binariesPath = GetBinariesPath(game, pathService);
            if (binariesPath == null) return null;

            var resolvedBinariesPath = ResolveExistingPath(binariesPath, pathService);
            if (Directory.Exists(resolvedBinariesPath))
            {
                var winFolders = Directory.GetDirectories(resolvedBinariesPath, "Win*")
                    .OrderBy(folder => GetWinFolderPriority(Path.GetFileName(folder), game.Platform))
                    .ThenBy(folder => folder, StringComparer.OrdinalIgnoreCase);

                return winFolders
                    .Select(folder => ResolveExistingPath(folder, pathService))
                    .FirstOrDefault(Directory.Exists);
            }
            return null;
        }

        /// <summary>
        /// Gets the UE4SS path for the game.
        /// </summary>
        /// <param name="game">The game to get the UE4SS path for.</param>
        /// <param name="pathService">Optional path resolution service for resolving symlinks.</param>
        /// <returns>The resolved UE4SS path, or null if not found.</returns>
        public static string GetUE4SSPath(Game game, IPathResolutionService pathService = null)
        {
            var winFolder = FindWinFolder(game, pathService);
            if (winFolder == null) return null;
            
            var ue4ssPath = Path.Combine(winFolder, "ue4ss");
            return ResolveExistingPath(ue4ssPath, pathService);
        }

        /// <summary>The file UE4SS writes its runtime log to, beside UE4SS.dll.</summary>
        public const string UE4SSLogFileName = "UE4SS.log";

        /// <summary>
        /// Locates UE4SS's log file.
        ///
        /// The UE4SS directory is resolved through <see cref="GetUE4SSPath"/>, the same logic that
        /// decides whether UE4SS is installed at all. Assuming the directory sits beside the
        /// executable is wrong whenever the resolved executable is not itself inside
        /// Binaries/Win*, which is exactly when a caller would look for a log and find nothing.
        /// </summary>
        /// <returns>The full path of the log file, or null when it does not exist.</returns>
        public static string FindUE4SSLogPath(Game game, IPathResolutionService pathService = null)
        {
            if (game == null) return null;

            // CachedUE4SSPath is the path detection settled on, so it backs up a live resolve that
            // fails because the executable moved or a symlink broke since startup.
            var ue4ssDirectories = new[]
            {
                GetUE4SSPath(game, pathService),
                game.CachedUE4SSPath
            };

            foreach (var ue4ssDirectory in ue4ssDirectories
                         .Where(directory => !string.IsNullOrWhiteSpace(directory))
                         .Distinct(StringComparer.OrdinalIgnoreCase))
            {
                var logPath = ResolveExistingPath(
                    Path.Combine(ue4ssDirectory, UE4SSLogFileName),
                    pathService);

                if (!string.IsNullOrEmpty(logPath) && File.Exists(logPath)) return logPath;
            }

            return null;
        }

        /// <summary>
        /// Reads a UE4SS log while the game is running.
        ///
        /// UE4SS keeps the log open for writing for as long as the game is up, so the read has to
        /// allow write sharing. The framework's File.ReadAllText helpers ask for
        /// <see cref="FileShare.Read"/> and fail with an IOException against a live log.
        /// </summary>
        public static string ReadSharedLogText(string logPath)
        {
            using var stream = new FileStream(
                logPath,
                FileMode.Open,
                FileAccess.Read,
                FileShare.ReadWrite);
            using var reader = new StreamReader(stream);
            return reader.ReadToEnd();
        }

        public static string GetConfigPath(Game game, IPathResolutionService pathService = null)
        {
            var ue4ssPath = GetUE4SSPath(game, pathService);
            if (ue4ssPath != null)
            {
                var configPath = ExecutableDirectoryLayout.GetConfigPath(ue4ssPath);
                
                // Resolve the config path
                var resolvedConfigPath = ResolveExistingPath(configPath, pathService);
                
                if (!string.IsNullOrEmpty(resolvedConfigPath) && File.Exists(resolvedConfigPath))
                {
                    return resolvedConfigPath;
                }
                
                // Fallback: check next to game executable
                var executablePath = GetExecutablePath(game, pathService);
                if (!string.IsNullOrEmpty(executablePath))
                {
                    var executableDir = Path.GetDirectoryName(executablePath);
                    if (!string.IsNullOrEmpty(executableDir))
                    {
                        var fallbackPath = Path.Combine(executableDir, "UltraPlusConfig.ini");
                        var resolvedFallback = ResolveExistingPath(fallbackPath, pathService);
                        if (!string.IsNullOrEmpty(resolvedFallback) && File.Exists(resolvedFallback))
                        {
                            return resolvedFallback;
                        }
                    }
                }
                
                return resolvedConfigPath; // Return resolved path even if it doesn't exist yet
            }
            return null;
        }

        public static string GetExecutablePath(Game game, IPathResolutionService pathService = null)
        {
            if (game == null || string.IsNullOrWhiteSpace(game.Path)) return null;

            if (!string.IsNullOrWhiteSpace(game.CachedExecutablePath))
            {
                var cachedExecutablePath = ResolveExistingPath(game.CachedExecutablePath, pathService);
                if (!string.IsNullOrEmpty(cachedExecutablePath) && File.Exists(cachedExecutablePath))
                {
                    game.CachedExecutablePath = cachedExecutablePath;
                    return cachedExecutablePath;
                }

                game.CachedExecutablePath = null;
            }

            var resolvedExecutablePath = GameExecutableResolver.Resolve(new GameExecutableSearchOptions
            {
                InstallRootPath = game.Path,
                Platform = game.Platform,
                ConfiguredExecutablePath = game.Config?.exe_path,
                GamePassExecutablePath = game.Config?.gamepass_exe_path,
                UnrealProjectPath = game.Config?.ue_game_path,
                PreferredExecutableName = game.Config?.executable_name,
                ExplicitExecutablePath = null,
                ExecutableDirectory = game.Config?.executable_directory
            });

            if (string.IsNullOrEmpty(resolvedExecutablePath)) return null;

            var symlinkResolvedPath = ResolveExistingPath(resolvedExecutablePath, pathService);
            if (!File.Exists(symlinkResolvedPath)) return null;

            game.CachedExecutablePath = symlinkResolvedPath;
            return symlinkResolvedPath;
        }

        public static string GetLaunchPath(Game game, IPathResolutionService pathService = null)
        {
            if (game == null || string.IsNullOrWhiteSpace(game.Path)) return null;

            if (IsGamePassPlatform(game.Platform))
            {
                var launchHelper = Path.Combine(game.Path, "Content", "GameLaunchHelper.exe");
                var resolvedLaunchHelper = ResolveExistingPath(launchHelper, pathService);
                if (!string.IsNullOrEmpty(resolvedLaunchHelper) && File.Exists(resolvedLaunchHelper))
                    return resolvedLaunchHelper;
            }
            return GetExecutablePath(game, pathService);
        }

        private static string GetConfiguredProjectPath(Game game, IPathResolutionService pathService)
        {
            var projectRelativePath = NormalizeRelativePath(game.Config?.ue_game_path);
            var candidates = new List<string>();

            if (IsGamePassPlatform(game.Platform))
            {
                candidates.Add(Path.Combine(game.Path, "Content", projectRelativePath));
                candidates.Add(Path.Combine(game.Path, projectRelativePath));
            }
            else
            {
                candidates.Add(Path.Combine(game.Path, projectRelativePath));

                var configuredExecutablePath = NormalizeRelativePath(game.Config?.exe_path);
                if (configuredExecutablePath.StartsWith("Windows" + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase))
                    candidates.Add(Path.Combine(game.Path, "Windows", projectRelativePath));
            }

            foreach (var candidate in candidates.Distinct(StringComparer.OrdinalIgnoreCase))
            {
                var resolvedCandidate = ResolveExistingPath(candidate, pathService);
                if (Directory.Exists(resolvedCandidate)) return resolvedCandidate;
            }

            return null;
        }

        private static int GetWinFolderPriority(string folderName, string platform)
        {
            if (IsGamePassPlatform(platform))
            {
                if (folderName.Equals("WinGDK", StringComparison.OrdinalIgnoreCase)) return 0;
                if (folderName.Equals("WinGRTS", StringComparison.OrdinalIgnoreCase)) return 1;
                if (folderName.Equals("Win64", StringComparison.OrdinalIgnoreCase)) return 2;
                if (folderName.Equals("Win32", StringComparison.OrdinalIgnoreCase)) return 3;
                return 4;
            }

            if (folderName.Equals("Win64", StringComparison.OrdinalIgnoreCase)) return 0;
            if (folderName.Equals("Win32", StringComparison.OrdinalIgnoreCase)) return 1;
            if (folderName.Equals("WinGDK", StringComparison.OrdinalIgnoreCase)) return 2;
            if (folderName.Equals("WinGRTS", StringComparison.OrdinalIgnoreCase)) return 3;
            return 4;
        }

        private static string RemovePathSuffix(string path, string suffix)
        {
            if (string.IsNullOrEmpty(path) || string.IsNullOrEmpty(suffix)) return path;

            var normalizedPath = path.TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);
            var normalizedSuffix = NormalizeRelativePath(suffix);
            var suffixWithSeparator = Path.DirectorySeparatorChar + normalizedSuffix;

            return normalizedPath.EndsWith(suffixWithSeparator, StringComparison.OrdinalIgnoreCase)
                ? normalizedPath.Substring(0, normalizedPath.Length - suffixWithSeparator.Length)
                : normalizedPath;
        }

        private static string NormalizeRelativePath(string path)
        {
            return string.IsNullOrWhiteSpace(path)
                ? string.Empty
                : path.Replace('/', Path.DirectorySeparatorChar)
                    .Replace(Path.AltDirectorySeparatorChar, Path.DirectorySeparatorChar)
                    .Trim(Path.DirectorySeparatorChar);
        }

        private static string ResolveExistingPath(string path, IPathResolutionService pathService)
        {
            if (string.IsNullOrWhiteSpace(path)) return null;
            return pathService != null ? pathService.ResolvePath(path) : path;
        }

        private static bool IsGamePassPlatform(string platform)
        {
            return string.Equals(platform, "GamePass", StringComparison.OrdinalIgnoreCase) ||
                   string.Equals(platform, "Xbox", StringComparison.OrdinalIgnoreCase);
        }
        
        /// <summary>
        /// Locates the game's installed mod enabler file. The configured path is relative because
        /// enablers are dropped next to the game executable, so the executable's folder is searched
        /// first and the install layout is used as a fallback when the executable cannot be resolved.
        /// </summary>
        /// <returns>The full path of the enabler file, or null when it is not configured or not installed.</returns>
        public static string FindModEnablerPath(Game game, IPathResolutionService pathService = null)
        {
            var relativePath = NormalizeRelativePath(game?.Config?.mod_enabler_path);
            if (string.IsNullOrEmpty(relativePath)) return null;

            foreach (var searchRoot in GetModEnablerSearchRoots(game, pathService))
            {
                var candidate = ResolveExistingPath(Path.Combine(searchRoot, relativePath), pathService);
                if (!string.IsNullOrEmpty(candidate) && File.Exists(candidate)) return candidate;
            }

            return null;
        }

        /// <summary>
        /// Gets where the mod enabler file belongs, whether or not it is installed, so the user can
        /// be told which folder to extract the download into.
        /// </summary>
        /// <returns>The expected full path, or null when no enabler is configured or no folder resolved.</returns>
        public static string GetExpectedModEnablerPath(Game game, IPathResolutionService pathService = null)
        {
            var relativePath = NormalizeRelativePath(game?.Config?.mod_enabler_path);
            if (string.IsNullOrEmpty(relativePath)) return null;

            var searchRoot = GetModEnablerSearchRoots(game, pathService).FirstOrDefault();
            return searchRoot == null ? null : Path.Combine(searchRoot, relativePath);
        }

        /// <summary>
        /// Folders a mod enabler may live in, most likely first: beside the executable, then the Win
        /// folder for installs whose executable could not be resolved, then the install root for
        /// games that are modded at the top level.
        /// </summary>
        private static IEnumerable<string> GetModEnablerSearchRoots(Game game, IPathResolutionService pathService)
        {
            if (game == null) return Enumerable.Empty<string>();

            var executablePath = GetExecutablePath(game, pathService);
            var executableDirectory = string.IsNullOrEmpty(executablePath)
                ? null
                : Path.GetDirectoryName(executablePath);

            var searchRoots = new[]
            {
                executableDirectory,
                FindWinFolder(game, pathService),
                GetInstallPath(game, pathService)
            };

            return searchRoots
                .Where(root => !string.IsNullOrWhiteSpace(root))
                .Distinct(StringComparer.OrdinalIgnoreCase);
        }

        public static string FindDlssDllDirectory(Game game, IPathResolutionService pathService = null)
        {
            if (game == null || string.IsNullOrWhiteSpace(game.Path)) return null;

            if (!string.IsNullOrEmpty(game.CachedDlssDllPath))
            {
                var resolvedCached = ResolveExistingPath(game.CachedDlssDllPath, pathService);
                if (!string.IsNullOrEmpty(resolvedCached) &&
                    Directory.Exists(resolvedCached) &&
                    File.Exists(Path.Combine(resolvedCached, "nvngx_dlss.dll")))
                {
                    return resolvedCached;
                }
                game.CachedDlssDllPath = null;
                game.HasSearchedDlssDll = false;
            }

            if (game.HasSearchedDlssDll)
                return null;

            if (!string.IsNullOrEmpty(game.Config?.dlss_dll_path))
            {
                var configPath = Path.Combine(game.Path, NormalizeRelativePath(game.Config.dlss_dll_path));
                var configDir = Path.GetDirectoryName(configPath);
                var resolvedConfigDir = ResolveExistingPath(configDir, pathService);

                if (!string.IsNullOrEmpty(resolvedConfigDir) && Directory.Exists(resolvedConfigDir) &&
                    File.Exists(Path.Combine(resolvedConfigDir, "nvngx_dlss.dll")))
                {
                    game.CachedDlssDllPath = resolvedConfigDir;
                    game.HasSearchedDlssDll = true;
                    return resolvedConfigDir;
                }
            }

            try
            {
                if (Directory.Exists(game.Path))
                {
                    var options = new EnumerationOptions
                    {
                        IgnoreInaccessible = true,
                        RecurseSubdirectories = true,
                        MaxRecursionDepth = 8,
                        AttributesToSkip = FileAttributes.ReparsePoint | FileAttributes.System
                    };
                    var found = Directory.EnumerateFiles(game.Path, "nvngx_dlss.dll", options).FirstOrDefault();
                    if (found != null)
                    {
                        var dir = Path.GetDirectoryName(found);
                        var resolvedDir = ResolveExistingPath(dir, pathService);
                        if (!string.IsNullOrEmpty(resolvedDir))
                        {
                            game.CachedDlssDllPath = resolvedDir;
                            game.HasSearchedDlssDll = true;
                            return resolvedDir;
                        }
                    }
                }
            }
            catch { }

            game.HasSearchedDlssDll = true;
            return null;
        }
    }
}