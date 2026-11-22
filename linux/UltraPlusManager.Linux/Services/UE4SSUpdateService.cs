using System;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Net.Http;
using System.Text.Json;
using System.Text.Json.Serialization;
using System.Threading;
using System.Threading.Tasks;
using UltraPlusManager.Linux.Models;

namespace UltraPlusManager.Linux.Services;

/// <inheritdoc cref="IUE4SSUpdateService"/>
public class UE4SSUpdateService : IUE4SSUpdateService
{
    // GitHub API for the rolling "experimental-latest" tag. The asset names
    // change on every build, so the assets must be listed at runtime.
    private const string ReleaseApiUrl =
        "https://api.github.com/repos/UE4SS-RE/RE-UE4SS/releases/tags/experimental-latest";

    // The standard build asset is named "UE4SS_v<version>.zip". Other assets
    // in the release (zDEV-*, zCustomGameConfigs, zMapGenBP, *Xinput*) must be
    // excluded so we only ship the regular UE4SS build.
    private const string StandardAssetPrefix = "UE4SS_v";

    // Path of the dll inside the release zip (relative to the zip root).
    private const string DllEntryPathSuffix = "ue4ss/UE4SS.dll";
    private const string DllFileName = "UE4SS.dll";

    private const string CacheFolderName = "ue4ss_cache";
    private const string CacheMetadataFile = "ue4ss_cache.json";

    private static readonly HttpClient HttpClientInstance;
    private static readonly JsonSerializerOptions JsonOptions = new() { PropertyNameCaseInsensitive = true };

    private readonly IPathService _pathService;

    private string CacheDirectory => Path.Combine(_pathService.GetDataPath(), CacheFolderName);

    static UE4SSUpdateService()
    {
        HttpClientInstance = new HttpClient();
        // GitHub's API rejects requests without a User-Agent header.
        HttpClientInstance.DefaultRequestHeaders.Add("User-Agent", "UltraPlusManager.Linux");
    }

    public UE4SSUpdateService(IPathService pathService)
    {
        _pathService = pathService;
    }

    /// <summary>
    /// Resolves the game's UE4SS folder (the folder that contains UE4SS.dll),
    /// searching under Binaries/Win* the same way ModService locates the config file.
    /// </summary>
    internal static string? ResolveUE4SSPath(Game game)
    {
        if (game == null || string.IsNullOrEmpty(game.Path))
            return null;

        var executableDirectoryUE4SS = UltraPlusModManager.Services.ExecutableDirectoryLayout.GetUE4SSDirectory(
            game.Path, game.Config?.executable_directory);
        if (executableDirectoryUE4SS != null)
            return Directory.Exists(executableDirectoryUE4SS) ? executableDirectoryUE4SS : null;

        if (!string.IsNullOrWhiteSpace(game.Config?.exe_path))
        {
            var executable = Path.Combine(game.Path, game.Config.exe_path.Replace('\\', Path.DirectorySeparatorChar));
            var besideExecutable = Path.Combine(Path.GetDirectoryName(executable)!, "ue4ss");
            if (File.Exists(executable) && Directory.Exists(besideExecutable))
                return besideExecutable;
        }

        var ueGamePath = game.Config?.ue_game_path ?? "";
        var binariesPath = Path.Combine(game.Path, ueGamePath, "Binaries");
        if (!Directory.Exists(binariesPath))
            return null;

        string? winFolder;
        try
        {
            winFolder = Directory.GetDirectories(binariesPath, "Win*").FirstOrDefault();
        }
        catch
        {
            return null;
        }

        if (winFolder == null)
            return null;

        var ue4ssPath = Path.Combine(winFolder, "ue4ss");
        return Directory.Exists(ue4ssPath) ? ue4ssPath : null;
    }

    public async Task<UE4SSUpdateResult> UpdateGameAsync(Game game, CancellationToken cancellationToken = default)
    {
        var result = new UE4SSUpdateResult { GameDisplayName = game?.DisplayName ?? game?.Name };

        var ue4ssPath = ResolveUE4SSPath(game!);
        if (ue4ssPath == null)
        {
            result.Message = "Could not locate the UE4SS folder for this game.";
            return result;
        }

        var asset = await GetLatestAssetAsync(cancellationToken);
        if (asset == null || string.IsNullOrEmpty(asset.DownloadUrl))
        {
            result.Message = "Could not find the latest UE4SS build to download.";
            return result;
        }

        try
        {
            var localZip = await EnsureBuildDownloadedAsync(asset, cancellationToken);
            var targetDll = Path.Combine(ue4ssPath, DllFileName);
            ExtractDllFromZip(localZip, targetDll);

            result.Success = true;
            result.Message = $"Updated UE4SS from {asset.FileName}.";
        }
        catch (OperationCanceledException)
        {
            throw;
        }
        catch (Exception ex)
        {
            result.Message = ex.Message;
        }

        return result;
    }

