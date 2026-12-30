using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;

namespace UltraPlusModManager.Services
{
    /// <summary>
    /// Describes the available hints for locating a game's real executable.
    /// Store paths are intentionally treated as hints because launcher layouts can change.
    /// </summary>
    public sealed class GameExecutableSearchOptions
    {
        public string InstallRootPath { get; set; }
        public string Platform { get; set; }
        public string ConfiguredExecutablePath { get; set; }
        public string GamePassExecutablePath { get; set; }
        public string UnrealProjectPath { get; set; }
        public string PreferredExecutableName { get; set; }
        public string ExplicitExecutablePath { get; set; }

        /// <summary>
        /// Optional <c>executable_directory</c> from game_config.json: the directory, relative to the
        /// install root, of the executable that loads UE4SS. When set, executable discovery and install-root
        /// inference use it instead of Binaries\Win* assumptions.
        /// </summary>
        public string ExecutableDirectory { get; set; }
    }

    /// <summary>
    /// Resolves the executable that owns the mod injection directory. Explicit and configured
    /// paths are preferred; a bounded Unreal-aware scan is used when store layouts differ.
    /// </summary>
    public static class GameExecutableResolver
    {
        private const int MaximumSearchDepth = 8;

        private static readonly HashSet<string> SkippedDirectoryNames = new(StringComparer.OrdinalIgnoreCase)
        {
            "Engine",
            "Extras",
            "Bonus",
            "BonusContent",
            "Soundtrack",
            "Artbook",
            "Manual",
            "Documentation",
            "_CommonRedist",
            "Redist",
            "Installer",
            "Installers",
            "EasyAntiCheat",
            "EasyAntiCheat_EOS",
            "Paks",
            "ue4ss"
        };

        private static readonly string[] ExcludedExecutableNameParts =
        {
            "crashreportclient",
            "crashhandler",
            "epicwebhelper",
            "unrealcefsubprocess",
            "shadercompileworker",
            "unrealeditor",
            "gamelaunchhelper",
            "bootstrap",
            "easyanticheat",
            "start_protected_game",
            "unins",
            "prereq"
        };

        public static string Resolve(GameExecutableSearchOptions options)
        {
            if (options == null || string.IsNullOrWhiteSpace(options.InstallRootPath))
            {
                return null;
            }

            var explicitExecutable = GetExistingFile(options.ExplicitExecutablePath);
            if (explicitExecutable != null)
            {
                return explicitExecutable;
            }

            var searchRoots = GetSearchRoots(options).ToList();
            var configuredPaths = GetConfiguredExecutablePaths(options).ToList();

            foreach (var configuredPath in configuredPaths)
            {
                if (Path.IsPathRooted(configuredPath))
                {
                    var absoluteMatch = GetExistingFile(configuredPath);
                    if (absoluteMatch != null)
                    {
                        return absoluteMatch;
                    }
                    continue;
                }

                foreach (var searchRoot in searchRoots)
                {
                    foreach (var candidatePath in CombineUsingKnownBoundaries(searchRoot, configuredPath))
                    {
                        var configuredMatch = GetExistingFile(candidatePath);
                        if (configuredMatch != null)
                        {
                            return configuredMatch;
                        }
                    }
                }
            }

            var expectedNames = configuredPaths
                .Select(Path.GetFileName)
                .Append(options.PreferredExecutableName)
                .Where(name => !string.IsNullOrWhiteSpace(name))
                .ToHashSet(StringComparer.OrdinalIgnoreCase);

            var expectedBaseNames = expectedNames
                .Select(NormalizeExecutableBaseName)
                .Where(name => !string.IsNullOrEmpty(name))
                .ToHashSet(StringComparer.OrdinalIgnoreCase);

            return EnumerateCandidatesForResolution(options, searchRoots)
                .Select(candidate => new
                {
                    Candidate = candidate,
                    Score = ScoreCandidate(candidate.Path, options, expectedNames, expectedBaseNames)
                })
                .Where(result => result.Score > int.MinValue)
                .OrderByDescending(result => result.Score)
                .ThenByDescending(result => result.Candidate.Size)
                .ThenBy(result => result.Candidate.Depth)
                .ThenBy(result => result.Candidate.Path, StringComparer.OrdinalIgnoreCase)
                .Select(result => result.Candidate.Path)
                .FirstOrDefault();
        }

