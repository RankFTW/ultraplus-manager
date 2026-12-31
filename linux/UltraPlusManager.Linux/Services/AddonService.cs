using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Net.Http;
using System.Text.Json;
using System.Threading.Tasks;
using UltraPlusManager.Linux.Models;
using UltraPlusModManager.Services;

namespace UltraPlusManager.Linux.Services;

/// <inheritdoc cref="IAddonService"/>
public class AddonService : IAddonService
{
    private const string AddonsManifestUrl = "https://d25cpafae92g0h.cloudfront.net/addons_manifest.json";
    private const string AddonRegistryFileName = "addon_registry.json";

    private readonly IPathService _pathService;
    private readonly HttpClient _httpClient;
    private readonly IPathResolutionService _pathResolutionService = new PathResolutionService();

    public AddonService(IPathService pathService)
    {
        _pathService = pathService;
        _httpClient = new HttpClient { Timeout = TimeSpan.FromMinutes(5) };
        _httpClient.DefaultRequestHeaders.Add("User-Agent", "UltraPlusManager.Linux/1.0");
    }

    public async Task<List<GameAddon>> GetAddonsAsync(Game game)
    {
        var configured = game?.Config?.addons ?? new List<GameAddon>();
        if (game == null || configured.Count == 0)
            return new List<GameAddon>();

        var registry = LoadRegistry(game.Name);
        var available = await GetAvailableAddonVersionsAsync(game.Name);

        var result = new List<GameAddon>();
        foreach (var addon in configured)
        {
            if (string.IsNullOrEmpty(addon.Name))
                continue;

            registry.TryGetValue(addon.Name, out var installed);
            available.TryGetValue(addon.Name, out var latest);

            result.Add(new GameAddon
            {
                Name = addon.Name,
                FileName = addon.FileName,
                Description = addon.Description,
                IsInstalled = installed != null,
                InstalledVersion = installed?.Version,
                AvailableVersion = latest?.Version
            });
        }
        return result;
    }

    public async Task<bool> InstallAddonAsync(
        Game game,
        GameAddon addon,
        IProgress<ArchiveTransferProgress>? progress = null,
        System.Threading.CancellationToken cancellationToken = default)
    {
        if (game == null || string.IsNullOrEmpty(game.Path) || string.IsNullOrEmpty(addon?.Name))
            return false;

        var available = await GetAvailableAddonVersionsAsync(game.Name);
        if (!available.TryGetValue(addon.Name, out var latest) || string.IsNullOrEmpty(latest.DownloadUrl))
            return false;

        byte[] archiveData;
        try
        {
            archiveData = await ArchiveDownload.DownloadBytesAsync(
                _httpClient, latest.DownloadUrl, latest.Size, progress, cancellationToken);
        }
        catch
        {
            return false;
        }

        var pakTargetDir = GetPakModsPath(game);
        var executableDir = GetWinFolder(game);
        var redArchiveModsDir = GetRedArchiveModsPath(game);
        // Resolve symlinks before extracting install_root_only entries relative to game.Path
        // (see PathResolutionService for why this matters on Linux specifically).
        var resolvedGamePath = _pathResolutionService.ResolvePath(game.Path) ?? game.Path;
        // Rolls back on any exit without Commit, restoring files the add-on replaced.
        using var transaction = new ArchiveInstallTransaction();

        try
        {
            using var archive = ModArchive.Open(archiveData);
            var installRootOnly = game.Config?.install_root_only ?? false;

            await Task.Run(() => archive.ReadFiles((entry, openEntry) =>
            {
                if (!AddonFilePlacement.IsSupportedAddonFile(entry.FullName))
                    return;

                // .asi, .addon64, and RED archive/.xl files have their own fixed destination (next to
                // the exe, or archive/pc/mod) that ResolveDestinationPath resolves correctly
                // regardless of install_root_only, so they are excluded from that branch.
                string? destination;
                if (installRootOnly
                    && !AddonFilePlacement.IsAsiFile(entry.FullName)
                    && !AddonFilePlacement.IsReShadeAddonFile(entry.FullName)
                    && !AddonFilePlacement.IsRedArchiveFile(entry.FullName))
                {
                    var installRoot = pakTargetDir ?? resolvedGamePath;
                    var safeRelativePath = ArchivePathSafety.ValidateEntryPath(entry.FullName);
                    destination = Path.Combine(installRoot, safeRelativePath);
                    ArchivePathSafety.EnsureWithinRoot(installRoot, destination);
                }
                else
                {
                    destination = AddonFilePlacement.ResolveDestinationPath(entry.FullName, pakTargetDir, executableDir, redArchiveModsDir);
                }
                if (string.IsNullOrEmpty(destination))
                    return;

                using var entryStream = openEntry();
                transaction.WriteFile(destination, entryStream, cancellationToken);
            }, progress, cancellationToken));

            var installedFiles = transaction.WrittenFiles.ToList();
            if (installedFiles.Count == 0)
                return false;

            SaveInstalledAddon(game.Name, addon.Name, latest.Version, installedFiles);
            transaction.Commit();
            return true;
        }
        catch
        {
            // Disposing the uncommitted transaction rolls the install back.
            return false;
        }
    }