    private async Task<UE4SSReleaseAsset?> GetLatestAssetAsync(CancellationToken cancellationToken)
    {
        try
        {
            var json = await HttpClientInstance.GetStringAsync(ReleaseApiUrl, cancellationToken);
            var release = JsonSerializer.Deserialize<GitHubRelease>(json, JsonOptions);

            var asset = release?.Assets?.FirstOrDefault(a =>
                !string.IsNullOrEmpty(a.Name) &&
                a.Name.StartsWith(StandardAssetPrefix, StringComparison.OrdinalIgnoreCase) &&
                a.Name.EndsWith(".zip", StringComparison.OrdinalIgnoreCase) &&
                !a.Name.Contains("Xinput", StringComparison.OrdinalIgnoreCase));

            if (asset == null)
                return null;

            return new UE4SSReleaseAsset
            {
                FileName = asset.Name!,
                DownloadUrl = asset.BrowserDownloadUrl!,
                Size = asset.Size
            };
        }
        catch (OperationCanceledException)
        {
            throw;
        }
        catch
        {
            return null;
        }
    }

    /// <summary>
    /// Returns a local path to the release zip, reusing the cached download when the
    /// release filename matches the last one fetched; otherwise downloads and caches it.
    /// </summary>
    private async Task<string> EnsureBuildDownloadedAsync(UE4SSReleaseAsset asset, CancellationToken cancellationToken)
    {
        Directory.CreateDirectory(CacheDirectory);
        var cachedZipPath = Path.Combine(CacheDirectory, asset.FileName);
        var cacheInfo = LoadCacheInfo();

        if (string.Equals(cacheInfo?.FileName, asset.FileName, StringComparison.OrdinalIgnoreCase)
            && File.Exists(cachedZipPath))
        {
            return cachedZipPath;
        }

        try
        {
            if (Directory.Exists(CacheDirectory))
                Directory.Delete(CacheDirectory, true);
        }
        catch { /* best-effort cleanup */ }
        Directory.CreateDirectory(CacheDirectory);

        await DownloadToFileAsync(asset, cachedZipPath, cancellationToken);
        SaveCacheInfo(new UE4SSCacheInfo { FileName = asset.FileName });
        return cachedZipPath;
    }

    private static async Task DownloadToFileAsync(UE4SSReleaseAsset asset, string destinationPath, CancellationToken cancellationToken)
    {
        try
        {
            using var response = await HttpClientInstance.GetAsync(asset.DownloadUrl, HttpCompletionOption.ResponseHeadersRead, cancellationToken);
            response.EnsureSuccessStatusCode();

            await using var contentStream = await response.Content.ReadAsStreamAsync(cancellationToken);
            await using var fileStream = new FileStream(destinationPath, FileMode.Create, FileAccess.Write, FileShare.None, bufferSize: 81920);
            await contentStream.CopyToAsync(fileStream, cancellationToken);
        }
        catch
        {
            try { if (File.Exists(destinationPath)) File.Delete(destinationPath); } catch { }
            throw;
        }
    }

    private static void ExtractDllFromZip(string zipFilePath, string targetDllPath)
    {
        using var fileStream = new FileStream(zipFilePath, FileMode.Open, FileAccess.Read, FileShare.Read, bufferSize: 81920);
        using var archive = new ZipArchive(fileStream, ZipArchiveMode.Read);

        var dllEntry = archive.Entries.FirstOrDefault(e =>
            e.FullName.Replace('\\', '/').EndsWith(DllEntryPathSuffix, StringComparison.OrdinalIgnoreCase))
            ?? archive.Entries.FirstOrDefault(e =>
                string.Equals(Path.GetFileName(e.FullName), DllFileName, StringComparison.OrdinalIgnoreCase));

        if (dllEntry == null)
            throw new Exception("UE4SS.dll was not found in the downloaded release.");

        Directory.CreateDirectory(Path.GetDirectoryName(targetDllPath)!);
        using var entryStream = dllEntry.Open();
        using var outStream = new FileStream(targetDllPath, FileMode.Create, FileAccess.Write, FileShare.None, bufferSize: 81920);
        entryStream.CopyTo(outStream);
    }

    private UE4SSCacheInfo? LoadCacheInfo()
    {
        try
        {
            var path = Path.Combine(_pathService.GetDataPath(), CacheMetadataFile);
            if (!File.Exists(path)) return null;
            return JsonSerializer.Deserialize<UE4SSCacheInfo>(File.ReadAllText(path), JsonOptions);
        }
        catch
        {
            return null;
        }
    }

    private void SaveCacheInfo(UE4SSCacheInfo info)
    {
        try
        {
            var path = Path.Combine(_pathService.GetDataPath(), CacheMetadataFile);
            File.WriteAllText(path, JsonSerializer.Serialize(info));
        }
        catch { /* best-effort cache bookkeeping */ }
    }

    private class GitHubRelease
    {
        [JsonPropertyName("assets")]
        public System.Collections.Generic.List<GitHubAsset>? Assets { get; set; }
    }

    private class GitHubAsset
    {
        [JsonPropertyName("name")]
        public string? Name { get; set; }

        [JsonPropertyName("browser_download_url")]
        public string? BrowserDownloadUrl { get; set; }

        [JsonPropertyName("size")]
        public long Size { get; set; }
    }
}
