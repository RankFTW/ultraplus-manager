using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Net.Http;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using UltraPlusManager.Linux.Models;
using UltraPlusModManager.Services;

namespace UltraPlusManager.Linux.Services;

/// <summary>
/// Service for downloading, installing, and uninstalling mods from S3/CloudFront.
/// Tracks installed files in install_registry.json for safe uninstallation.
/// </summary>
public class ModService : IModService, IDisposable
{
    private readonly IPathService _pathService;
    private readonly IModVersionService _modVersionService;
    private readonly HttpClient _httpClient;
    private readonly IPathResolutionService _pathResolutionService = new PathResolutionService();
    private readonly string _installRegistryFileName = "install_registry.json";

    public string? LastInstallWarning { get; private set; }
    public string? LastInstallError { get; private set; }

    public ModService(IPathService pathService, IModVersionService modVersionService)
    {
        _pathService = pathService ?? throw new ArgumentNullException(nameof(pathService));
        _modVersionService = modVersionService ?? throw new ArgumentNullException(nameof(modVersionService));
        _httpClient = new HttpClient
        {
            Timeout = TimeSpan.FromMinutes(5) // Allow longer timeout for large mod downloads
        };
        _httpClient.DefaultRequestHeaders.Add("User-Agent", "UltraPlusManager.Linux/1.0");
    }

    /// <summary>
    /// Constructor for testing with custom HttpClient.
    /// </summary>
    public ModService(IPathService pathService, IModVersionService modVersionService, HttpClient httpClient)
    {
        _pathService = pathService ?? throw new ArgumentNullException(nameof(pathService));
        _modVersionService = modVersionService ?? throw new ArgumentNullException(nameof(modVersionService));
        _httpClient = httpClient ?? throw new ArgumentNullException(nameof(httpClient));
    }

    /// <inheritdoc />
    public async Task<bool> InstallModAsync(Game game)
    {
        // For the Linux version, we always download from S3
        // The Windows version has file picker option, but Linux version simplifies to S3 only
        return await InstallFromS3Async(game);
    }

    /// <inheritdoc />
    public async Task<bool> InstallFromS3Async(
        Game game,
        IProgress<ArchiveTransferProgress>? progress = null,
        CancellationToken cancellationToken = default,
        bool skipUE4SS = false)
    {
        if (game == null)
        {
            throw new ArgumentNullException(nameof(game));
        }

        LastInstallError = null;
        if (!string.IsNullOrWhiteSpace(game.ModSourceError))
        {
            LastInstallError = game.ModSourceError;
            Debug.WriteLine($"Blocked install due to ModSourceError for {game.Name}: {game.ModSourceError}");
            return false;
        }

        if (string.IsNullOrEmpty(game.Path) || !Directory.Exists(game.Path))
        {
            LastInstallError = $"Game path not found: {game.Path}";
            Debug.WriteLine(LastInstallError);
            return false;
        }

        try
        {
            // Get available versions
            var availableVersions = await _modVersionService.GetLast5VersionsAsync(
                game.Name, 
                game.Platform, 
                game.Config?.mod_filename_prefixes?.FirstOrDefault());

            if (availableVersions == null || availableVersions.Count == 0)
            {
                LastInstallError = $"No mod versions available for {game.DisplayName}.";
                Debug.WriteLine($"No mod versions available for {game.Name}");
                return false;
            }

            // Select the latest version (first in the list, sorted by date descending)
            var selectedVersion = availableVersions.First();

            return await InstallModVersionAsync(game, selectedVersion, progress, cancellationToken, skipUE4SS);
        }
        catch (Exception ex)
        {
            LastInstallError = ex.Message;
            Debug.WriteLine($"InstallFromS3Async failed for {game.Name}: {ex.Message}");
            return false;
        }
    }