    public Task<bool> UninstallAddonAsync(Game game, GameAddon addon)
    {
        if (game == null || string.IsNullOrEmpty(addon?.Name))
            return Task.FromResult(false);

        var registry = LoadRegistry(game.Name);
        if (!registry.TryGetValue(addon.Name, out var meta))
            return Task.FromResult(false);

        foreach (var file in meta.InstalledFiles)
        {
            try { if (File.Exists(file)) File.Delete(file); } catch { }
        }

        registry.Remove(addon.Name);
        SaveRegistry(game.Name, registry);
        return Task.FromResult(true);
    }

    /// <summary>
    /// Fetches addons_manifest.json and returns the latest version per addon name for
    /// this game, matching the real filename convention
    /// "{gameKey} {addonFileName} Ultra Plus v{version}.zip".
    /// </summary>
    private async Task<Dictionary<string, ModVersion>> GetAvailableAddonVersionsAsync(string gameKey)
    {
        var result = new Dictionary<string, ModVersion>(StringComparer.OrdinalIgnoreCase);
        try
        {
            var response = await _httpClient.GetStringAsync(AddonsManifestUrl);
            var manifest = JsonSerializer.Deserialize<ModManifest>(response);
            if (manifest?.files == null)
                return result;

            foreach (var entry in manifest.files)
            {
                if (string.IsNullOrEmpty(entry.filename))
                    continue;

                var addonName = ExtractAddonName(entry.filename, gameKey);
                if (addonName == null)
                    continue;

                var version = new ModVersion
                {
                    GameKey = gameKey,
                    FileName = entry.filename,
                    DownloadUrl = entry.url,
                    Size = entry.size,
                    Version = ExtractVersionFromFileName(entry.filename)
                };

                if (!result.TryGetValue(addonName, out var existing) ||
                    string.CompareOrdinal(version.Version, existing.Version) > 0)
                {
                    result[addonName] = version;
                }
            }
        }
        catch
        {
            // Best-effort: leave result empty when the manifest can't be fetched.
        }
        return result;
    }

    /// <summary>
    /// Extracts the addon name token from a manifest filename following the real
    /// convention "{gameKey} {addonName} Ultra Plus v{version}.zip", or the unbranded
    /// "{gameKey} {addonName} v{version}.zip" some addons use (e.g. Cyberpunk 2077's
    /// "Ultra Skin"). Ported from the Windows app's ModVersionService.MatchesAddonName,
    /// whose doc comment explicitly names both forms - the previous version of this method
    /// only recognized the branded form, so unbranded addons could never resolve a
    /// download URL here even after gaining IsSupportedAddonFile/destination support.
    /// Returns null when the filename doesn't belong to this game.
    /// </summary>
    private static string? ExtractAddonName(string filename, string gameKey)
    {
        var nameWithoutExt = Path.GetFileNameWithoutExtension(filename);
        var prefix = gameKey + " ";
        if (!nameWithoutExt.StartsWith(prefix, StringComparison.OrdinalIgnoreCase))
            return null;

        var afterGameKey = nameWithoutExt.Substring(prefix.Length);

        var vIndex = afterGameKey.LastIndexOf(" v", StringComparison.OrdinalIgnoreCase);
        var extractedAddonName = vIndex >= 0 ? afterGameKey.Substring(0, vIndex) : afterGameKey;

        if (extractedAddonName.EndsWith(" Ultra Plus", StringComparison.OrdinalIgnoreCase))
            extractedAddonName = extractedAddonName.Substring(0, extractedAddonName.Length - " Ultra Plus".Length);

        return extractedAddonName;
    }

