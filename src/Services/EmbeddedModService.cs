using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Threading.Tasks;
using UltraPlusModManager.Models;
using Microsoft.UI.Xaml;

namespace UltraPlusModManager.Services
{
    public class EmbeddedModService
    {
        private readonly IPathResolutionService _pathService;
        private bool _skipUE4SS = false;

        public EmbeddedModService() : this(new PathResolutionService())
        {
        }

        public EmbeddedModService(IPathResolutionService pathService)
        {
            _pathService = pathService ?? new PathResolutionService();
        }

        public async Task<bool> InstallMod(Game game)
        {
            Windows.Storage.StorageFile file = null;
            bool skipUE4SS = false;
            bool downloadFromS3 = false;
            
            if (game.Config?.install_root_only != true)
            {
                var stackPanel = new Microsoft.UI.Xaml.Controls.StackPanel();
                var checkBox = new Microsoft.UI.Xaml.Controls.CheckBox()
                {
                    Content = "I manage my own UE4SS, only install U+ files. Do not select this if you don't know what UE4SS is.",
                    Margin = new Microsoft.UI.Xaml.Thickness(0, 10, 0, 0)
                };
                stackPanel.Children.Add(new Microsoft.UI.Xaml.Controls.TextBlock() { Text = "Choose installation method:" });
                stackPanel.Children.Add(checkBox);
                
                var optionsDialog = new Microsoft.UI.Xaml.Controls.ContentDialog()
                {
                    Title = "Install Ultra+ Mod",
                    Content = stackPanel,
                    PrimaryButtonText = "Download Latest",
                    SecondaryButtonText = "Browse File",
                    CloseButtonText = "Cancel",
                    XamlRoot = App.MainWindow.Content.XamlRoot
                };
                
                var result = await optionsDialog.ShowAsync();
                if (result == Microsoft.UI.Xaml.Controls.ContentDialogResult.None) return false;
                
                skipUE4SS = checkBox.IsChecked == true;
                downloadFromS3 = result == Microsoft.UI.Xaml.Controls.ContentDialogResult.Primary;
                
                if (!downloadFromS3)
                {
                    var picker = new Windows.Storage.Pickers.FileOpenPicker();
                    picker.FileTypeFilter.Add(".zip");
                    picker.SuggestedStartLocation = Windows.Storage.Pickers.PickerLocationId.Downloads;
                    var hwnd = WinRT.Interop.WindowNative.GetWindowHandle(App.MainWindow);
                    WinRT.Interop.InitializeWithWindow.Initialize(picker, hwnd);
                    file = await picker.PickSingleFileAsync();
                    if (file == null) return false;
                }
            }
            else
            {
                var dialog = new Microsoft.UI.Xaml.Controls.ContentDialog()
                {
                    Title = "Install Ultra+ Mod",
                    Content = "Choose installation method:",
                    PrimaryButtonText = "Download Latest",
                    SecondaryButtonText = "Browse File",
                    CloseButtonText = "Cancel",
                    XamlRoot = App.MainWindow.Content.XamlRoot
                };
                
                var result = await dialog.ShowAsync();
                if (result == Microsoft.UI.Xaml.Controls.ContentDialogResult.None) return false;
                
                downloadFromS3 = result == Microsoft.UI.Xaml.Controls.ContentDialogResult.Primary;
                
                if (!downloadFromS3)
                {
                    var picker = new Windows.Storage.Pickers.FileOpenPicker();
                    picker.FileTypeFilter.Add(".zip");
                    picker.SuggestedStartLocation = Windows.Storage.Pickers.PickerLocationId.Downloads;
                    var hwnd = WinRT.Interop.WindowNative.GetWindowHandle(App.MainWindow);
                    WinRT.Interop.InitializeWithWindow.Initialize(picker, hwnd);
                    file = await picker.PickSingleFileAsync();
                    if (file == null) return false;
                }
            }
            
            _skipUE4SS = skipUE4SS;
            
            if (downloadFromS3)
            {
                return await InstallFromS3(game);
            }
            
            return await InstallFromFileWithPicker(game, file);
        }
        
        public async Task<bool> InstallRayReconstructionDll(Game game)
        {
            var dllDir = GamePathService.FindDlssDllDirectory(game);
            if (dllDir == null)
            {
                throw new Exception("Could not locate DLSS directory in game files.");
            }
            
            var targetPath = Path.Combine(dllDir, "nvngx_dlssd.dll");
            
            using var client = new System.Net.Http.HttpClient();
            client.DefaultRequestHeaders.Add("User-Agent", "UltraPlusModManager/1.0");
            var dllData = await client.GetByteArrayAsync("https://d25cpafae92g0h.cloudfront.net/nvngx_dlssd.dll");
            
            await File.WriteAllBytesAsync(targetPath, dllData);
            
            if (!string.IsNullOrEmpty(game.Config?.dlss_dll_path))
            {
                game.CachedDlssDllPath = dllDir;
            }
            
            return true;
        }
        
        public async Task<bool> InstallFromS3(Game game)
        {
            try
            {
                var updateService = new UpdateService();
                await updateService.UpdateManifests();
                
                var versionService = new ModVersionService();
                var availableVersions = await versionService.GetLast5VersionsAsync(game.Name, game.Platform, game.Config?.mod_filename_prefixes?.FirstOrDefault());
                
                if (!availableVersions.Any())
                {
                    var dialog = new Microsoft.UI.Xaml.Controls.ContentDialog()
                    {
                        Title = "No Mods Available",
                        Content = $"No Ultra+ mods found for {game.DisplayName} in the online repository.",
                        CloseButtonText = "OK",
                        XamlRoot = App.MainWindow.Content.XamlRoot
                    };
                    await dialog.ShowAsync();
                    return false;
                }
                
                var selectedMod = await ShowVersionSelectionDialog(game, availableVersions);
                if (selectedMod == null) return false;
                
                var s3Service = new S3ModService();
                var zipData = await s3Service.DownloadModAsync(selectedMod);
                
                return await InstallModFromData(game, zipData, selectedMod.Version);
            }
            catch (Exception ex)
            {
                var dialog = new Microsoft.UI.Xaml.Controls.ContentDialog()
                {
                    Title = "Download Failed",
                    Content = $"Failed to download mod: {ex.Message}",
                    CloseButtonText = "OK",
                    XamlRoot = App.MainWindow.Content.XamlRoot
                };
                await dialog.ShowAsync();
                return false;
            }
        }
        