    /// <inheritdoc />
    public async Task<bool> InstallModVersionAsync(
        Game game,
        ModVersion modVersion,
        IProgress<ArchiveTransferProgress>? progress = null,
        CancellationToken cancellationToken = default,
        bool skipUE4SS = false)
    {
        if (game == null)
        {
            throw new ArgumentNullException(nameof(game));
        }

        if (modVersion == null)
        {
            throw new ArgumentNullException(nameof(modVersion));
        }

        LastInstallError = null;
        if (!string.IsNullOrWhiteSpace(game.ModSourceError))
        {
            LastInstallError = game.ModSourceError;
            Debug.WriteLine($"Blocked install due to ModSourceError for {game.Name}: {game.ModSourceError}");
            return false;
        }

        if (string.IsNullOrEmpty(game.Path) || !Directory.Exists(game.Path))
        {
            LastInstallError = $"Game path not found: {game.Path}";
            Debug.WriteLine(LastInstallError);
            return false;
        }

        try
        {
            // Download the mod
            var archiveData = await DownloadModAsync(modVersion, progress, cancellationToken);
            if (archiveData == null || archiveData.Length == 0)
            {
                LastInstallError = $"Failed to download mod for {game.DisplayName}.";
                Debug.WriteLine($"Failed to download mod for {game.Name}");
                return false;
            }

            // Install the mod
            return await InstallModFromDataAsync(game, archiveData, modVersion.Version, progress, cancellationToken, skipUE4SS);
        }
        catch (Exception ex)
        {
            LastInstallError = ex.Message;
            Debug.WriteLine($"InstallModVersionAsync failed for {game.Name}: {ex.Message}");
            return false;
        }
    }

    /// <inheritdoc />
    public async Task<bool> InstallFromFileAsync(
        Game game,
        string archiveFilePath,
        IProgress<ArchiveTransferProgress>? progress = null,
        CancellationToken cancellationToken = default,
        bool skipUE4SS = false)
    {
        if (game == null)
        {
            throw new ArgumentNullException(nameof(game));
        }

        if (string.IsNullOrEmpty(archiveFilePath))
        {
            throw new ArgumentException("Archive file path is required", nameof(archiveFilePath));
        }

        LastInstallError = null;
        if (!string.IsNullOrWhiteSpace(game.ModSourceError))
        {
            LastInstallError = game.ModSourceError;
            Debug.WriteLine($"Blocked install due to ModSourceError for {game.Name}: {game.ModSourceError}");
            return false;
        }

        if (!File.Exists(archiveFilePath))
        {
            LastInstallError = $"Archive file not found: {archiveFilePath}";
            Debug.WriteLine(LastInstallError);
            return false;
        }

        if (string.IsNullOrEmpty(game.Path) || !Directory.Exists(game.Path))
        {
            LastInstallError = $"Game path not found: {game.Path}";
            Debug.WriteLine(LastInstallError);
            return false;
        }

        try
        {
            // Validate generic mod archive prefix for both standalone generic games and generic-overridden games.
            if (GenericGameService.UsesGenericMod(game) &&
                !Path.GetFileName(archiveFilePath).StartsWith(
                    game.Config?.mod_filename_prefixes?.FirstOrDefault() + " ", StringComparison.OrdinalIgnoreCase))
                throw new InvalidDataException("Choose the matching UE4_Generic or UE5_Generic archive for this game.");
            var archiveData = await File.ReadAllBytesAsync(archiveFilePath, cancellationToken);
            if (archiveData.Length == 0)
            {
                LastInstallError = $"Archive file is empty: {archiveFilePath}";
                Debug.WriteLine(LastInstallError);
                return false;
            }

            // Extract version from filename
            var version = ExtractVersionFromFileName(Path.GetFileName(archiveFilePath));

            // Install the mod
            return await InstallModFromDataAsync(game, archiveData, version, progress, cancellationToken, skipUE4SS);
        }
        catch (Exception ex)
        {
            LastInstallError = ex.Message;
            Debug.WriteLine($"InstallFromFileAsync failed for {game.Name}: {ex.Message}");
            return false;
        }
    }