        /// <summary>
        /// Derives the Unreal project directory from an executable under Binaries\Win*.
        /// </summary>
        public static string FindUnrealProjectPath(string executablePath)
        {
            if (string.IsNullOrWhiteSpace(executablePath))
            {
                return null;
            }

            var current = Path.GetDirectoryName(executablePath);
            for (var depth = 0; depth < 5 && !string.IsNullOrEmpty(current); depth++)
            {
                var directoryName = Path.GetFileName(current);
                var parent = Path.GetDirectoryName(current);

                if (directoryName.StartsWith("Win", StringComparison.OrdinalIgnoreCase) &&
                    string.Equals(Path.GetFileName(parent), "Binaries", StringComparison.OrdinalIgnoreCase))
                {
                    return Path.GetDirectoryName(parent);
                }

                if (string.Equals(directoryName, "Binaries", StringComparison.OrdinalIgnoreCase))
                {
                    return parent;
                }

                current = parent;
            }

            return null;
        }

        /// <summary>
        /// Infers the launcher install root from a manually selected executable and known
        /// relative executable paths. This preserves the exact selection across restarts.
        /// </summary>
        public static string InferInstallRootFromExecutable(GameExecutableSearchOptions options)
        {
            if (options == null || string.IsNullOrWhiteSpace(options.ExplicitExecutablePath))
            {
                return null;
            }

            string fullExecutablePath;
            try
            {
                fullExecutablePath = Path.GetFullPath(options.ExplicitExecutablePath)
                    .TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);
            }
            catch
            {
                return null;
            }

            var executableDirectoryRoot = ExecutableDirectoryLayout.InferInstallRoot(fullExecutablePath, options.ExecutableDirectory);
            if (executableDirectoryRoot != null)
            {
                return executableDirectoryRoot;
            }

            foreach (var configuredPath in GetConfiguredExecutablePaths(options))
            {
                if (Path.IsPathRooted(configuredPath))
                {
                    continue;
                }

                var normalizedRelativePath = NormalizeRelativePath(configuredPath);
                var suffix = Path.DirectorySeparatorChar + normalizedRelativePath;
                if (!fullExecutablePath.EndsWith(suffix, StringComparison.OrdinalIgnoreCase))
                {
                    continue;
                }

                var root = fullExecutablePath.Substring(0, fullExecutablePath.Length - suffix.Length);
                return string.IsNullOrEmpty(root) ? Path.GetPathRoot(fullExecutablePath) : root;
            }

            var projectPath = FindUnrealProjectPath(fullExecutablePath);
            if (projectPath == null)
            {
                return Path.GetDirectoryName(fullExecutablePath);
            }

            var projectRelativePath = NormalizeRelativePath(options.UnrealProjectPath);
            if (!string.IsNullOrEmpty(projectRelativePath))
            {
                var projectSuffix = Path.DirectorySeparatorChar + projectRelativePath;
                if (projectPath.EndsWith(projectSuffix, StringComparison.OrdinalIgnoreCase))
                {
                    var root = projectPath.Substring(0, projectPath.Length - projectSuffix.Length);
                    if (IsGamePassPlatform(options.Platform) &&
                        string.Equals(Path.GetFileName(root), "Content", StringComparison.OrdinalIgnoreCase))
                    {
                        root = Path.GetDirectoryName(root);
                    }

                    if (!string.IsNullOrEmpty(root))
                    {
                        return root;
                    }
                }
            }

            return projectPath;
        }

        private static IEnumerable<string> GetConfiguredExecutablePaths(GameExecutableSearchOptions options)
        {
            var paths = new List<string>();

            if (IsGamePassPlatform(options.Platform))
            {
                AddPath(paths, options.GamePassExecutablePath);
                AddPath(paths, options.ConfiguredExecutablePath);

                if (!string.IsNullOrWhiteSpace(options.ConfiguredExecutablePath))
                {
                    var gamePassPath = ConvertToGamePassPath(options.ConfiguredExecutablePath);
                    AddPath(paths, gamePassPath);
                    AddPath(paths, RemoveLeadingContentDirectory(gamePassPath));
                }
            }
            else
            {
                AddPath(paths, options.ConfiguredExecutablePath);
                AddPath(paths, options.GamePassExecutablePath);
            }

            return paths;
        }

