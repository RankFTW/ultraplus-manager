using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Net.Http;
using System.Text.Json;
using System.Threading.Tasks;
using UltraPlusManager.Linux.Models;

namespace UltraPlusManager.Linux.Services;

/// <inheritdoc cref="IAddonService"/>
public class AddonService : IAddonService
{
    private const string AddonsManifestUrl = "https://d25cpafae92g0h.cloudfront.net/addons_manifest.json";
    private const string AddonRegistryFileName = "addon_registry.json";

    private readonly IPathService _pathService;
    private readonly HttpClient _httpClient;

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

    public async Task<bool> InstallAddonAsync(Game game, GameAddon addon)
    {
        if (game == null || string.IsNullOrEmpty(game.Path) || string.IsNullOrEmpty(addon?.Name))
            return false;

        var available = await GetAvailableAddonVersionsAsync(game.Name);
        if (!available.TryGetValue(addon.Name, out var latest) || string.IsNullOrEmpty(latest.DownloadUrl))
            return false;

        byte[] zipData;
        try
        {
            zipData = await _httpClient.GetByteArrayAsync(latest.DownloadUrl);
        }
        catch
        {
            return false;
        }

        var pakTargetDir = GetPakModsPath(game);
        var executableDir = GetWinFolder(game);
        var installedFiles = new List<string>();

        try
        {
            using var stream = new MemoryStream(zipData);
            using var archive = new ZipArchive(stream, ZipArchiveMode.Read);
            var installRootOnly = game.Config?.install_root_only ?? false;

            foreach (var entry in archive.Entries)
            {
                if (string.IsNullOrEmpty(entry.Name) || !AddonFilePlacement.IsSupportedAddonFile(entry.FullName))
                    continue;

                var destination = installRootOnly && !AddonFilePlacement.IsAsiFile(entry.FullName)
                    ? Path.Combine(pakTargetDir ?? game.Path, entry.FullName)
                    : AddonFilePlacement.ResolveDestinationPath(entry.FullName, pakTargetDir, executableDir);
                if (string.IsNullOrEmpty(destination))
                    continue;

                var destDir = Path.GetDirectoryName(destination);
                if (!string.IsNullOrEmpty(destDir) && !Directory.Exists(destDir))
                    Directory.CreateDirectory(destDir);

                using var entryStream = entry.Open();
                using var fileStream = new FileStream(destination, FileMode.Create, FileAccess.Write, FileShare.None);
                await entryStream.CopyToAsync(fileStream);
                installedFiles.Add(destination);
            }

            if (installedFiles.Count == 0)
                return false;

            SaveInstalledAddon(game.Name, addon.Name, latest.Version, installedFiles);
            return true;
        }
        catch
        {
            foreach (var file in installedFiles)
            {
                try { if (File.Exists(file)) File.Delete(file); } catch { }
            }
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
    /// convention "{gameKey} {addonName} Ultra Plus v{version}.zip". Returns null
    /// when the filename doesn't belong to this game or isn't an addon file.
    /// </summary>
    private static string? ExtractAddonName(string filename, string gameKey)
    {
        const string marker = " Ultra Plus v";
        var prefix = gameKey + " ";
        if (!filename.StartsWith(prefix, StringComparison.OrdinalIgnoreCase))
            return null;

        var markerIndex = filename.IndexOf(marker, StringComparison.OrdinalIgnoreCase);
        if (markerIndex <= prefix.Length)
            return null;

        return filename.Substring(prefix.Length, markerIndex - prefix.Length);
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