    /// <summary>
    /// Extracts version from a mod filename.
    /// </summary>
    private static string ExtractVersionFromFileName(string fileName)
    {
        var nameWithoutExt = Path.GetFileNameWithoutExtension(fileName);
        var vIndex = nameWithoutExt.LastIndexOf(" v", StringComparison.OrdinalIgnoreCase);
        if (vIndex >= 0)
        {
            return nameWithoutExt.Substring(vIndex + 2)
                .Replace("-gamepass", "", StringComparison.OrdinalIgnoreCase)
                .Replace("_gamepass", "", StringComparison.OrdinalIgnoreCase);
        }
        return "Local File";
    }

    /// <inheritdoc />
    public Task<bool> UninstallModAsync(Game game, bool deleteUE4SS = true)
    {
        if (game == null)
        {
            throw new ArgumentNullException(nameof(game));
        }

        try
        {
            var registry = LoadInstallRegistry();

            if (!registry.Installations.ContainsKey(game.Name))
            {
                Debug.WriteLine($"No installation data found for {game.Name}");
                return Task.FromResult(false);
            }

            var metadata = registry.Installations[game.Name];
            var failedFiles = new List<string>();

            if (game.Config?.install_root_only == true || deleteUE4SS)
            {
                // Delete all tracked files
                foreach (var filePath in metadata.InstalledFiles)
                {
                    try
                    {
                        var resolved = _pathResolutionService.ResolvePath(filePath) ?? filePath;
                        if (File.Exists(resolved))
                        {
                            File.Delete(resolved);
                            Debug.WriteLine($"Deleted file: {resolved}");
                        }
                    }
                    catch (Exception ex)
                    {
                        Debug.WriteLine($"Failed to delete {filePath}: {ex.Message}");
                        failedFiles.Add(filePath);
                    }
                }
            }
            else
            {
                // Keep UE4SS runtime intact: remove only UltraPlusExtensions + tracked PAKs + launch script.
                var ue4ssPath = UE4SSUpdateService.ResolveUE4SSPath(game);
                var ultraPlusPath = ue4ssPath != null
                    ? Path.Combine(ue4ssPath, "Mods", "UltraPlusExtensions")
                    : null;
                if (ultraPlusPath != null)
                {
                    ultraPlusPath = _pathResolutionService.ResolvePath(ultraPlusPath) ?? ultraPlusPath;
                    if (Directory.Exists(ultraPlusPath))
                    {
                        try
                        {
                            Directory.Delete(ultraPlusPath, true);
                            Debug.WriteLine($"Deleted UltraPlus folder: {ultraPlusPath}");
                        }
                        catch (Exception ex)
                        {
                            Debug.WriteLine($"Failed to delete {ultraPlusPath}: {ex.Message}");
                            failedFiles.Add(ultraPlusPath);
                        }
                    }
                }

                foreach (var filePath in metadata.InstalledFiles)
                {
                    try
                    {
                        var resolved = _pathResolutionService.ResolvePath(filePath) ?? filePath;
                        var isLaunchScript = !string.IsNullOrWhiteSpace(game.Config?.launch_script) &&
                            Path.GetFileName(resolved).Equals(game.Config.launch_script, StringComparison.OrdinalIgnoreCase);
                        var isPakOrUPlus = resolved.Contains("Content\\Paks", StringComparison.OrdinalIgnoreCase) ||
                            resolved.Contains("Content/Paks", StringComparison.OrdinalIgnoreCase) ||
                            resolved.Contains("UltraPlusExtensions", StringComparison.OrdinalIgnoreCase);
                        if (File.Exists(resolved) && (isLaunchScript || isPakOrUPlus))
                        {
                            File.Delete(resolved);
                            Debug.WriteLine($"Deleted Ultra+ file: {resolved}");
                        }
                    }
                    catch (Exception ex)
                    {
                        Debug.WriteLine($"Failed to delete {filePath}: {ex.Message}");
                        failedFiles.Add(filePath);
                    }
                }
            }

            // Remove from registry even if some files failed to delete
            registry.Installations.Remove(game.Name);
            SaveInstallRegistry(registry);

            if (failedFiles.Count > 0)
            {
                Debug.WriteLine($"Partially uninstalled {game.Name}. Failed to delete {failedFiles.Count} files.");
            }

            return Task.FromResult(true);
        }
        catch (Exception ex)
        {
            Debug.WriteLine($"UninstallModAsync failed for {game.Name}: {ex.Message}");
            return Task.FromResult(false);
        }
    }

