using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Net.Http;
using System.Text.Json;
using System.Threading.Tasks;
using UltraPlusManager.Linux.Models;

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
    public async Task<bool> InstallFromS3Async(Game game)
    {
        if (game == null)
        {
            throw new ArgumentNullException(nameof(game));
        }

        if (string.IsNullOrEmpty(game.Path) || !Directory.Exists(game.Path))
        {
            Debug.WriteLine($"Game path not found: {game.Path}");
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
                Debug.WriteLine($"No mod versions available for {game.Name}");
                return false;
            }

            // Select the latest version (first in the list, sorted by date descending)
            var selectedVersion = availableVersions.First();

            return await InstallModVersionAsync(game, selectedVersion);
        }
        catch (Exception ex)
        {
            Debug.WriteLine($"InstallFromS3Async failed for {game.Name}: {ex.Message}");
            return false;
        }
    }

    /// <inheritdoc />
    public async Task<bool> InstallModVersionAsync(Game game, ModVersion modVersion)
    {
        if (game == null)
        {
            throw new ArgumentNullException(nameof(game));
        }

        if (modVersion == null)
        {
            throw new ArgumentNullException(nameof(modVersion));
        }

        if (string.IsNullOrEmpty(game.Path) || !Directory.Exists(game.Path))
        {
            Debug.WriteLine($"Game path not found: {game.Path}");
            return false;
        }

        try
        {
            // Download the mod
            var zipData = await DownloadModAsync(modVersion);
            if (zipData == null || zipData.Length == 0)
            {
                Debug.WriteLine($"Failed to download mod for {game.Name}");
                return false;
            }

            // Install the mod
            return await InstallModFromDataAsync(game, zipData, modVersion.Version);
        }
        catch (Exception ex)
        {
            Debug.WriteLine($"InstallModVersionAsync failed for {game.Name}: {ex.Message}");
            return false;
        }
    }

    /// <inheritdoc />
    public async Task<bool> InstallFromFileAsync(Game game, string zipFilePath)
    {
        if (game == null)
        {
            throw new ArgumentNullException(nameof(game));
        }

        if (string.IsNullOrEmpty(zipFilePath))
        {
            throw new ArgumentException("ZIP file path is required", nameof(zipFilePath));
        }

        if (!File.Exists(zipFilePath))
        {
            Debug.WriteLine($"ZIP file not found: {zipFilePath}");
            return false;
        }

        if (string.IsNullOrEmpty(game.Path) || !Directory.Exists(game.Path))
        {
            Debug.WriteLine($"Game path not found: {game.Path}");
            return false;
        }

        try
        {
            // Read the ZIP file
            var zipData = await File.ReadAllBytesAsync(zipFilePath);
            if (zipData.Length == 0)
            {
                Debug.WriteLine($"ZIP file is empty: {zipFilePath}");
                return false;
            }

            // Extract version from filename
            var version = ExtractVersionFromFileName(Path.GetFileName(zipFilePath));

            // Install the mod
            return await InstallModFromDataAsync(game, zipData, version);
        }
        catch (Exception ex)
        {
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
    public Task<bool> UninstallModAsync(Game game)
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

            // Delete all tracked files
            foreach (var filePath in metadata.InstalledFiles)
            {
                try
                {
                    if (File.Exists(filePath))
                    {
                        File.Delete(filePath);
                        Debug.WriteLine($"Deleted file: {filePath}");
                    }
                }
                catch (Exception ex)
                {
                    Debug.WriteLine($"Failed to delete {filePath}: {ex.Message}");
                    failedFiles.Add(filePath);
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
    public async Task<byte[]> DownloadModAsync(ModVersion modVersion)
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
            var data = await _httpClient.GetByteArrayAsync(modVersion.DownloadUrl);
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
    /// Installs mod files from downloaded ZIP data.
    /// </summary>
    private async Task<bool> InstallModFromDataAsync(Game game, byte[] zipData, string version)
    {
        var installedFiles = new List<string>();

        try
        {
            // Extract ZIP files
            var modFiles = ExtractZipFiles(zipData);
            if (modFiles.Count == 0)
            {
                Debug.WriteLine("No files found in mod archive");
                return false;
            }

            // Backup existing config if present
            var existingConfigPath = GetConfigFilePath(game);
            string? backupContent = null;
            if (!string.IsNullOrEmpty(existingConfigPath) && File.Exists(existingConfigPath))
            {
                backupContent = await File.ReadAllTextAsync(existingConfigPath);
            }

            // Install files
            // Resolve symlinks before extracting: game.Path is often reached through a
            // mount point or a symlinked Steam library on Linux, and the mod's internal
            // zip paths (e.g. "bin/x64/...") need to land under the real target directory,
            // not get appended onto a link. Matches Windows's GamePathService.GetInstallPath.
            var basePath = _pathResolutionService.ResolvePath(game.Path) ?? game.Path;
            foreach (var file in modFiles)
            {
                // Skip directory entries
                if (file.Key.EndsWith("/"))
                {
                    continue;
                }

                var relativePath = NormalizePath(file.Key);
                var targetPath = _pathService.CombinePath(basePath, relativePath);

                try
                {
                    // Create directory if needed
                    var targetDir = Path.GetDirectoryName(targetPath);
                    if (!string.IsNullOrEmpty(targetDir) && !Directory.Exists(targetDir))
                    {
                        Directory.CreateDirectory(targetDir);
                    }

                    // Write file
                    await File.WriteAllBytesAsync(targetPath, file.Value);
                    installedFiles.Add(targetPath);
                    Debug.WriteLine($"Installed: {targetPath}");
                }
                catch (Exception ex)
                {
                    Debug.WriteLine($"Failed to install {targetPath}: {ex.Message}");
                    throw;
                }
            }

            if (installedFiles.Count == 0)
            {
                Debug.WriteLine("No files were installed");
                return false;
            }

            // Merge config if we had a backup
            if (!string.IsNullOrEmpty(backupContent))
            {
                var newConfigPath = GetConfigFilePath(game);
                if (!string.IsNullOrEmpty(newConfigPath) && File.Exists(newConfigPath))
                {
                    // Save default config
                    var defaultPath = newConfigPath.Replace(".ini", ".default");
                    File.Copy(newConfigPath, defaultPath, true);

                    // Merge user settings
                    MergeConfigs(backupContent, newConfigPath);
                }
            }

            // Save install metadata
            SaveInstallMetadata(game, installedFiles, version);

            return true;
        }
        catch (Exception ex)
        {
            Debug.WriteLine($"InstallModFromDataAsync failed: {ex.Message}");

            // Clean up partially installed files
            foreach (var filePath in installedFiles)
            {
                try
                {
                    if (File.Exists(filePath))
                    {
                        File.Delete(filePath);
                    }
                }
                catch
                {
                    // Ignore cleanup errors
                }
            }

            return false;
        }
    }

    /// <summary>
    /// Extracts files from a ZIP archive.
    /// </summary>
    private Dictionary<string, byte[]> ExtractZipFiles(byte[] zipData)
    {
        var files = new Dictionary<string, byte[]>();

        try
        {
            using var stream = new MemoryStream(zipData);
            using var archive = new ZipArchive(stream, ZipArchiveMode.Read);

            if (archive.Entries.Count == 0)
            {
                throw new InvalidOperationException("The ZIP file appears to be empty or corrupted.");
            }

            foreach (var entry in archive.Entries)
            {
                try
                {
                    using var entryStream = entry.Open();
                    using var ms = new MemoryStream();
                    entryStream.CopyTo(ms);
                    files[entry.FullName] = ms.ToArray();
                }
                catch (Exception ex)
                {
                    Debug.WriteLine($"Failed to extract {entry.FullName}: {ex.Message}");
                    throw new InvalidOperationException($"Failed to extract '{entry.FullName}' from ZIP: {ex.Message}");
                }
            }

            Debug.WriteLine($"Extracted {files.Count} files from ZIP");
        }
        catch (Exception ex) when (!(ex is InvalidOperationException))
        {
            Debug.WriteLine($"ZIP extraction failed: {ex.Message}");
            throw new InvalidOperationException($"Invalid or corrupted ZIP file: {ex.Message}");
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
        string? winFolder = null;
        if (Directory.Exists(binariesPath))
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

    /// <summary>
    /// Normalizes a path to use forward slashes.
    /// </summary>
    private static string NormalizePath(string path)
    {
        return path.Replace('\\', '/');
    }

    public void Dispose()
    {
        _httpClient?.Dispose();
    }
}