        private static IEnumerable<string> GetSearchRoots(GameExecutableSearchOptions options)
        {
            var roots = new List<string>();
            var trimmedInstallRoot = options.InstallRootPath.TrimEnd('\u005c', '/');
            var installRootIsContent = string.Equals(
                Path.GetFileName(trimmedInstallRoot),
                "Content",
                StringComparison.OrdinalIgnoreCase);

            // A project's Content directory only contains assets. If callers supply it as
            // the root, search its project parent instead of traversing the entire asset tree.
            if (installRootIsContent && IsUnrealProjectContentDirectory(trimmedInstallRoot))
            {
                var projectDirectory = Path.GetDirectoryName(trimmedInstallRoot);
                if (!string.IsNullOrEmpty(projectDirectory))
                {
                    AddDirectory(roots, projectDirectory);
                }
            }
            else
            {
                AddDirectory(roots, options.InstallRootPath);
            }

            if (IsGamePassPlatform(options.Platform))
            {
                if (installRootIsContent)
                {
                    var contentParentDirectory = Path.GetDirectoryName(trimmedInstallRoot);
                    if (!string.IsNullOrEmpty(contentParentDirectory))
                    {
                        AddDirectory(roots, contentParentDirectory);
                    }
                }
                else
                {
                    AddDirectory(roots, Path.Combine(options.InstallRootPath, "Content"));
                }
            }

            return roots;
        }

        private static IEnumerable<string> CombineUsingKnownBoundaries(string rootPath, string relativePath)
        {
            var candidates = new List<string>();
            var normalizedRelativePath = NormalizeRelativePath(relativePath);
            if (string.IsNullOrEmpty(normalizedRelativePath))
            {
                return candidates;
            }

            AddCandidate(candidates, Path.Combine(rootPath, normalizedRelativePath));

            var relativeSegments = normalizedRelativePath.Split(
                Path.DirectorySeparatorChar,
                StringSplitOptions.RemoveEmptyEntries);
            var rootName = Path.GetFileName(rootPath.TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar));

            for (var index = 0; index < relativeSegments.Length; index++)
            {
                if (!string.Equals(relativeSegments[index], rootName, StringComparison.OrdinalIgnoreCase))
                {
                    continue;
                }

                var remainder = relativeSegments.Skip(index + 1).ToArray();
                AddCandidate(candidates, remainder.Length == 0
                    ? rootPath
                    : Path.Combine(rootPath, Path.Combine(remainder)));
            }

            if (string.Equals(rootName, "Content", StringComparison.OrdinalIgnoreCase) &&
                relativeSegments.Length > 0 &&
                string.Equals(relativeSegments[0], "Content", StringComparison.OrdinalIgnoreCase))
            {
                AddCandidate(candidates, Path.Combine(rootPath, Path.Combine(relativeSegments.Skip(1).ToArray())));
            }