    /// <inheritdoc />
    public async Task<byte[]> DownloadModAsync(
        ModVersion modVersion,
        IProgress<ArchiveTransferProgress>? progress = null,
        CancellationToken cancellationToken = default)
    {
        if (modVersion == null)
        {
            throw new ArgumentNullException(nameof(modVersion));
        }

        if (string.IsNullOrEmpty(modVersion.DownloadUrl))
        {
            throw new ArgumentException("ModVersion.DownloadUrl is required", nameof(modVersion));
        }

        try
        {
            Debug.WriteLine($"Downloading mod from: {modVersion.DownloadUrl}");
            var data = await ArchiveDownload.DownloadBytesAsync(
                _httpClient, modVersion.DownloadUrl, modVersion.Size, progress, cancellationToken);
            Debug.WriteLine($"Downloaded {data.Length} bytes");
            return data;
        }
        catch (Exception ex)
        {
            Debug.WriteLine($"Failed to download mod: {ex.Message}");
            throw;
        }
    }

    /// <inheritdoc />
    public bool IsModInstalled(string gameName)
    {
        if (string.IsNullOrEmpty(gameName))
        {
            return false;
        }

        var registry = LoadInstallRegistry();
        return registry.Installations.ContainsKey(gameName);
    }

    /// <inheritdoc />
    public string? GetInstalledVersion(Game game)
    {
        if (game == null || string.IsNullOrEmpty(game.Path))
        {
            return null;
        }

        // First, try to read from UltraPlus_version.txt in the config directory
        var versionFromFile = ReadVersionFromFile(game);
        if (!string.IsNullOrEmpty(versionFromFile))
        {
            return versionFromFile;
        }

        // Fall back to install registry
        var registry = LoadInstallRegistry();
        if (registry.Installations.TryGetValue(game.Name, out var metadata))
        {
            return metadata.Version;
        }

        return null;
    }

    /// <summary>
    /// Reads the installed version from UltraPlus_version.txt file.
    /// </summary>
    private string? ReadVersionFromFile(Game game)
    {
        try
        {
            // Look for UltraPlus_version.txt in the UltraPlusExtensions/Scripts directory
            var configDir = GetConfigDirectory(game);
            if (string.IsNullOrEmpty(configDir))
            {
                return null;
            }

            var versionFilePath = _pathService.CombinePath(configDir, "UltraPlus_version.txt");
            if (File.Exists(versionFilePath))
            {
                var version = File.ReadAllText(versionFilePath).Trim();
                if (!string.IsNullOrEmpty(version))
                {
                    return version;
                }
            }
        }
        catch (Exception ex)
        {
            Debug.WriteLine($"Failed to read version file: {ex.Message}");
        }

        return null;
    }