        public async Task<bool> InstallFromFileWithPicker(Game game, Windows.Storage.StorageFile file)
        {
            try
            {
                if (file == null) return false;
                
                System.Diagnostics.Debug.WriteLine($"File picked: {file.Name}");
                
                if (game.Config?.mod_filename_prefixes?.Any() == true)
                {
                    var hasPrefix = game.Config.mod_filename_prefixes.Any(prefix => 
                        file.Name.Contains(prefix, StringComparison.OrdinalIgnoreCase));
                    
                    if (!hasPrefix)
                    {
                        var requiredText = string.Join("' or '", game.Config.mod_filename_prefixes);
                        
                        var dialog = new Microsoft.UI.Xaml.Controls.ContentDialog()
                        {
                            Title = "Invalid Mod File",
                            Content = $"Selected file must contain '{requiredText}' in the filename.",
                            CloseButtonText = "OK",
                            XamlRoot = App.MainWindow.Content.XamlRoot
                        };
                        await dialog.ShowAsync();
                        return false;
                    }
                }
                else
                {
                    var hasGameName = file.Name.Contains(game.Name, StringComparison.OrdinalIgnoreCase);
                    var hasUltra = file.Name.Contains("Ultra", StringComparison.OrdinalIgnoreCase);
                    var hasGamePass = file.Name.Contains("gamepass", StringComparison.OrdinalIgnoreCase);
                    
                    if (!hasGameName || !hasUltra || (game.Platform == "GamePass" && !hasGamePass))
                    {
                        var requiredText = game.Platform == "GamePass" 
                            ? $"'{game.Name}', 'Ultra', and 'gamepass'"
                            : $"'{game.Name}' and 'Ultra'";
                        
                        var dialog = new Microsoft.UI.Xaml.Controls.ContentDialog()
                        {
                            Title = "Invalid Mod File",
                            Content = $"Selected file must contain {requiredText} in the filename.",
                            CloseButtonText = "OK",
                            XamlRoot = App.MainWindow.Content.XamlRoot
                        };
                        await dialog.ShowAsync();
                        return false;
                    }
                }
                
                System.Diagnostics.Debug.WriteLine("Calling InstallModFromFile...");
                
                var version = ExtractVersionFromFilename(file.Name);
                return await InstallModFromFile(game, file.Path, version);
            }
            catch (Exception ex)
            {
                System.Diagnostics.Debug.WriteLine($"InstallFromFile error: {ex.Message}\n{ex.StackTrace}");
                App.MainWindow.DispatcherQueue.TryEnqueue(async () =>
                {
                    var dialog = new Microsoft.UI.Xaml.Controls.ContentDialog()
                    {
                        Title = "File Installation Failed",
                        Content = ex.Message,
                        CloseButtonText = "OK",
                        XamlRoot = App.MainWindow.Content.XamlRoot
                    };
                    await dialog.ShowAsync();
                });
                return false;
            }
        }
        
        /// <summary>
        /// Installs a mod by streaming directly from a local zip file path.
        /// Avoids loading the entire zip into memory.
        /// </summary>
        private async Task<bool> InstallModFromFile(Game game, string zipFilePath, string version)
        {
            try
            {
                System.Diagnostics.Debug.WriteLine($"Starting InstallModFromFile from {zipFilePath}...");
                
                var result = await Task.Run(() => {
                    var configPath = game.GetConfigPath();
                    var hasExistingConfig = configPath != null && File.Exists(configPath);
                    string backupContent = null;
                    string backupKeybinds = null;
                    
                    if (hasExistingConfig)
                    {
                        backupContent = File.ReadAllText(configPath);
                        var keybindsPath = Path.Combine(Path.GetDirectoryName(configPath), "keybinds.ini");
                        if (File.Exists(keybindsPath))
                        {
                            backupKeybinds = File.ReadAllText(keybindsPath);
                        }
                    }
                    
                    System.Diagnostics.Debug.WriteLine("Installing files...");
                    var success = InstallModFiles(game, zipFilePath, version);
                    System.Diagnostics.Debug.WriteLine($"Install result: {success}");
                    
                    if (success)
                    {
                        var newConfigPath = game.GetConfigPath();
                        if (newConfigPath != null && File.Exists(newConfigPath))
                        {
                            var defaultPath = newConfigPath.Replace(".ini", ".default");
                            File.Copy(newConfigPath, defaultPath, true);
                            
                            if (hasExistingConfig)
                            {
                                var tempBackupPath = newConfigPath + ".temp";
                                File.WriteAllText(tempBackupPath, backupContent);
                                MergeConfigs(tempBackupPath, newConfigPath);
                                File.Delete(tempBackupPath);
                                
                                if (backupKeybinds != null)
                                {
                                    var keybindsPath = Path.Combine(Path.GetDirectoryName(newConfigPath), "keybinds.ini");
                                    File.WriteAllText(keybindsPath, backupKeybinds);
                                }
                            }
                        }
                    }
                    
                    return success;
                });
                
                System.Diagnostics.Debug.WriteLine("InstallModFromFile complete");
                return result;
            }
            catch (Exception ex)
            {
                System.Diagnostics.Debug.WriteLine($"InstallModFromFile error: {ex.Message}\n{ex.StackTrace}");
                App.MainWindow.DispatcherQueue.TryEnqueue(async () =>
                {
                    var dialog = new Microsoft.UI.Xaml.Controls.ContentDialog()
                    {
                        Title = "Installation Failed",
                        Content = ex.Message,
                        CloseButtonText = "OK",
                        XamlRoot = App.MainWindow.Content.XamlRoot
                    };
                    await dialog.ShowAsync();
                });
                return false;
            }
        }

