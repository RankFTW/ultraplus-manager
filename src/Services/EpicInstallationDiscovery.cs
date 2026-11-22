#nullable enable
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Json;

namespace UltraPlusModManager.Services
{
    public sealed class EpicInstallation
    {
        public string AppName { get; set; } = string.Empty;
        public string InstallLocation { get; set; } = string.Empty;
        public string? DisplayName { get; set; }
        public string? LaunchExecutable { get; set; }
        public string? MainGameAppName { get; set; }
        public string[]? AppCategories { get; set; }
        public string[]? CompatibleApps { get; set; }
        public string? TechnicalType { get; set; }
        public bool bIsIncompleteInstall { get; set; }
    }

    public static class EpicInstallationDiscovery
    {
        private sealed class InstalledApplicationList
        {
            public List<EpicInstallation>? InstallationList { get; set; }
        }

        public static IReadOnlyList<EpicInstallation> Discover(
            string epicDataRoot, Func<string, string?> resolveDirectory, Action<string> log)
        {
            var applications = ReadApplicationList(epicDataRoot, log);
            var manifests = new List<EpicInstallation>();
            var manifestDirectory = Path.Combine(epicDataRoot, "EpicGamesLauncher", "Data", "Manifests");
            if (!Directory.Exists(manifestDirectory))
            {
                log($"Epic manifest directory unavailable: {manifestDirectory}");
                return manifests;
            }

            string[] files;
            try { files = Directory.GetFiles(manifestDirectory, "*.item"); }
            catch (Exception exception)
            {
                log($"Cannot enumerate Epic manifests at {manifestDirectory}: {exception.Message}");
                return manifests;
            }

            foreach (var file in files.OrderBy(path => path, StringComparer.OrdinalIgnoreCase))
            {
                try
                {
                    var manifest = JsonSerializer.Deserialize<EpicInstallation>(File.ReadAllText(file));
                    if (manifest == null || string.IsNullOrWhiteSpace(manifest.AppName))
                    {
                        log($"Invalid Epic manifest (missing application identity): {file}");
                        continue;
                    }
                    var reason = GetExclusionReason(manifest);
                    if (reason != null)
                    {
                        log($"Skipping Epic {manifest.AppName}: {reason} ({file})");
                        continue;
                    }

                    var directory = ResolveExisting(manifest.InstallLocation, resolveDirectory);
                    if (directory == null)
                    {
                        var alternatives = applications
                            .Where(app => string.Equals(app.AppName, manifest.AppName, StringComparison.OrdinalIgnoreCase))
                            .Select(app => ResolveExisting(app.InstallLocation, resolveDirectory))
                            .Where(path => path != null).Distinct(StringComparer.OrdinalIgnoreCase).ToList();
                        if (alternatives.Count == 1)
                        {
                            directory = alternatives[0];
                            log($"Epic {manifest.AppName}: using LauncherInstalled.dat path {directory} instead of {manifest.InstallLocation}");
                        }
                    }
                    if (directory == null)
                    {
                        log($"Skipping Epic {manifest.AppName}: installation directory unavailable or ambiguous ({manifest.InstallLocation})");
                        continue;
                    }
                    manifest.InstallLocation = directory;
                    manifests.Add(manifest);
                }
                catch (Exception exception)
                {
                    log($"Cannot read Epic manifest {file}: {exception.Message}");
                }
            }

            var results = new List<EpicInstallation>();
            foreach (var group in manifests.GroupBy(manifest => manifest.AppName, StringComparer.OrdinalIgnoreCase))
            {
                var candidates = group.DistinctBy(manifest => manifest.InstallLocation, StringComparer.OrdinalIgnoreCase).ToList();
                if (candidates.Count > 1)
                {
                    var registeredPaths = applications.Where(app => string.Equals(app.AppName, group.Key, StringComparison.OrdinalIgnoreCase))
                        .Select(app => ResolveExisting(app.InstallLocation, resolveDirectory))
                        .Where(path => path != null).ToHashSet(StringComparer.OrdinalIgnoreCase);
                    candidates = candidates.Where(manifest => registeredPaths.Contains(manifest.InstallLocation)).ToList();
                }
                if (candidates.Count != 1)
                {
                    log($"Skipping Epic {group.Key}: conflicting installation paths");
                    continue;
                }
                if (group.Count() > 1) log($"Epic {group.Key}: reconciled duplicate manifests to {candidates[0].InstallLocation}");
                results.Add(candidates[0]);
            }
            return results;
        }

        private static List<EpicInstallation> ReadApplicationList(string root, Action<string> log)
        {
            var path = Path.Combine(root, "UnrealEngineLauncher", "LauncherInstalled.dat");
            if (!File.Exists(path)) return new();
            try
            {
                return JsonSerializer.Deserialize<InstalledApplicationList>(File.ReadAllText(path))?.InstallationList ?? new();
            }
            catch (Exception exception)
            {
                log($"Cannot read Epic installation list {path}: {exception.Message}");
                return new();
            }
        }

        private static string? ResolveExisting(string? path, Func<string, string?> resolveDirectory)
        {
            if (string.IsNullOrWhiteSpace(path)) return null;
            try
            {
                var resolved = resolveDirectory(path);
                return resolved != null && Directory.Exists(resolved)
                    ? Path.TrimEndingDirectorySeparator(Path.GetFullPath(resolved)) : null;
            }
            catch { return null; }
        }

        public static string? GetExclusionReason(EpicInstallation manifest)
        {
            if (manifest.bIsIncompleteInstall) return "incomplete installation";
            var categories = manifest.AppCategories ?? Array.Empty<string>();
            if (categories.Any(category => category.StartsWith("plugins", StringComparison.OrdinalIgnoreCase)) ||
                manifest.CompatibleApps?.Any(app => app.StartsWith("UE_", StringComparison.OrdinalIgnoreCase)) == true ||
                manifest.TechnicalType?.Contains("plugins/engine", StringComparison.OrdinalIgnoreCase) == true)
                return "Unreal plugin";
            var launchableAddon = categories.Contains("addons/launchable", StringComparer.OrdinalIgnoreCase);
            if (!launchableAddon && (categories.Contains("addons", StringComparer.OrdinalIgnoreCase) ||
                (!string.IsNullOrEmpty(manifest.MainGameAppName) &&
                 !string.Equals(manifest.MainGameAppName, manifest.AppName, StringComparison.OrdinalIgnoreCase))))
                return "non-launchable add-on";
            if (categories.Contains("digitalextras", StringComparer.OrdinalIgnoreCase)) return "digital extras";
            if (categories.Length > 0 && !categories.Contains("games", StringComparer.OrdinalIgnoreCase) && !launchableAddon)
                return "non-game content";
            return null;
        }

        public static bool MatchesAlias(string? name, IEnumerable<string?> aliases)
        {
            static string Normalize(string? value) => new((value ?? string.Empty).Where(char.IsLetterOrDigit).ToArray());
            var normalized = Normalize(name);
            return normalized.Length > 0 && aliases.Any(alias => string.Equals(normalized, Normalize(alias), StringComparison.OrdinalIgnoreCase));
        }
    }
}