    /// <summary>
    /// Gets the config directory path for a game (where UltraPlusConfig.ini lives).
    /// </summary>
    private string? GetConfigDirectory(Game game)
    {
        if (game?.Config == null || string.IsNullOrEmpty(game.Path))
        {
            return null;
        }

        // For games with install_root_only, config is in the root
        if (game.Config.install_root_only)
        {
            return game.Path;
        }

        // Games whose UE4SS-loading executable sits outside Binaries/Win* declare executable_directory
        var executableDirectoryUE4SS = UltraPlusModManager.Services.ExecutableDirectoryLayout.GetUE4SSDirectory(
            game.Path, game.Config.executable_directory);
        if (executableDirectoryUE4SS != null)
        {
            return Path.GetDirectoryName(UltraPlusModManager.Services.ExecutableDirectoryLayout.GetConfigPath(executableDirectoryUE4SS));
        }

        // Generic / overridden games locate UE4SS directly beside their resolved executable
        if (GenericGameService.UsesGenericMod(game) && !string.IsNullOrWhiteSpace(game.Config.exe_path))
        {
            var exeDir = Path.GetDirectoryName(Path.Combine(game.Path, game.Config.exe_path.Replace('\\', Path.DirectorySeparatorChar)));
            if (!string.IsNullOrEmpty(exeDir))
            {
                return _pathService.CombinePath(exeDir, "ue4ss", "Mods", "UltraPlusExtensions", "scripts", "config");
            }
        }

        // Standard UE4SS path: {GamePath}/{ue_game_path}/Binaries/Win64/ue4ss/Mods/UltraPlusExtensions/scripts/config
        var ueGamePath = game.Config.ue_game_path ?? game.Name;
        return _pathService.CombinePath(
            game.Path,
            ueGamePath,
            "Binaries",
            "Win64",
            "ue4ss",
            "Mods",
            "UltraPlusExtensions",
            "scripts",
            "config");
    }

    /// <summary>
    /// Installs mod files from downloaded or locally read archive data (ZIP or 7z). Files are
    /// written through <see cref="ArchiveInstallTransaction"/>, so a cancelled or failed install
    /// restores the files it replaced.
    /// </summary>
    private async Task<bool> InstallModFromDataAsync(
        Game game,
        byte[] archiveData,
        string version,
        IProgress<ArchiveTransferProgress>? progress,
        CancellationToken cancellationToken,
        bool skipUE4SS = false)
    {
        LastInstallWarning = null;
        LastInstallError = null;
        using var transaction = new ArchiveInstallTransaction();

        try
        {
            // Extract archive files off the caller's (UI) thread so progress can render
            var modFiles = await Task.Run(() => ExtractArchiveFiles(archiveData, progress, cancellationToken));
            if (modFiles.Count == 0)
            {
                LastInstallError = "No files found in mod archive.";
                Debug.WriteLine("No files found in mod archive");
                return false;
            }

            // Backup existing config if present
            var existingConfigPath = GetConfigFilePath(game);
            string? backupContent = null;
            if (!string.IsNullOrEmpty(existingConfigPath) && File.Exists(existingConfigPath))
            {
                backupContent = await File.ReadAllTextAsync(existingConfigPath, cancellationToken);
            }

            // Install files
            // Resolve symlinks before extracting: game.Path is often reached through a
            // mount point or a symlinked Steam library on Linux, and the mod's internal
            // zip paths (e.g. "bin/x64/...") need to land under the real target directory,
            // not get appended onto a link. Matches Windows's GamePathService.GetInstallPath.
            var basePath = _pathResolutionService.ResolvePath(game.Path) ?? game.Path;
            var usesGeneric = GenericGameService.UsesGenericMod(game);
            var genericExecutable = usesGeneric
                ? Path.Combine(basePath, (game.Config?.exe_path ?? "").Replace('\\', Path.DirectorySeparatorChar))
                : null;
            if (genericExecutable != null && !File.Exists(genericExecutable))
                throw new InvalidOperationException("The generic game's executable is missing. Use Change Mod Source or select its install folder again.");

            var filterUserManagedUE4SS = skipUE4SS && game.Config?.install_root_only != true;
            await Task.Run(() =>
            {
                foreach (var file in modFiles)
                {
                    var relativePath = ArchivePathSafety.ValidateEntryPath(file.Key);
                    if (filterUserManagedUE4SS &&
                        !UltraPlusArchiveFileFilter.ShouldInstallWithUserManagedUE4SS(relativePath, game.Config?.launch_script))
                    {
                        continue;
                    }

                    var targetPath = genericExecutable == null
                        ? _pathService.CombinePath(basePath, relativePath)
                        : UltraPlusModManager.Services.ModArchivePathMapper.ResolveDestinationPath(
                            relativePath, basePath, basePath, genericExecutable, false);
                    if (string.IsNullOrEmpty(targetPath))
                        continue;
                    ArchivePathSafety.EnsureWithinRoot(basePath, targetPath);

                    using var content = new MemoryStream(file.Value, writable: false);
                    transaction.WriteFile(targetPath, content, cancellationToken);
                    Debug.WriteLine($"Installed: {targetPath}");
                }
            }, cancellationToken);

            var installedFiles = transaction.WrittenFiles.ToList();
            if (installedFiles.Count == 0)
            {
                LastInstallError = "No files were installed from the archive.";
                Debug.WriteLine("No files were installed");
                return false;
            }

            // Always snapshot pristine shipped defaults into .default, then merge any prior user settings.
            var newConfigPath = GetConfigFilePath(game);
            if (!string.IsNullOrEmpty(newConfigPath) && File.Exists(newConfigPath))
            {
                var defaultPath = newConfigPath.Replace(".ini", ".default");
                File.Copy(newConfigPath, defaultPath, true);
                if (!installedFiles.Contains(defaultPath, StringComparer.Ordinal))
                    installedFiles.Add(defaultPath);

                if (!string.IsNullOrEmpty(backupContent))
                {
                    MergeConfigs(backupContent, newConfigPath);
                }
            }

            // Save install metadata
            SaveInstallMetadata(game, installedFiles, version);
            transaction.Commit();

            // Preference errors are non-fatal: do not run installation cleanup for them.
            try
            {
                var console = new UltraPlusModManager.Services.ConsoleConfigurationService(_pathService.GetDataPath());
                console.Reapply(game.Name, UE4SSUpdateService.ResolveUE4SSPath(game));
            }
            catch (Exception exception)
            {
                LastInstallWarning = "Saved console settings could not be reapplied. They remain saved. Review Console Settings before launching. " + exception.Message;
                Debug.WriteLine($"Console preference restore failed for {game.Name}: {exception.Message}");
            }

            return true;
        }
        catch (Exception ex)
        {
            // Disposing the uncommitted transaction rolls the install back.
            LastInstallError = ex.Message;
            Debug.WriteLine($"InstallModFromDataAsync failed, rolling back: {ex.Message}");
            return false;
        }
    }