        private async Task<bool> InstallModFromData(Game game, byte[] zipData, string version)
        {
            // Save to temp file and use streaming extraction to avoid MemoryStream size limits
            var tempFile = Path.Combine(Path.GetTempPath(), $"umm_mod_{Guid.NewGuid()}.zip");
            try
            {
                System.Diagnostics.Debug.WriteLine("Starting InstallModFromData...");
                await File.WriteAllBytesAsync(tempFile, zipData);
                
                var result = await Task.Run(() => {
                    var configPath = game.GetConfigPath();
                    var hasExistingConfig = configPath != null && File.Exists(configPath);
                    string backupContent = null;
                    string backupKeybinds = null;
                    
                    if (hasExistingConfig)
                    {
                        backupContent = File.ReadAllText(configPath);
                        var keybindsPath = Path.Combine(Path.GetDirectoryName(configPath), "keybinds.ini");
                        if (File.Exists(keybindsPath))
                        {
                            backupKeybinds = File.ReadAllText(keybindsPath);
                        }
                    }
                    
                    System.Diagnostics.Debug.WriteLine("Installing files...");
                    var success = InstallModFiles(game, tempFile, version);
                    System.Diagnostics.Debug.WriteLine($"Install result: {success}");
                    
                    if (success)
                    {
                        var newConfigPath = game.GetConfigPath();
                        if (newConfigPath != null && File.Exists(newConfigPath))
                        {
                            var defaultPath = newConfigPath.Replace(".ini", ".default");
                            File.Copy(newConfigPath, defaultPath, true);
                            
                            if (hasExistingConfig)
                            {
                                var tempBackupPath = newConfigPath + ".temp";
                                File.WriteAllText(tempBackupPath, backupContent);
                                MergeConfigs(tempBackupPath, newConfigPath);
                                File.Delete(tempBackupPath);
                                
                                if (backupKeybinds != null)
                                {
                                    var keybindsPath = Path.Combine(Path.GetDirectoryName(newConfigPath), "keybinds.ini");
                                    File.WriteAllText(keybindsPath, backupKeybinds);
                                }
                            }
                        }
                    }
                    
                    return success;
                });
                
                System.Diagnostics.Debug.WriteLine("InstallModFromData complete");
                return result;
            }
            catch (Exception ex)
            {
                System.Diagnostics.Debug.WriteLine($"InstallModFromData error: {ex.Message}\n{ex.StackTrace}");
                App.MainWindow.DispatcherQueue.TryEnqueue(async () =>
                {
                    var dialog = new Microsoft.UI.Xaml.Controls.ContentDialog()
                    {
                        Title = "Installation Failed",
                        Content = ex.Message,
                        CloseButtonText = "OK",
                        XamlRoot = App.MainWindow.Content.XamlRoot
                    };
                    await dialog.ShowAsync();
                });
                return false;
            }
            finally
            {
                try { if (File.Exists(tempFile)) File.Delete(tempFile); } catch { }
            }
        }

        public async Task<bool> UpdateMod(Game game, bool mergeConfig = true)
        {
            return await InstallMod(game);
        }
        
        public async Task<bool> CheckForModUpdate(Game game)
        {
            try
            {
                var versionService = new ModVersionService();
                var availableVersions = await versionService.GetLast5VersionsAsync(game.Name, game.Platform, game.Config?.mod_filename_prefixes?.FirstOrDefault());
                
                if (!availableVersions.Any()) return false;
                
                var latestMod = availableVersions.First();
                var currentVersion = game.GetUltraPlusVersion();
                
                return !string.Equals(currentVersion, latestMod.Version, StringComparison.OrdinalIgnoreCase) && 
                       currentVersion != "Unknown";
            }
            catch
            {
                return false;
            }
        }

        public async Task<bool> UninstallMod(Game game)
        {
            var dataService = new DataPersistenceService();
            var registry = dataService.LoadData<InstallRegistry>("install_registry.json");
            
            if (!registry.Installations.ContainsKey(game.Name))
            {
                var dialog = new Microsoft.UI.Xaml.Controls.ContentDialog()
                {
                    Title = "Cannot Uninstall",
                    Content = "No installation data found for this game. Cannot safely uninstall.",
                    CloseButtonText = "OK",
                    XamlRoot = App.MainWindow.Content.XamlRoot
                };
                await dialog.ShowAsync();
                return false;
            }
            
            Microsoft.UI.Xaml.Controls.ContentDialogResult result;
            
            if (game.Config?.install_root_only == true)
            {
                var confirmDialog = new Microsoft.UI.Xaml.Controls.ContentDialog()
                {
                    Title = "Uninstall Mod",
                    Content = "Are you sure you want to uninstall this mod?",
                    PrimaryButtonText = "Uninstall",
                    CloseButtonText = "Cancel",
                    XamlRoot = App.MainWindow.Content.XamlRoot
                };
                
                result = await confirmDialog.ShowAsync();
                if (result == Microsoft.UI.Xaml.Controls.ContentDialogResult.None) return false;
            }
            else
            {
                var deleteAllDialog = new Microsoft.UI.Xaml.Controls.ContentDialog()
                {
                    Title = "Uninstall Options",
                    Content = "Delete UE4SS files too or just Ultra+ components?",
                    PrimaryButtonText = "Just Ultra+",
                    SecondaryButtonText = "All + UE4SS",
                    CloseButtonText = "Cancel",
                    XamlRoot = App.MainWindow.Content.XamlRoot
                };
                
                result = await deleteAllDialog.ShowAsync();
                if (result == Microsoft.UI.Xaml.Controls.ContentDialogResult.None) return false;
            }
            
            try
            {
                var metadata = registry.Installations[game.Name];
                
                if (game.Config?.install_root_only == true)
                {
                    // Delete all tracked files for root-only games
                    foreach (var filePath in metadata.InstalledFiles)
                    {
                        // Resolve each file path before deletion
                        var resolvedPath = _pathService.ResolvePath(filePath) ?? filePath;
                        if (File.Exists(resolvedPath))
                        {
                            File.Delete(resolvedPath);
                            System.Diagnostics.Debug.WriteLine($"Deleted file: {resolvedPath}");
                        }
                    }
                }
                else if (result == Microsoft.UI.Xaml.Controls.ContentDialogResult.Secondary)
                {
                    // Delete all UE4SS
                    var ue4ssPath = GamePathService.GetUE4SSPath(game, _pathService);
                    
                    System.Diagnostics.Debug.WriteLine($"Attempting to delete UE4SS folder: {ue4ssPath}");
                    if (ue4ssPath != null && Directory.Exists(ue4ssPath))
                    {
                        Directory.Delete(ue4ssPath, true);
                        System.Diagnostics.Debug.WriteLine($"Deleted UE4SS folder: {ue4ssPath}");
                    }
                    
                    // Delete all tracked files (including dwmapi.dll and PAK files)
                    foreach (var filePath in metadata.InstalledFiles)
                    {
                        var resolvedPath = _pathService.ResolvePath(filePath) ?? filePath;
                        if (File.Exists(resolvedPath))
                        {
                            File.Delete(resolvedPath);
                            System.Diagnostics.Debug.WriteLine($"Deleted file: {resolvedPath}");
                        }
                    }
                }
                else
                {
                    // Delete only UltraPlusExtensions folder
                    var ue4ssPath = GamePathService.GetUE4SSPath(game, _pathService);
                    var ultraPlusPath = ue4ssPath != null 
                        ? Path.Combine(ue4ssPath, "Mods", "UltraPlusExtensions")
                        : null;
                    
                    // Resolve the UltraPlus path
                    if (ultraPlusPath != null)
                    {
                        ultraPlusPath = _pathService.ResolvePath(ultraPlusPath) ?? ultraPlusPath;
                    }
                    
                    System.Diagnostics.Debug.WriteLine($"Attempting to delete UltraPlus folder: {ultraPlusPath}");
                    if (ultraPlusPath != null && Directory.Exists(ultraPlusPath))
                    {
                        Directory.Delete(ultraPlusPath, true);
                        System.Diagnostics.Debug.WriteLine($"Deleted UltraPlus folder: {ultraPlusPath}");
                    }
                        
                    // Delete PAK files from tracked files
                    foreach (var filePath in metadata.InstalledFiles)
                    {
                        var resolvedPath = _pathService.ResolvePath(filePath) ?? filePath;
                        System.Diagnostics.Debug.WriteLine($"Checking file: {resolvedPath}, exists: {File.Exists(resolvedPath)}");
                        if (File.Exists(resolvedPath) && (resolvedPath.Contains("Content\\Paks", StringComparison.OrdinalIgnoreCase) || resolvedPath.Contains("Content/Paks", StringComparison.OrdinalIgnoreCase)))
                        {
                            File.Delete(resolvedPath);
                            System.Diagnostics.Debug.WriteLine($"Deleted PAK file: {resolvedPath}");
                        }
                    }
                }
                
                // Remove from registry
                registry.Installations.Remove(game.Name);
                dataService.SaveData("install_registry.json", registry);
                
                return true;
            }
            catch (Exception ex)
            {
                System.Diagnostics.Debug.WriteLine($"Uninstall failed: {ex.Message}");
                throw new Exception($"Uninstallation failed: {ex.Message}");
            }
        }