    private static string ExtractVersionFromFileName(string fileName)
    {
        var nameWithoutExt = Path.GetFileNameWithoutExtension(fileName);
        var vIndex = nameWithoutExt.LastIndexOf(" v", StringComparison.OrdinalIgnoreCase);
        return vIndex >= 0 ? nameWithoutExt.Substring(vIndex + 2).Trim() : "Unknown";
    }

    private string? GetPakModsPath(Game game)
    {
        var subPath = game.Config?.ue_game_path ?? game.Name;
        return _pathService.CombinePath(game.Path, subPath, "Content", "Paks", "~mods");
    }

    private string? GetWinFolder(Game game)
    {
        var executableDirectory = UltraPlusModManager.Services.ExecutableDirectoryLayout.GetDirectory(
            game.Path, game.Config?.executable_directory);
        if (executableDirectory != null)
            return _pathService.DirectoryExists(executableDirectory) ? executableDirectory : null;

        var subPath = game.Config?.ue_game_path ?? game.Name;
        var basePath = _pathService.CombinePath(game.Path, subPath, "Binaries");
        if (_pathService.DirectoryExists(basePath))
        {
            try
            {
                var winDir = Directory.GetDirectories(basePath, "Win*").FirstOrDefault();
                if (winDir != null)
                    return winDir;
            }
            catch { }
        }

        var fallback = _pathService.CombinePath(game.Path, "Binaries", "Win64");
        return _pathService.DirectoryExists(fallback) ? fallback : null;
    }

    /// <summary>
    /// Finds the archive/pc/mod folder for RED Engine games (Cyberpunk 2077), where
    /// .archive and .xl addon files are deployed. game.Path may already point at bin/x64
    /// or at the game root depending on how it was detected, so check both.
    /// </summary>
    private string? GetRedArchiveModsPath(Game game)
    {
        var candidates = new[]
        {
            _pathService.CombinePath(game.Path, "archive", "pc", "mod"),
            _pathService.CombinePath(game.Path, "bin", "x64", "archive", "pc", "mod")
        };

        foreach (var candidate in candidates)
        {
            if (_pathService.DirectoryExists(candidate))
                return candidate;
        }

        return null;
    }

    private string GetRegistryPath() => _pathService.CombinePath(_pathService.GetDataPath(), AddonRegistryFileName);

    private Dictionary<string, Dictionary<string, InstallMetadata>> LoadFullRegistry()
    {
        try
        {
            var path = GetRegistryPath();
            if (!File.Exists(path))
                return new Dictionary<string, Dictionary<string, InstallMetadata>>();

            return JsonSerializer.Deserialize<Dictionary<string, Dictionary<string, InstallMetadata>>>(File.ReadAllText(path))
                ?? new Dictionary<string, Dictionary<string, InstallMetadata>>();
        }
        catch
        {
            return new Dictionary<string, Dictionary<string, InstallMetadata>>();
        }
    }

    private Dictionary<string, InstallMetadata> LoadRegistry(string gameName)
    {
        var full = LoadFullRegistry();
        return full.TryGetValue(gameName, out var perGame) ? perGame : new Dictionary<string, InstallMetadata>();
    }

    private void SaveRegistry(string gameName, Dictionary<string, InstallMetadata> perGame)
    {
        var full = LoadFullRegistry();
        full[gameName] = perGame;
        try
        {
            File.WriteAllText(GetRegistryPath(), JsonSerializer.Serialize(full, new JsonSerializerOptions { WriteIndented = true }));
        }
        catch { /* best-effort persistence */ }
    }

    private void SaveInstalledAddon(string gameName, string addonName, string version, List<string> installedFiles)
    {
        var perGame = LoadRegistry(gameName);
        perGame[addonName] = new InstallMetadata
        {
            Version = version,
            InstalledDate = DateTime.UtcNow,
            InstalledFiles = installedFiles
        };
        SaveRegistry(gameName, perGame);
    }
}