    /// <summary>
    /// Extracts every file from a ZIP or 7z archive into memory, keyed by archive path.
    /// </summary>
    private Dictionary<string, byte[]> ExtractArchiveFiles(
        byte[] archiveData,
        IProgress<ArchiveTransferProgress>? progress,
        CancellationToken cancellationToken)
    {
        var files = new Dictionary<string, byte[]>();

        try
        {
            using var archive = ModArchive.Open(archiveData);

            if (archive.Files.Count == 0)
            {
                throw new InvalidOperationException("The archive appears to be empty or corrupted.");
            }

            archive.ReadFiles((entry, openEntry) =>
            {
                try
                {
                    using var entryStream = openEntry();
                    using var ms = new MemoryStream();
                    entryStream.CopyTo(ms);
                    files[entry.FullName] = ms.ToArray();
                }
                catch (Exception ex) when (ex is not OperationCanceledException)
                {
                    Debug.WriteLine($"Failed to extract {entry.FullName}: {ex.Message}");
                    throw new InvalidOperationException($"Failed to extract '{entry.FullName}' from the archive: {ex.Message}");
                }
            }, progress, cancellationToken);

            Debug.WriteLine($"Extracted {files.Count} files from archive");
        }
        catch (Exception ex) when (ex is not InvalidOperationException and not OperationCanceledException)
        {
            Debug.WriteLine($"Archive extraction failed: {ex.Message}");
            throw new InvalidOperationException($"Invalid or corrupted archive: {ex.Message}");
        }

        return files;
    }