        private bool InstallModFiles(Game game, string zipFilePath, string version = "1.0")
        {
            var installedFiles = new List<string>();
            try
            {
                var basePath = GamePathService.GetInstallPath(game, _pathService);
                
                if (basePath == null)
                {
                    throw new Exception($"Could not resolve game install path. The path may be a broken symlink.");
                }
                
                if (!Directory.Exists(basePath))
                {
                    throw new Exception($"Game directory not found: {basePath}");
                }
                
                // Verify the path is writable
                if (!_pathService.IsWritable(basePath))
                {
                    throw new Exception($"Cannot write to game directory: {basePath}. Check permissions or if the path is on a different drive via symlink.");
                }
                
                System.Diagnostics.Debug.WriteLine($"Installing to base path: {basePath}");

                string ResolveInstallPath(ZipArchiveEntry entry)
                {
                    if (entry.FullName.EndsWith("/")) return null;
                    
                    var relativePath = entry.FullName;
                    // Strip Windows/ prefix for Steam games with Windows folder structure
                    if (game.Platform == "Steam" &&
                        game.Config?.exe_path?.StartsWith("Windows/", StringComparison.OrdinalIgnoreCase) == true &&
                        relativePath.StartsWith("Windows/", StringComparison.OrdinalIgnoreCase))
                    {
                        relativePath = relativePath.Substring(8); // Remove "Windows/"
                    }
                    
                    // Skip UE4SS files if user manages their own
                    if (_skipUE4SS &&
                        !UltraPlusArchiveFileFilter.ShouldInstallWithUserManagedUE4SS(relativePath))
                    {
                        return null;
                    }
                    
                    return Path.Combine(basePath, relativePath);
                }

                var incomingUE4SSSignatureFiles = GetArchiveUE4SSSignaturePaths(zipFilePath, ResolveInstallPath);
                
                installedFiles = ExtractZipFileToDisk(zipFilePath, basePath, ResolveInstallPath);
                
                if (!installedFiles.Any())
                {
                    throw new Exception("No files were installed from the mod archive.");
                }

                if (incomingUE4SSSignatureFiles.Any())
                {
                    var deletedCount = UE4SSSignatureCleanup.SynchronizeSignatureDirectories(
                        incomingUE4SSSignatureFiles,
                        _pathService);

                    System.Diagnostics.Debug.WriteLine(
                        $"Removed {deletedCount} file(s) not included in the new UE4SS signatures.");
                }
                
                // Save install metadata
                SaveInstallMetadata(game, installedFiles, version);
                return true;
            }
            catch (Exception ex)
            {
                // Clean up any partially installed files
                foreach (var filePath in installedFiles)
                {
                    try
                    {
                        if (File.Exists(filePath))
                        {
                            File.Delete(filePath);
                        }
                    }
                    catch { }
                }
                System.Diagnostics.Debug.WriteLine($"Install failed: {ex.Message}");
                throw;
            }
        }

        private List<string> GetArchiveUE4SSSignaturePaths(
            string zipFilePath,
            Func<ZipArchiveEntry, string> resolveDestinationPath)
        {
            using var fileStream = new FileStream(zipFilePath, FileMode.Open, FileAccess.Read, FileShare.Read, bufferSize: 81920);
            using var archive = new ZipArchive(fileStream, ZipArchiveMode.Read);

            return archive.Entries
                .Where(entry => !entry.FullName.EndsWith("/"))
                .Select(resolveDestinationPath)
                .Where(destinationPath =>
                    destinationPath != null && UE4SSSignatureCleanup.IsSignaturePath(destinationPath))
                .ToList();
        }