            return candidates;
        }

        /// <summary>
        /// Games with an <c>executable_directory</c> only ever load from that directory, so only its
        /// executables are candidates; everything else keeps the bounded Unreal-aware scan.
        /// </summary>
        private static IEnumerable<ExecutableCandidate> EnumerateCandidatesForResolution(
            GameExecutableSearchOptions options,
            IEnumerable<string> searchRoots)
        {
            var executableDirectory = ExecutableDirectoryLayout.GetDirectory(options.InstallRootPath, options.ExecutableDirectory);
            if (executableDirectory == null)
            {
                return EnumerateExecutableCandidates(searchRoots);
            }

            var candidates = new List<ExecutableCandidate>();
            if (!Directory.Exists(executableDirectory))
            {
                return candidates;
            }

            try
            {
                foreach (var executablePath in Directory.EnumerateFiles(executableDirectory, "*.exe", SearchOption.TopDirectoryOnly))
                {
                    long size = 0;
                    try { size = new FileInfo(executablePath).Length; } catch { }
                    candidates.Add(new ExecutableCandidate(executablePath, 0, size));
                }
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                // Treat an unreadable executable directory as having no candidates.
            }

            return candidates;
        }

        private static IEnumerable<ExecutableCandidate> EnumerateExecutableCandidates(IEnumerable<string> roots)
        {
            var candidates = new Dictionary<string, ExecutableCandidate>(StringComparer.OrdinalIgnoreCase);
            var visited = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

            foreach (var root in roots)
            {
                if (!Directory.Exists(root))
                {
                    continue;
                }

                var queue = new Queue<(string Path, int Depth)>();
                queue.Enqueue((root, 0));

                while (queue.Count > 0)
                {
                    var current = queue.Dequeue();
                    string fullDirectoryPath;
                    try
                    {
                        fullDirectoryPath = Path.GetFullPath(current.Path);
                    }
                    catch
                    {
                        continue;
                    }

                    if (!visited.Add(fullDirectoryPath) || IsSkippedDirectory(fullDirectoryPath, root))
                    {
                        continue;
                    }

                    try
                    {
                        foreach (var executablePath in Directory.EnumerateFiles(fullDirectoryPath, "*.exe", SearchOption.TopDirectoryOnly))
                        {
                            long size = 0;
                            try { size = new FileInfo(executablePath).Length; } catch { }
                            candidates[executablePath] = new ExecutableCandidate(executablePath, current.Depth, size);
                        }

                        if (current.Depth >= MaximumSearchDepth)
                        {
                            continue;
                        }

                        foreach (var childDirectory in Directory.EnumerateDirectories(fullDirectoryPath))
                        {
                            queue.Enqueue((childDirectory, current.Depth + 1));
                        }
                    }
                    catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
                    {
                        // Store folders can contain protected subdirectories. Continue with other branches.
                    }
                }
            }

            return candidates.Values;
        }

        private static int ScoreCandidate(
            string executablePath,
            GameExecutableSearchOptions options,
            HashSet<string> expectedNames,
            HashSet<string> expectedBaseNames)
        {
            var executableName = Path.GetFileName(executablePath);
            var normalizedName = executableName.ToLowerInvariant();
            if (ExcludedExecutableNameParts.Any(part => normalizedName.Contains(part, StringComparison.OrdinalIgnoreCase)))
            {
                return int.MinValue;
            }

            if (ContainsPathSegment(executablePath, "Engine") &&
                ContainsPathSegment(executablePath, "Binaries"))
            {
                return int.MinValue;
            }

            var score = 0;
            if (expectedNames.Contains(executableName))
            {
                score += 1000;
            }

            var normalizedBaseName = NormalizeExecutableBaseName(executableName);
            if (expectedBaseNames.Contains(normalizedBaseName))
            {
                score += 450;
            }

            if (executableName.Contains("Shipping", StringComparison.OrdinalIgnoreCase))
            {
                score += 400;
            }

            var executableDirectory = Path.GetDirectoryName(executablePath);
            var binaryDirectoryName = Path.GetFileName(executableDirectory);
            var binariesDirectory = Path.GetDirectoryName(executableDirectory);
            if (binaryDirectoryName.StartsWith("Win", StringComparison.OrdinalIgnoreCase) &&
                string.Equals(Path.GetFileName(binariesDirectory), "Binaries", StringComparison.OrdinalIgnoreCase))
            {
                score += 300;
                score += IsPreferredBinaryDirectory(binaryDirectoryName, options.Platform) ? 180 : 20;
            }

            var projectPath = FindUnrealProjectPath(executablePath);
            if (projectPath != null && ProjectPathMatches(projectPath, options.UnrealProjectPath))
            {
                score += 250;
            }

            return score;
        }

        private static bool ProjectPathMatches(string projectPath, string configuredProjectPath)
        {
            var normalizedProjectPath = NormalizeRelativePath(configuredProjectPath);
            if (string.IsNullOrEmpty(normalizedProjectPath))
            {
                return false;
            }

            return projectPath.EndsWith(
                Path.DirectorySeparatorChar + normalizedProjectPath,
                StringComparison.OrdinalIgnoreCase) ||
                string.Equals(projectPath, normalizedProjectPath, StringComparison.OrdinalIgnoreCase);
        }

        private static bool IsPreferredBinaryDirectory(string directoryName, string platform)
        {
            if (IsGamePassPlatform(platform))
            {
                return directoryName.Equals("WinGDK", StringComparison.OrdinalIgnoreCase) ||
                       directoryName.Equals("WinGRTS", StringComparison.OrdinalIgnoreCase);
            }

            return directoryName.Equals("Win64", StringComparison.OrdinalIgnoreCase) ||
                   directoryName.Equals("Win32", StringComparison.OrdinalIgnoreCase);
        }

        private static bool IsSkippedDirectory(string directoryPath, string searchRoot)
        {
            if (string.Equals(directoryPath, searchRoot, StringComparison.OrdinalIgnoreCase))
            {
                return false;
            }

            if (IsUnrealProjectContentDirectory(directoryPath))
            {
                return true;
            }

            return SkippedDirectoryNames.Contains(Path.GetFileName(directoryPath));
        }

        private static bool IsUnrealProjectContentDirectory(string directoryPath)
        {
            if (!string.Equals(Path.GetFileName(directoryPath), "Content", StringComparison.OrdinalIgnoreCase))
            {
                return false;
            }

            var projectDirectory = Path.GetDirectoryName(directoryPath);
            return !string.IsNullOrEmpty(projectDirectory) &&
                   Directory.Exists(Path.Combine(projectDirectory, "Binaries"));
        }

        private static bool ContainsPathSegment(string path, string segment)
        {
            return path.Split(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar)
                .Any(part => part.Equals(segment, StringComparison.OrdinalIgnoreCase));
        }

        private static string ConvertToGamePassPath(string configuredPath)
        {
            var path = NormalizeRelativePath(configuredPath)
                .Replace("Win64", "WinGDK", StringComparison.OrdinalIgnoreCase)
                .Replace("-Win64-", "-WinGDK-", StringComparison.OrdinalIgnoreCase);

            return path.StartsWith("Content" + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase)
                ? path
                : Path.Combine("Content", path);
        }

        private static string RemoveLeadingContentDirectory(string path)
        {
            var normalizedPath = NormalizeRelativePath(path);
            var prefix = "Content" + Path.DirectorySeparatorChar;
            return normalizedPath.StartsWith(prefix, StringComparison.OrdinalIgnoreCase)
                ? normalizedPath.Substring(prefix.Length)
                : normalizedPath;
        }

        private static string NormalizeExecutableBaseName(string executableName)
        {
            if (string.IsNullOrWhiteSpace(executableName))
            {
                return string.Empty;
            }

            var baseName = Path.GetFileNameWithoutExtension(executableName).ToLowerInvariant();
            foreach (var token in new[] { "shipping", "win64", "win32", "wingdk", "wingrts", "steam" })
            {
                baseName = baseName.Replace(token, string.Empty, StringComparison.OrdinalIgnoreCase);
            }

            return new string(baseName.Where(char.IsLetterOrDigit).ToArray());
        }

        private static string NormalizeRelativePath(string path)
        {
            return string.IsNullOrWhiteSpace(path)
                ? string.Empty
                : path.Replace(Path.AltDirectorySeparatorChar, Path.DirectorySeparatorChar)
                    .Replace('/', Path.DirectorySeparatorChar)
                    .Trim(Path.DirectorySeparatorChar);
        }

        private static string GetExistingFile(string path)
        {
            if (string.IsNullOrWhiteSpace(path) || !File.Exists(path))
            {
                return null;
            }

            try
            {
                return Path.GetFullPath(path);
            }
            catch
            {
                return path;
            }
        }

        private static bool IsGamePassPlatform(string platform)
        {
            return string.Equals(platform, "GamePass", StringComparison.OrdinalIgnoreCase) ||
                   string.Equals(platform, "Xbox", StringComparison.OrdinalIgnoreCase);
        }

        private static void AddPath(List<string> paths, string path)
        {
            if (!string.IsNullOrWhiteSpace(path) && !paths.Contains(path, StringComparer.OrdinalIgnoreCase))
            {
                paths.Add(path);
            }
        }

        private static void AddDirectory(List<string> paths, string path)
        {
            if (!string.IsNullOrWhiteSpace(path) && Directory.Exists(path) &&
                !paths.Contains(path, StringComparer.OrdinalIgnoreCase))
            {
                paths.Add(path);
            }
        }

        private static void AddCandidate(List<string> paths, string path)
        {
            if (!string.IsNullOrWhiteSpace(path) && !paths.Contains(path, StringComparer.OrdinalIgnoreCase))
            {
                paths.Add(path);
            }
        }

        private sealed class ExecutableCandidate
        {
            public ExecutableCandidate(string path, int depth, long size)
            {
                Path = path;
                Depth = depth;
                Size = size;
            }

            public string Path { get; }
            public int Depth { get; }
            public long Size { get; }
        }
    }
}