    /// <summary>
    /// Gets the path to the UltraPlusConfig.ini file for a game.
    /// Searches multiple possible locations to find the config file.
    /// </summary>
    private string? GetConfigFilePath(Game game)
    {
        if (game == null || string.IsNullOrEmpty(game.Path))
        {
            return null;
        }

        var ueGamePath = game.Config?.ue_game_path ?? "";
        var contentPath = Path.Combine(game.Path, ueGamePath);
        var binariesPath = Path.Combine(contentPath, "Binaries");
        
        // Find Win folder (Win64, WinGDK, etc.)
        string? winFolder = UltraPlusModManager.Services.ExecutableDirectoryLayout.GetDirectory(
                game.Path, game.Config?.executable_directory)
            ?? (GenericGameService.UsesGenericMod(game)
                ? Path.GetDirectoryName(Path.Combine(game.Path, (game.Config?.exe_path ?? "").Replace('\\', Path.DirectorySeparatorChar))) : null);
        if (winFolder == null && Directory.Exists(binariesPath))
        {
            try
            {
                var winFolders = Directory.GetDirectories(binariesPath, "Win*");
                winFolder = winFolders.FirstOrDefault();
            }
            catch { }
        }

        var possiblePaths = new List<string>();
        
        // UE4SS location (preferred) - inside Win folder
        if (winFolder != null)
        {
            possiblePaths.Add(Path.Combine(winFolder, "ue4ss", "Mods", "UltraPlusExtensions", "scripts", "config", "UltraPlusConfig.ini"));
            // Legacy location next to executable
            possiblePaths.Add(Path.Combine(winFolder, "UltraPlusConfig.ini"));
        }
        
        // Also check directly in game path for simpler structures
        possiblePaths.Add(Path.Combine(game.Path, "ue4ss", "Mods", "UltraPlusExtensions", "scripts", "config", "UltraPlusConfig.ini"));
        possiblePaths.Add(Path.Combine(game.Path, "Binaries", "Win64", "ue4ss", "Mods", "UltraPlusExtensions", "scripts", "config", "UltraPlusConfig.ini"));
        possiblePaths.Add(Path.Combine(game.Path, "Binaries", "Win64", "UltraPlusConfig.ini"));

        foreach (var path in possiblePaths)
        {
            // Normalize path for Linux
            var normalizedPath = path.Replace('\\', '/');
            if (File.Exists(normalizedPath))
            {
                Debug.WriteLine($"Found config at: {normalizedPath}");
                return normalizedPath;
            }
        }

        // Return the first path as the expected location (even if it doesn't exist yet)
        if (possiblePaths.Count > 0)
        {
            return possiblePaths[0].Replace('\\', '/');
        }

        return null;
    }

    /// <summary>
    /// Merges user settings from backup into the new config file.
    /// Preserves user values for keys that exist in both configs.
    /// </summary>
    private void MergeConfigs(string backupContent, string currentPath)
    {
        if (!currentPath.EndsWith("UltraPlusConfig.ini", StringComparison.OrdinalIgnoreCase))
        {
            return;
        }

        try
        {
            // Read backup and current as lines (matching Windows implementation)
            var backupLines = backupContent.Split(new[] { '\r', '\n' }, StringSplitOptions.None)
                .Where(l => !string.IsNullOrEmpty(l)).ToArray();
            var currentLines = File.ReadAllLines(currentPath).ToList();
            
            // For each line in backup, if it's a key=value, update the current config
            foreach (var line in backupLines)
            {
                if (line.Contains("=") && !line.TrimStart().StartsWith(";"))
                {
                    var key = line.Split('=')[0];
                    var existingIndex = currentLines.FindIndex(l => l.StartsWith(key + "="));
                    if (existingIndex >= 0)
                    {
                        currentLines[existingIndex] = line;
                    }
                }
            }
            
            File.WriteAllLines(currentPath, currentLines);
            Debug.WriteLine($"Merged config: {currentPath}");
        }
        catch (Exception ex)
        {
            Debug.WriteLine($"Failed to merge configs: {ex.Message}");
        }
    }