        private Dictionary<string, byte[]> ExtractZipFiles(byte[] zipData)
        {
            var files = new Dictionary<string, byte[]>();
            try
            {
                System.Diagnostics.Debug.WriteLine($"Extracting ZIP, size: {zipData.Length} bytes");
                using var stream = new MemoryStream(zipData);
                using var archive = new System.IO.Compression.ZipArchive(stream, ZipArchiveMode.Read);
                
                System.Diagnostics.Debug.WriteLine($"ZIP entries count: {archive.Entries.Count}");
                if (archive.Entries.Count == 0)
                {
                    throw new Exception("The ZIP file appears to be empty or corrupted.");
                }
                
                foreach (var entry in archive.Entries)
                {
                    try
                    {
                        System.Diagnostics.Debug.WriteLine($"Extracting: {entry.FullName} ({entry.Length} bytes)");
                        using var entryStream = entry.Open();
                        using var ms = new MemoryStream();
                        entryStream.CopyTo(ms);
                        files[entry.FullName] = ms.ToArray();
                    }
                    catch (Exception ex)
                    {
                        System.Diagnostics.Debug.WriteLine($"Failed to extract {entry.FullName}: {ex.Message}");
                        throw new Exception($"Failed to extract '{entry.FullName}' from ZIP: {ex.Message}");
                    }
                }
                System.Diagnostics.Debug.WriteLine($"Successfully extracted {files.Count} files");
            }
            catch (Exception ex) when (!(ex.Message.Contains("Failed to extract") || ex.Message.Contains("ZIP file appears")))
            {
                System.Diagnostics.Debug.WriteLine($"ZIP extraction failed: {ex.Message}");
                throw new Exception($"Invalid or corrupted ZIP file: {ex.Message}");
            }
            
            return files;
        }

        /// <summary>
        /// Streams zip entries directly to disk instead of buffering in memory.
        /// Handles large files (>2GB decompressed) that would overflow MemoryStream.
        /// </summary>
        private List<string> ExtractZipToDisk(byte[] zipData, string targetPath, Func<ZipArchiveEntry, string> resolveDestPath)
        {
            var installedFiles = new List<string>();
            try
            {
                System.Diagnostics.Debug.WriteLine($"Streaming ZIP extraction, size: {zipData.Length} bytes");
                using var stream = new MemoryStream(zipData);
                using var archive = new ZipArchive(stream, ZipArchiveMode.Read);

                System.Diagnostics.Debug.WriteLine($"ZIP entries count: {archive.Entries.Count}");
                if (archive.Entries.Count == 0)
                {
                    throw new Exception("The ZIP file appears to be empty or corrupted.");
                }

                foreach (var entry in archive.Entries)
                {
                    if (entry.FullName.EndsWith("/")) continue;

                    var destPath = resolveDestPath(entry);
                    if (destPath == null) continue;

                    try
                    {
                        System.Diagnostics.Debug.WriteLine($"Extracting: {entry.FullName} ({entry.Length} bytes) -> {destPath}");
                        Directory.CreateDirectory(Path.GetDirectoryName(destPath));
                        using var entryStream = entry.Open();
                        using var fileStream = new FileStream(destPath, FileMode.Create, FileAccess.Write, FileShare.None, bufferSize: 81920);
                        entryStream.CopyTo(fileStream);
                        installedFiles.Add(destPath);
                    }
                    catch (Exception ex)
                    {
                        System.Diagnostics.Debug.WriteLine($"Failed to extract {entry.FullName}: {ex.Message}");
                        throw new Exception($"Failed to extract '{entry.FullName}' from ZIP: {ex.Message}");
                    }
                }
                System.Diagnostics.Debug.WriteLine($"Successfully extracted {installedFiles.Count} files to disk");
            }
            catch (Exception ex) when (!(ex.Message.Contains("Failed to extract") || ex.Message.Contains("ZIP file appears")))
            {
                System.Diagnostics.Debug.WriteLine($"ZIP extraction failed: {ex.Message}");
                throw new Exception($"Invalid or corrupted ZIP file: {ex.Message}");
            }

            return installedFiles;
        }

        /// <summary>
        /// Streams zip entries directly from a file on disk to the target directory.
        /// Avoids loading the entire zip into memory — handles arbitrarily large files.
        /// </summary>
        private List<string> ExtractZipFileToDisk(string zipFilePath, string targetPath, Func<ZipArchiveEntry, string> resolveDestPath)
        {
            var installedFiles = new List<string>();
            try
            {
                System.Diagnostics.Debug.WriteLine($"Streaming ZIP file extraction from: {zipFilePath}");
                using var fileStream = new FileStream(zipFilePath, FileMode.Open, FileAccess.Read, FileShare.Read, bufferSize: 81920);
                using var archive = new ZipArchive(fileStream, ZipArchiveMode.Read);

                System.Diagnostics.Debug.WriteLine($"ZIP entries count: {archive.Entries.Count}");
                if (archive.Entries.Count == 0)
                {
                    throw new Exception("The ZIP file appears to be empty or corrupted.");
                }

                foreach (var entry in archive.Entries)
                {
                    if (entry.FullName.EndsWith("/")) continue;

                    var destPath = resolveDestPath(entry);
                    if (destPath == null) continue;

                    try
                    {
                        System.Diagnostics.Debug.WriteLine($"Extracting: {entry.FullName} ({entry.Length} bytes) -> {destPath}");
                        Directory.CreateDirectory(Path.GetDirectoryName(destPath));
                        using var entryStream = entry.Open();
                        using var outStream = new FileStream(destPath, FileMode.Create, FileAccess.Write, FileShare.None, bufferSize: 81920);
                        entryStream.CopyTo(outStream);
                        installedFiles.Add(destPath);
                    }
                    catch (Exception ex)
                    {
                        System.Diagnostics.Debug.WriteLine($"Failed to extract {entry.FullName}: {ex.Message}");
                        throw new Exception($"Failed to extract '{entry.FullName}' from ZIP: {ex.Message}");
                    }
                }
                System.Diagnostics.Debug.WriteLine($"Successfully extracted {installedFiles.Count} files to disk");
            }
            catch (Exception ex) when (!(ex.Message.Contains("Failed to extract") || ex.Message.Contains("ZIP file appears")))
            {
                System.Diagnostics.Debug.WriteLine($"ZIP extraction failed: {ex.Message}");
                throw new Exception($"Invalid or corrupted ZIP file: {ex.Message}");
            }

            return installedFiles;
        }