    /// <summary>
    /// Merges user settings from backup content into new config content.
    /// Preserves user values for keys that exist in both configs.
    /// New keys from the new config are kept.
    /// Keys only in the backup (not in new config) are not added.
    /// This method is public static for testability.
    /// </summary>
    /// <param name="backupContent">The user's existing config content (backup).</param>
    /// <param name="newConfigContent">The new config content from the mod.</param>
    /// <returns>The merged config content.</returns>
    public static string MergeConfigContents(string backupContent, string newConfigContent)
    {
        if (string.IsNullOrEmpty(backupContent))
        {
            return newConfigContent ?? string.Empty;
        }

        if (string.IsNullOrEmpty(newConfigContent))
        {
            return string.Empty;
        }

        // Parse backup content to extract user values (key=value pairs)
        var userValues = new Dictionary<string, string>(StringComparer.Ordinal);
        var backupLines = backupContent.Split(new[] { '\r', '\n' }, StringSplitOptions.None);

        foreach (var line in backupLines)
        {
            // Skip comments and empty lines
            if (string.IsNullOrWhiteSpace(line) || line.TrimStart().StartsWith(";"))
            {
                continue;
            }

            // Parse key=value - use Split with limit to handle values containing '='
            if (line.Contains("="))
            {
                var key = line.Split('=')[0];
                var equalsIndex = line.IndexOf('=');
                var value = line.Substring(equalsIndex + 1);
                userValues[key] = value;
            }
        }

        // Process new config lines and merge user values
        var currentLines = newConfigContent.Split(new[] { '\r', '\n' }, StringSplitOptions.None).ToList();

        for (int i = 0; i < currentLines.Count; i++)
        {
            var line = currentLines[i];
            
            // Skip comments and empty lines
            if (string.IsNullOrWhiteSpace(line) || line.TrimStart().StartsWith(";"))
            {
                continue;
            }

            // Parse key=value
            if (line.Contains("="))
            {
                var key = line.Split('=')[0];

                // If user had a value for this key, use their value
                if (userValues.TryGetValue(key, out var userValue))
                {
                    currentLines[i] = $"{key}={userValue}";
                }
            }
        }

        return string.Join(Environment.NewLine, currentLines);
    }

    /// <summary>
    /// Saves installation metadata to the registry.
    /// </summary>
    private void SaveInstallMetadata(Game game, List<string> installedFiles, string version)
    {
        var registry = LoadInstallRegistry();

        registry.Installations[game.Name] = new InstallMetadata
        {
            Version = version,
            InstalledDate = DateTime.UtcNow,
            InstalledFiles = installedFiles
        };

        SaveInstallRegistry(registry);
        Debug.WriteLine($"Saved install metadata for {game.Name}: {installedFiles.Count} files, version {version}");
    }

    /// <summary>
    /// Loads the install registry from disk.
    /// </summary>
    private InstallRegistry LoadInstallRegistry()
    {
        try
        {
            var registryPath = GetInstallRegistryPath();
            if (File.Exists(registryPath))
            {
                var json = File.ReadAllText(registryPath);
                var registry = JsonSerializer.Deserialize<InstallRegistry>(json);
                return registry ?? new InstallRegistry();
            }
        }
        catch (Exception ex)
        {
            Debug.WriteLine($"Failed to load install registry: {ex.Message}");
        }

        return new InstallRegistry();
    }

    /// <summary>
    /// Saves the install registry to disk.
    /// </summary>
    private void SaveInstallRegistry(InstallRegistry registry)
    {
        try
        {
            var registryPath = GetInstallRegistryPath();
            var options = new JsonSerializerOptions { WriteIndented = true };
            var json = JsonSerializer.Serialize(registry, options);
            File.WriteAllText(registryPath, json);
        }
        catch (Exception ex)
        {
            Debug.WriteLine($"Failed to save install registry: {ex.Message}");
        }
    }

    /// <summary>
    /// Gets the path to the install registry file.
    /// </summary>
    private string GetInstallRegistryPath()
    {
        return _pathService.CombinePath(_pathService.GetDataPath(), _installRegistryFileName);
    }


    public void Dispose()
    {
        _httpClient?.Dispose();
    }
}