        private void BackupConfig(Game game)
        {
            try
            {
                var configPath = game.GetConfigPath();
                if (configPath != null && File.Exists(configPath))
                {
                    var backupPath = configPath + ".backup";
                    File.Copy(configPath, backupPath, true);
                    System.Diagnostics.Debug.WriteLine($"Backup created: {backupPath}, exists: {File.Exists(backupPath)}");
                }
                else
                {
                    System.Diagnostics.Debug.WriteLine($"Config not found: {configPath}");
                }
            }
            catch (Exception ex)
            {
                System.Diagnostics.Debug.WriteLine($"Backup failed: {ex.Message}");
            }
        }

        private void RestoreConfig(Game game)
        {
            try
            {
                var configPath = game.GetConfigPath();
                if (configPath != null)
                {
                    var backupPath = configPath + ".backup";
                    System.Diagnostics.Debug.WriteLine($"Looking for backup: {backupPath}, exists: {File.Exists(backupPath)}");
                    
                    if (File.Exists(backupPath))
                    {
                        if (File.Exists(configPath))
                        {
                            MergeConfigs(backupPath, configPath);
                        }
                        File.Delete(backupPath);
                    }
                }
            }
            catch (Exception ex)
            {
                System.Diagnostics.Debug.WriteLine($"Restore failed: {ex.Message}");
            }
        }

        private void MergeConfigs(string backupPath, string currentPath)
        {
            if (!currentPath.EndsWith("UltraPlusConfig.ini", StringComparison.OrdinalIgnoreCase))
                return;

            var backupLines = File.ReadAllLines(backupPath);
            var currentLines = File.ReadAllLines(currentPath).ToList();
            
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
        }
        
        public Task<bool> RestoreDefaults(Game game)
        {
            try
            {
                var configPath = game.GetConfigPath();
                if (configPath != null)
                {
                    var defaultPath = configPath.Replace(".ini", ".default");
                    if (File.Exists(defaultPath))
                    {
                        File.Copy(defaultPath, configPath, true);
                        return Task.FromResult(true);
                    }
                }
            }
            catch (Exception ex)
            {
                System.Diagnostics.Debug.WriteLine($"RestoreDefaults service error: {ex.Message}");
                throw;
            }
            return Task.FromResult(false);
        }

        private void SaveInstallMetadata(Game game, List<string> installedFiles, string version = "1.0")
        {
            var dataService = new DataPersistenceService();
            var registry = dataService.LoadData<InstallRegistry>("install_registry.json");
            
            registry.Installations[game.Name] = new InstallMetadata
            {
                GameKey = game.Name,
                InstallDate = DateTime.Now,
                InstalledFiles = installedFiles,
                Version = version
            };
            
            dataService.SaveData("install_registry.json", registry);
        }
        
        public async Task<bool> InstallAddon(Game game, Windows.Storage.StorageFile file = null)
        {
            if (file == null)
            {
                return await InstallAddonFromS3(game);
            }

            // Stream directly from the file path — no need to load into memory.
            // Any error propagates to the caller (ViewModel), which owns the single
            // error dialog. Handling it here as well would open two dialogs and crash WinUI.
            return await InstallAddonFromZipFile(game, file.Path, file.Name);
        }
        
        private async Task<bool> InstallAddonFromZipData(Game game, byte[] zipData, string fileName)
        {
            // Save to temp file and use streaming extraction to avoid MemoryStream size limits
            var tempFile = Path.Combine(Path.GetTempPath(), $"umm_addon_{Guid.NewGuid()}.zip");
            try
            {
                await File.WriteAllBytesAsync(tempFile, zipData);
                return await InstallAddonFromZipFile(game, tempFile, fileName);
            }
            finally
            {
                try { if (File.Exists(tempFile)) File.Delete(tempFile); } catch { }
            }
        }

        private async Task<bool> InstallAddonFromZipFile(Game game, string zipFilePath, string fileName)
        {
            var installedFiles = new List<string>();
            try
            {
                System.Diagnostics.Debug.WriteLine($"Installing addon from {fileName}...");
                bool installRootOnly = game.Config?.install_root_only == true;

                // First pass: validate the zip contains expected file types
                bool hasModFiles = false;
                bool hasPakFiles = false;
                bool hasAsiFiles = false;
                await Task.Run(() =>
                {
                    using var fs = new FileStream(zipFilePath, FileMode.Open, FileAccess.Read, FileShare.Read, bufferSize: 81920);
                    using var archive = new ZipArchive(fs, ZipArchiveMode.Read);
                    
                    if (archive.Entries.Count == 0)
                    {
                        throw new Exception("The ZIP file appears to be empty or corrupted.");
                    }
                    
                    foreach (var entry in archive.Entries)
                    {
                        if (entry.FullName.EndsWith("/")) continue;
                        
                        if (installRootOnly)
                        {
                            hasModFiles = true;
                            if (AddonFilePlacement.IsAsiFile(entry.FullName))
                            {
                                hasAsiFiles = true;
                            }
                            continue;
                        }

                        if (AddonFilePlacement.IsPakFile(entry.FullName))
                        {
                            hasModFiles = true;
                            hasPakFiles = true;
                        }
                        else if (AddonFilePlacement.IsAsiFile(entry.FullName))
                        {
                            hasModFiles = true;
                            hasAsiFiles = true;
                        }
                    }
                });
                
                if (!hasModFiles)
                {
                    throw new Exception("The selected ZIP file does not contain any PAK, UCAS, SIG, UTOC, or ASI files.");
                }

                string targetPath = null;
                string executableDirectory = null;

                if (installRootOnly)
                {
                    targetPath = GamePathService.GetInstallPath(game, _pathService);
                    if (targetPath == null)
                    {
                        throw new Exception("Could not resolve target path for addon installation.");
                    }
                }
                else
                {
                    if (hasPakFiles)
                    {
                        var gameContentPath = GamePathService.GetGameContentPath(game, _pathService);
                        if (gameContentPath == null)
                        {
                            throw new Exception("Could not resolve game content path. The path may be a broken symlink.");
                        }
                        if (!Directory.Exists(gameContentPath))
                        {
                            throw new Exception($"Game content directory not found: {gameContentPath}");
                        }

                        targetPath = GamePathService.GetPakModsPath(game, _pathService);
                    }

                }

                if (hasPakFiles && string.IsNullOrEmpty(targetPath))
                {
                    throw new Exception("Could not resolve the PAK addon installation directory.");
                }

                if (hasAsiFiles)
                {
                    var executablePath = GamePathService.GetExecutablePath(game, _pathService);
                    executableDirectory = string.IsNullOrEmpty(executablePath)
                        ? null
                        : Path.GetDirectoryName(executablePath);

                    if (string.IsNullOrEmpty(executableDirectory) || !Directory.Exists(executableDirectory))
                    {
                        throw new Exception("Could not locate the game executable directory for ASI addon installation.");
                    }
                }

                foreach (var destinationDirectory in new[] { targetPath, executableDirectory }
                             .Where(path => !string.IsNullOrEmpty(path))
                             .Distinct(StringComparer.OrdinalIgnoreCase))
                {
                    var writableDirectory = Directory.Exists(destinationDirectory)
                        ? destinationDirectory
                        : Path.GetDirectoryName(destinationDirectory);

                    if (writableDirectory != null && Directory.Exists(writableDirectory) &&
                        !_pathService.IsWritable(writableDirectory))
                    {
                        throw new Exception($"Cannot write to target directory: {destinationDirectory}. Check permissions or if the path is on a different drive via symlink.");
                    }

                    Directory.CreateDirectory(destinationDirectory);
                }
                
                // Second pass: stream extract directly to disk
                installedFiles = await Task.Run(() =>
                {
                    return ExtractZipFileToDisk(zipFilePath, targetPath ?? executableDirectory, entry =>
                    {
                        if (entry.FullName.EndsWith("/")) return null;
                        
                        if (installRootOnly)
                        {
                            if (AddonFilePlacement.IsAsiFile(entry.FullName))
                            {
                                return AddonFilePlacement.ResolveDestinationPath(
                                    entry.FullName,
                                    targetPath,
                                    executableDirectory);
                            }

                            return Path.Combine(targetPath, entry.FullName);
                        }

                        return AddonFilePlacement.ResolveDestinationPath(
                            entry.FullName,
                            targetPath,
                            executableDirectory);
                    });
                });
                
                if (!installedFiles.Any())
                {
                    throw new Exception("No addon files were installed.");
                }
                
                // Save addon install metadata
                SaveAddonInstallMetadata(game, fileName, installedFiles);
                return true;
            }
            catch (Exception ex)
            {
                System.Diagnostics.Debug.WriteLine($"Addon install error: {ex.Message}\n{ex.StackTrace}");
                // Clean up any partially installed files
                foreach (var filePath in installedFiles)
                {
                    try
                    {
                        if (File.Exists(filePath))
                        {
                            File.Delete(filePath);
                        }
                    }
                    catch { }
                }
                
                // Propagate the error to the caller so a single error dialog is shown by
                // the UI layer. Showing a dialog here while the caller also reacts to a
                // false return value opens two ContentDialogs at once, which crashes WinUI.
                throw;
            }
        }
        
        public async Task<bool> UninstallAddon(Game game, GameAddon addon)
        {
            try
            {
                var dataService = new DataPersistenceService();
                var registry = dataService.LoadData<Dictionary<string, List<InstallMetadata>>>("addon_registry.json");
                
                if (!registry.ContainsKey(game.Name))
                {
                    throw new Exception($"No addon installation data found for {game.DisplayName}.");
                }
                
                var gameAddons = registry[game.Name];
                var addonToRemove = gameAddons.FirstOrDefault(a => ModVersionService.VersionMatchesAddon(a.Version, addon.FileName));
                
                if (addonToRemove == null)
                {
                    throw new Exception($"No installation data found for addon '{addon.Name}'.");
                }
                
                var deletedFiles = 0;
                var failedFiles = new List<string>();
                
                // Delete tracked files
                foreach (var filePath in addonToRemove.InstalledFiles)
                {
                    try
                    {
                        if (File.Exists(filePath))
                        {
                            File.Delete(filePath);
                            deletedFiles++;
                        }
                    }
                    catch (Exception ex)
                    {
                        failedFiles.Add($"{Path.GetFileName(filePath)}: {ex.Message}");
                    }
                }
                
                // Remove from registry
                gameAddons.Remove(addonToRemove);
                dataService.SaveData("addon_registry.json", registry);
                
                if (failedFiles.Any())
                {
                    throw new Exception($"Partially uninstalled. Failed to delete {failedFiles.Count} files: {string.Join(", ", failedFiles.Take(3))}{(failedFiles.Count > 3 ? "..." : "")}");
                }
                
                return true;
            }
            catch (Exception ex)
            {
                var dialog = new Microsoft.UI.Xaml.Controls.ContentDialog()
                {
                    Title = "Add-on Uninstall Failed",
                    Content = ex.Message,
                    CloseButtonText = "OK",
                    XamlRoot = App.MainWindow.Content.XamlRoot
                };
                await dialog.ShowAsync();
                return false;
            }
        }
        
        private void SaveAddonInstallMetadata(Game game, string addonFileName, List<string> installedFiles)
        {
            var dataService = new DataPersistenceService();
            var registry = dataService.LoadData<Dictionary<string, List<InstallMetadata>>>("addon_registry.json");
            
            if (!registry.ContainsKey(game.Name))
                registry[game.Name] = new List<InstallMetadata>();
            
            // Remove old versions that have the same installed files (same pak names)
            var newPakNames = installedFiles.Select(f => Path.GetFileNameWithoutExtension(f).Split('.')[0]).ToHashSet();
            registry[game.Name].RemoveAll(a => 
                a.InstalledFiles.Any(f => newPakNames.Contains(Path.GetFileNameWithoutExtension(f).Split('.')[0])));
            
            registry[game.Name].Add(new InstallMetadata
            {
                GameKey = game.Name,
                InstallDate = DateTime.Now,
                InstalledFiles = installedFiles,
                Version = addonFileName
            });
            
            dataService.SaveData("addon_registry.json", registry);
        }
        
        public async Task<bool> InstallAddonFromS3(Game game, string addonName = null)
        {
            try
            {
                var updateService = new UpdateService();
                await updateService.UpdateManifests();
                
                var versionService = new ModVersionService();
                var availableAddons = await versionService.GetAvailableAddonsAsync(game.Name, addonName);
                
                if (!availableAddons.Any())
                {
                    var dialog = new Microsoft.UI.Xaml.Controls.ContentDialog()
                    {
                        Title = "No Add-ons Available",
                        Content = $"No add-ons found for {game.DisplayName} in the online repository.",
                        CloseButtonText = "OK",
                        XamlRoot = App.MainWindow.Content.XamlRoot
                    };
                    await dialog.ShowAsync();
                    return false;
                }
                
                var selectedAddon = await ShowVersionSelectionDialog(game, availableAddons, "Add-on");
                if (selectedAddon == null) return false;
                
                // Show progress dialog during download
                var cts = new System.Threading.CancellationTokenSource();
                var progressBar = new Microsoft.UI.Xaml.Controls.ProgressBar
                {
                    Minimum = 0,
                    Maximum = 100,
                    Value = 0,
                    Width = 300,
                    IsIndeterminate = false
                };
                var statusText = new Microsoft.UI.Xaml.Controls.TextBlock
                {
                    Text = "Starting download...",
                    Margin = new Microsoft.UI.Xaml.Thickness(0, 8, 0, 0),
                    HorizontalAlignment = Microsoft.UI.Xaml.HorizontalAlignment.Center
                };
                var panel = new Microsoft.UI.Xaml.Controls.StackPanel();
                panel.Children.Add(progressBar);
                panel.Children.Add(statusText);
                
                var progressDialog = new Microsoft.UI.Xaml.Controls.ContentDialog
                {
                    Title = $"Downloading {selectedAddon.FileName}",
                    Content = panel,
                    CloseButtonText = "Cancel",
                    XamlRoot = App.MainWindow.Content.XamlRoot
                };
                
                bool cancelled = false;
                progressDialog.CloseButtonClick += (s, e) =>
                {
                    cancelled = true;
                    cts.Cancel();
                };
                
                // Throttled progress callback — update UI at most every 250ms
                var lastUIUpdate = DateTime.MinValue;
                var throttledProgress = new Progress<(long bytesDownloaded, long totalBytes)>(p =>
                {
                    var now = DateTime.UtcNow;
                    if ((now - lastUIUpdate).TotalMilliseconds < 250) return;
                    lastUIUpdate = now;
                    
                    if (p.totalBytes > 0)
                    {
                        var pct = (double)p.bytesDownloaded / p.totalBytes * 100;
                        progressBar.Value = pct;
                        var downloadedMB = p.bytesDownloaded / (1024.0 * 1024.0);
                        var totalMB = p.totalBytes / (1024.0 * 1024.0);
                        statusText.Text = $"{downloadedMB:F1} MB / {totalMB:F1} MB ({pct:F0}%)";
                    }
                    else
                    {
                        progressBar.IsIndeterminate = true;
                        var downloadedMB = p.bytesDownloaded / (1024.0 * 1024.0);
                        statusText.Text = $"{downloadedMB:F1} MB downloaded...";
                    }
                });
                
                string tempFile = null;
                
                // Start download as a fire-and-forget task using ConfigureAwait(false)
                // to keep I/O off the UI thread while Progress<T> marshals updates back
                var s3Service = new S3ModService();
                var downloadTask = Task.Run(() => 
                    s3Service.DownloadModToFileAsync(selectedAddon, throttledProgress, cts.Token));
                
                // Show dialog (non-blocking, returns when dialog closes)
                _ = progressDialog.ShowAsync();
                
                try
                {
                    tempFile = await downloadTask;
                    // Download complete — update dialog to show install phase
                    statusText.Text = "Installing...";
                    progressBar.IsIndeterminate = true;
                    progressBar.Value = 0;
                }
                catch (OperationCanceledException)
                {
                    progressDialog.Hide();
                    return false;
                }
                catch
                {
                    progressDialog.Hide();
                    throw;
                }
                
                if (cancelled)
                {
                    progressDialog.Hide();
                    return false;
                }
                
                // Install from the downloaded temp file
                try
                {
                    var result = await InstallAddonFromZipFile(game, tempFile, selectedAddon.FileName);
                    progressDialog.Hide();
                    return result;
                }
                catch
                {
                    progressDialog.Hide();
                    throw;
                }
                finally
                {
                    try { if (tempFile != null && File.Exists(tempFile)) File.Delete(tempFile); } catch { }
                }
            }
            catch (Exception ex)
            {
                var dialog = new Microsoft.UI.Xaml.Controls.ContentDialog()
                {
                    Title = "Download Failed",
                    Content = $"Failed to download add-on: {ex.Message}",
                    CloseButtonText = "OK",
                    XamlRoot = App.MainWindow.Content.XamlRoot
                };
                await dialog.ShowAsync();
                return false;
            }
        }
        
        private string ExtractVersionFromFilename(string filename)
        {
            // Look for version pattern with 'v' prefix first (e.g., v8.0.0)
            var match = System.Text.RegularExpressions.Regex.Match(filename, @"[vV]([\d]+\.[\d]+(?:\.[\d]+)?(?:_[\w-]+)?)");
            if (match.Success)
            {
                return match.Groups[1].Value.TrimEnd('.');
            }
            
            // Fallback: look for version-like pattern with multiple dots (e.g., 8.0.0)
            match = System.Text.RegularExpressions.Regex.Match(filename, @"[\s_-]([\d]+\.[\d]+(?:\.[\d]+)?(?:_[\w-]+)?)");
            return match.Success ? match.Groups[1].Value.TrimEnd('.') : "Local File";
        }
        
        private async Task<ModVersion> ShowVersionSelectionDialog(Game game, List<ModVersion> versions, string type = "Version")
        {
            var stackPanel = new Microsoft.UI.Xaml.Controls.StackPanel();
            var radioButtons = new List<Microsoft.UI.Xaml.Controls.RadioButton>();
            
            foreach (var version in versions)
            {
                var radioButton = new Microsoft.UI.Xaml.Controls.RadioButton()
                {
                    Content = $"v{version.Version} ({version.LastModified:yyyy-MM-dd})",
                    Tag = version,
                    IsChecked = version == versions.First()
                };
                radioButtons.Add(radioButton);
                stackPanel.Children.Add(radioButton);
            }
            
            var dialog = new Microsoft.UI.Xaml.Controls.ContentDialog()
            {
                Title = $"Select {type} for {game.DisplayName}",
                Content = stackPanel,
                PrimaryButtonText = "Download",
                CloseButtonText = "Cancel",
                XamlRoot = App.MainWindow.Content.XamlRoot
            };
            
            var result = await dialog.ShowAsync();
            if (result == Microsoft.UI.Xaml.Controls.ContentDialogResult.Primary)
            {
                return radioButtons.FirstOrDefault(rb => rb.IsChecked == true)?.Tag as ModVersion;
            }
            return null;
        }
        

        

    }
}