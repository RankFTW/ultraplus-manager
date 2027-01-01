using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using UltraPlusModManager.Models;
using UltraPlusModManager.Views;
using Microsoft.UI.Xaml;

namespace UltraPlusModManager.Services
{
    public class EmbeddedModService
    {
        /// <summary>
        /// Files the user edits and expects to survive an install. They are extracted under
        /// <see cref="StagedFileSuffix"/> and reconciled once every archive file is safely on disk,
        /// so a failed or interrupted install can never overwrite or truncate the user's own copy.
        /// </summary>
        private static readonly string[] UserOwnedFileNames =
        {
            "UltraPlusConfig.ini",
            "keybinds.ini"
        };

        private const string ConfigFileName = "UltraPlusConfig.ini";
        private const string StagedFileSuffix = ".incoming";

        private readonly IPathResolutionService _pathService;
        private readonly UpdateService _updateService;
        private readonly ModVersionService _modVersionService;
        private readonly S3ModService _s3ModService;
        private readonly DataPersistenceService _dataService;

        public EmbeddedModService() : this(new PathResolutionService())
        {
        }

        public EmbeddedModService(
            IPathResolutionService pathService,
            UpdateService updateService = null,
            ModVersionService modVersionService = null,
            S3ModService s3ModService = null,
            DataPersistenceService dataService = null)
        {
            _pathService = pathService ?? new PathResolutionService();
            _updateService = updateService ?? new UpdateService();
            _modVersionService = modVersionService ?? new ModVersionService();
            _s3ModService = s3ModService ?? new S3ModService();
            _dataService = dataService ?? new DataPersistenceService();
        }

        public async Task<bool> InstallMod(Game game, DroppedMod dropped = null)
        {
            if (!string.IsNullOrWhiteSpace(game.ModSourceError))
                throw new InvalidOperationException(game.ModSourceError);

            // Start refreshing manifests immediately when the user clicks Install/Update so the
            // version list is ready when they pick Download Latest (and updates are still surfaced
            // if they browse a local archive or cancel). Concurrent calls coalesce in UpdateService.
            if (dropped == null) _ = PrefetchManifestsAsync();

            Windows.Storage.StorageFile file = null;
            bool skipUE4SS = false;
            bool downloadFromS3 = false;
            
            var addon = dropped?.FindAddon(game);
            var addonName = dropped?.StandaloneName ?? addon?.Name;
            bool supportsUE4SS = game.Config?.install_root_only != true && addonName == null;
            if (supportsUE4SS || dropped != null)
            {
                var stackPanel = new Microsoft.UI.Xaml.Controls.StackPanel();
                var checkBox = new Microsoft.UI.Xaml.Controls.CheckBox()
                {
                    Content = "I manage my own UE4SS, only install U+ files. Do not select this if you don't know what UE4SS is.",
                    IsChecked = LoadSkipUE4SSPreference(game.Name),
                    Margin = new Microsoft.UI.Xaml.Thickness(0, 10, 0, 0)
                };
                stackPanel.Children.Add(new Microsoft.UI.Xaml.Controls.TextBlock
                {
                    TextWrapping = TextWrapping.Wrap,
                    Text = dropped == null ? "Choose installation method:" :
                        $"{dropped.FileName}\n{dropped.Attachment?.Host ?? "Local file"}\n\n{game.DisplayName} ({game.Platform})\n{game.Path}\n\nOnly install archives from sources you trust."
                });
                if (supportsUE4SS) stackPanel.Children.Add(checkBox);
                
                var optionsDialog = new Microsoft.UI.Xaml.Controls.ContentDialog()
                {
                    Title = dropped == null ? "Install Ultra+ Mod" : $"Install {addonName ?? "Ultra+"} for {game.DisplayName}?",
                    Content = stackPanel,
                    PrimaryButtonText = dropped == null ? "Download Latest" : dropped.ArchivePath != null ? "Install" : "Download and install",
                    SecondaryButtonText = dropped == null ? "Browse File" : "",
                    CloseButtonText = "Cancel",
                    XamlRoot = App.MainWindow.Content.XamlRoot
                };
                
                var result = await optionsDialog.ShowAsync();
                if (result == Microsoft.UI.Xaml.Controls.ContentDialogResult.None) return false;
                
                skipUE4SS = supportsUE4SS && checkBox.IsChecked == true;
                if (supportsUE4SS) SaveSkipUE4SSPreference(game.Name, skipUE4SS);
                if (dropped != null) return await InstallDroppedModAsync(game, dropped, skipUE4SS);
                downloadFromS3 = result == Microsoft.UI.Xaml.Controls.ContentDialogResult.Primary;
                
                if (!downloadFromS3)
                {
                    var picker = new Windows.Storage.Pickers.FileOpenPicker();
                    foreach (var extension in ModArchive.SupportedExtensions) picker.FileTypeFilter.Add(extension);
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
                    foreach (var extension in ModArchive.SupportedExtensions) picker.FileTypeFilter.Add(extension);
                    picker.SuggestedStartLocation = Windows.Storage.Pickers.PickerLocationId.Downloads;
                    var hwnd = WinRT.Interop.WindowNative.GetWindowHandle(App.MainWindow);
                    WinRT.Interop.InitializeWithWindow.Initialize(picker, hwnd);
                    file = await picker.PickSingleFileAsync();
                    if (file == null) return false;
                }
            }
            
            if (downloadFromS3)
            {
                return await InstallFromS3(game, skipUE4SS);
            }
            
            return await InstallFromFileWithPicker(game, file, skipUE4SS);
        }
        
        internal async Task<bool> PrepareDropAsync(DroppedMod dropped)
        {
            if (dropped.ArchivePath != null) return true;
            using var transfer = new ArchiveTransferDialog(dropped.FileName, App.MainWindow.Content.XamlRoot);
            transfer.ShowDownloading();
            try
            {
                var temp = Path.Combine(Path.GetTempPath(), Path.GetRandomFileName());
                await Task.Run(() => DiscordArchive.DownloadAsync(dropped.Attachment, temp, transfer.CancellationToken, transfer.Progress));
                dropped.DownloadedPath = temp;
                return !transfer.CancellationToken.IsCancellationRequested;
            }
            catch (OperationCanceledException) when (transfer.CancellationToken.IsCancellationRequested)
            {
                return false;
            }
            finally { await transfer.CloseAsync(); }
        }

        private async Task<bool> InstallDroppedModAsync(Game game, DroppedMod dropped, bool skipUE4SS)
        {
            if (!dropped.Matches(game)) throw new InvalidDataException("The archive does not match this game or platform.");
            if (!await PrepareDropAsync(dropped)) return false;
            using var transfer = new ArchiveTransferDialog(dropped.FileName, App.MainWindow.Content.XamlRoot);
            try
            {
                if ((await Task.Run(game.ProbeStatus)).IsRunning)
                    throw new InvalidOperationException($"Close {game.DisplayName} before installing Ultra+.");
                transfer.CancellationToken.ThrowIfCancellationRequested();
                var path = dropped.ArchivePath;
                if (dropped.StandaloneName != null)
                {
                    transfer.ShowInstalling();
                    return await Task.Run(() => InstallStandaloneAddon(game, dropped, transfer.Progress, transfer.CancellationToken));
                }
                var version = ExtractVersionFromFilename(dropped.FileName);
                if (dropped.FindAddon(game) is GameAddon addon)
                {
                    // Keep the registry name recognizable even if Discord replaced spaces.
                    var name = $"{game.Name} {addon.FileName} Ultra Plus v{version}{Path.GetExtension(dropped.FileName)}";
                    transfer.ShowInstalling();
                    return await InstallAddonFromArchive(game, path, name, transfer.Progress, transfer.CancellationToken);
                }
                return await InstallModFromFile(game, path, version, transfer, skipUE4SS, fromDrop: true);
            }
            catch (OperationCanceledException) when (transfer.CancellationToken.IsCancellationRequested)
            {
                return false;
            }
            finally
            {
                await transfer.CloseAsync();
            }
        }

        private bool InstallStandaloneAddon(Game game, DroppedMod dropped, IProgress<ArchiveTransferProgress> progress,
            System.Threading.CancellationToken token)
        {
            var dir = DroppedMod.Ue4ssDirectory(game)
                ?? throw new InvalidOperationException("UE4SS is no longer installed for this game.");
            using var archive = ModArchive.Open(dropped.ArchivePath);
            var layout = Ue4ssAddonLayout.Detect(archive.Files);
            if (layout == null || layout.Name != dropped.StandaloneName)
                throw new InvalidDataException("The add-on archive changed. Drop it again.");

            var registry = _dataService.LoadData<Dictionary<string, List<InstallMetadata>>>("addon_registry.json");
            if (!registry.TryGetValue(game.Name, out var records))
                registry[game.Name] = records = new List<InstallMetadata>();
            var previous = records.FirstOrDefault(r => string.Equals(r.Ue4ssAddonName, layout.Name, StringComparison.OrdinalIgnoreCase));
            // Previous paths may belong to another installation after a game moves.
            // Never overwrite or remove a file on the strength of a stale record alone.
            var tracked = (previous?.InstalledFiles ?? new List<string>())
                .Where(path => Ue4ssAddonLayout.IsTrackedPathSafe(dir, layout.Name, path))
                .Select(path => path.Replace('/', Path.DirectorySeparatorChar))
                .ToHashSet(StringComparer.OrdinalIgnoreCase);
            var preserved = new List<string>();
            using var transaction = new ArchiveInstallTransaction();
            var installed = ExtractArchiveToDisk(archive, entry =>
            {
                var target = layout.Destination(dir, entry);
                if (target != null && File.Exists(target))
                {
                    if (!tracked.Contains(target))
                        throw new IOException($"This file is managed outside UPM. Back it up and remove it before installing.\n{target}");
                    if (target.EndsWith(".ini", StringComparison.OrdinalIgnoreCase))
                    {
                        preserved.Add(target);
                        return null;
                    }
                }
                return target;
            }, transaction, progress, token);
            token.ThrowIfCancellationRequested();
            if (installed.Count == 0) throw new InvalidDataException("No add-on files found.");
            installed.AddRange(preserved);
            foreach (var obsolete in tracked.Except(installed, StringComparer.OrdinalIgnoreCase))
            {
                // Keep removed settings files for the user, but retire obsolete runtime files.
                if (!obsolete.EndsWith(".ini", StringComparison.OrdinalIgnoreCase))
                    transaction.RemoveFile(obsolete);
            }
            token.ThrowIfCancellationRequested();
            if (previous != null) records.Remove(previous);
            records.Add(new InstallMetadata
            {
                GameKey = game.Name,
                Ue4ssAddonName = layout.Name,
                Version = dropped.FileName,
                InstallDate = DateTime.Now,
                InstalledFiles = installed
            });
            _dataService.SaveData("addon_registry.json", registry);
            transaction.Commit();
            return true;
        }

        public async Task<bool> InstallRayReconstructionDll(Game game)
        {
            var dllDir = GamePathService.FindDlssDllDirectory(game, _pathService);
            if (dllDir == null)
            {
                throw new Exception("Could not locate DLSS directory in game files.");
            }
            
            var targetPath = Path.Combine(dllDir, "nvngx_dlssd.dll");
            const string dllUrl = "https://d25cpafae92g0h.cloudfront.net/nvngx_dlssd.dll";
            if (!AtomicFile.IsTrustedHttpsUrl(dllUrl, SharedHttpClient.TrustedDownloadHosts))
                throw new InvalidOperationException("Untrusted DLSS download URL.");

            using var timeoutCts = new System.Threading.CancellationTokenSource(TimeSpan.FromMinutes(2));
            var dllData = await SharedHttpClient.Instance.GetByteArrayAsync(dllUrl, timeoutCts.Token);
            if (dllData.Length < 64 || dllData[0] != (byte)'M' || dllData[1] != (byte)'Z')
            {
                throw new InvalidDataException("Downloaded Ray Reconstruction DLL is invalid or corrupted.");
            }

            await AtomicFile.WriteAllBytesAsync(targetPath, dllData, timeoutCts.Token);
            
            if (!string.IsNullOrEmpty(game.Config?.dlss_dll_path))
            {
                game.CachedDlssDllPath = dllDir;
            }
            
            return true;
        }
        
        private bool LoadSkipUE4SSPreference(string gameKey)
        {
            try
            {
                var preferences = _dataService.LoadData<UserPreferences>("preferences.json");
                return preferences.GetSkipUE4SS(gameKey);
            }
            catch (Exception ex)
            {
                System.Diagnostics.Debug.WriteLine($"Failed to load SkipUE4SS preference for {gameKey}: {ex.Message}");
                return false;
            }
        }

        private void SaveSkipUE4SSPreference(string gameKey, bool skipUE4SS)
        {
            try
            {
                // Reload preferences after the dialog so unrelated preference changes are preserved.
                var preferences = _dataService.LoadData<UserPreferences>("preferences.json");
                preferences.SetSkipUE4SS(gameKey, skipUE4SS);
                _dataService.SaveData("preferences.json", preferences);
            }
            catch (Exception ex)
            {
                System.Diagnostics.Debug.WriteLine($"Failed to save SkipUE4SS preference for {gameKey}: {ex.Message}");
            }
        }

        private async Task PrefetchManifestsAsync()
        {
            try
            {
                await _updateService.UpdateManifests().ConfigureAwait(false);
            }
            catch (Exception ex)
            {
                System.Diagnostics.Debug.WriteLine($"Manifest prefetch error: {ex.Message}");
            }
        }

        public async Task<bool> InstallFromS3(Game game, bool skipUE4SS = false)
        {
            try
            {
                await _updateService.UpdateManifests();
                
                var availableVersions = await _modVersionService.GetLast5VersionsAsync(
                    game.Name,
                    game.Platform,
                    game.Config?.mod_filename_prefixes);
                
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
                
                using var transferDialog = new ArchiveTransferDialog(selectedMod.FileName, App.MainWindow.Content.XamlRoot);
                transferDialog.ShowDownloading();

                string tempFile;
                try
                {
                    tempFile = await Task.Run(() => _s3ModService.DownloadModToFileAsync(
                        selectedMod, transferDialog.Progress, transferDialog.CancellationToken));
                }
                catch (OperationCanceledException) when (transferDialog.CancellationToken.IsCancellationRequested)
                {
                    await transferDialog.CloseAsync();
                    return false;
                }
                catch
                {
                    await transferDialog.CloseAsync();
                    throw;
                }

                try
                {
                    // Cancel pressed as the last bytes arrived.
                    if (transferDialog.CancellationToken.IsCancellationRequested)
                    {
                        await transferDialog.CloseAsync();
                        return false;
                    }

                    // Installing from the temp file keeps a single install path, so staging and merging
                    // of the user's files behaves identically however the archive arrived.
                    return await InstallModFromFile(game, tempFile, selectedMod.Version, transferDialog, skipUE4SS);
                }
                finally
                {
                    AtomicFile.SafeDelete(tempFile);
                }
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
        
        public async Task<bool> InstallFromFileWithPicker(Game game, Windows.Storage.StorageFile file, bool skipUE4SS = false)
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
                using var transferDialog = new ArchiveTransferDialog(file.Name, App.MainWindow.Content.XamlRoot);
                return await InstallModFromFile(game, file.Path, version, transferDialog, skipUE4SS);
            }
            catch (Exception ex)
            {
                System.Diagnostics.Debug.WriteLine($"InstallFromFile error: {ex.Message}\n{ex.StackTrace}");
                App.MainWindow?.DispatcherQueue?.TryEnqueue(async () =>
                {
                    try
                    {
                        if (App.MainWindow?.Content?.XamlRoot == null) return;
                        var dialog = new Microsoft.UI.Xaml.Controls.ContentDialog()
                        {
                            Title = "File Installation Failed",
                            Content = ex.Message,
                            CloseButtonText = "OK",
                            XamlRoot = App.MainWindow.Content.XamlRoot
                        };
                        await dialog.ShowAsync();
                    }
                    catch (Exception dialogEx)
                    {
                        System.Diagnostics.Debug.WriteLine($"Failed to show install error dialog: {dialogEx.Message}");
                    }
                });
                return false;
            }
        }
        
        /// <summary>
        /// Installs a mod by streaming directly from a local ZIP or 7z file path, showing
        /// extraction progress in <paramref name="transferDialog"/> and closing it afterwards.
        /// Avoids loading the entire archive into memory.
        /// </summary>
        private async Task<bool> InstallModFromFile(Game game, string archiveFilePath, string version, ArchiveTransferDialog transferDialog, bool skipUE4SS, bool fromDrop = false)
        {
            try
            {
                System.Diagnostics.Debug.WriteLine($"Starting InstallModFromFile from {archiveFilePath}...");

                // The user's config and keybinds are staged and merged inside InstallModFiles, so
                // there is nothing to back up here and nothing to put back on failure.
                bool result;
                transferDialog.ShowInstalling();
                try
                {
                    result = await Task.Run(() => InstallModFiles(
                        game, archiveFilePath, version, skipUE4SS, transferDialog.Progress, transferDialog.CancellationToken, fromDrop));
                }
                finally
                {
                    // Closed before any warning or failure dialog: WinUI allows one at a time.
                    await transferDialog.CloseAsync();
                }

                // Apply only after the install's rollback scope has ended. A preference
                // failure must not delete a successfully installed mod or its config.
                if (result && !skipUE4SS && game.Config?.install_root_only != true)
                {
                    try
                    {
                        var console = new ConsoleConfigurationService(PathService.GetDataPath());
                        console.Reapply(game.Name, GamePathService.GetUE4SSPath(game, _pathService));
                    }
                    catch (Exception exception)
                    {
                        System.Diagnostics.Debug.WriteLine($"Console preference restore failed for {game.Name}: {exception.Message}");
                        var warning = new Microsoft.UI.Xaml.Controls.ContentDialog
                        {
                            Title = "Mod installed — console settings need attention",
                            Content = "The mod was installed, but saved console settings could not be reapplied. They remain saved. Review Console Settings before launching the game.\n\n" + exception.Message,
                            CloseButtonText = "OK",
                            XamlRoot = App.MainWindow.Content.XamlRoot
                        };
                        await warning.ShowAsync();
                    }
                }

                System.Diagnostics.Debug.WriteLine($"InstallModFromFile complete, result: {result}");
                return result;
            }
            catch (OperationCanceledException) when (transferDialog.CancellationToken.IsCancellationRequested)
            {
                // The user cancelled; the install was rolled back, so there is nothing to report.
                return false;
            }
            catch (Exception ex)
            {
                System.Diagnostics.Debug.WriteLine($"InstallModFromFile error: {ex.Message}\n{ex.StackTrace}");
                ShowInstallationFailedDialog(ex.Message);
                return false;
            }
        }

        /// <summary>
        /// Surfaces an install failure on the UI thread. The caller keeps ownership of the return
        /// value; this only reports, so the message is shown exactly once per failed install.
        /// </summary>
        private void ShowInstallationFailedDialog(string message)
        {
            App.MainWindow?.DispatcherQueue?.TryEnqueue(async () =>
            {
                try
                {
                    if (App.MainWindow?.Content?.XamlRoot == null) return;
                    var dialog = new Microsoft.UI.Xaml.Controls.ContentDialog()
                    {
                        Title = "Installation Failed",
                        Content = message,
                        CloseButtonText = "OK",
                        XamlRoot = App.MainWindow.Content.XamlRoot
                    };
                    await dialog.ShowAsync();
                }
                catch (Exception dialogEx)
                {
                    System.Diagnostics.Debug.WriteLine($"Failed to show installation failed dialog: {dialogEx.Message}");
                }
            });
        }

        public async Task<bool> UpdateMod(Game game, bool mergeConfig = true)
        {
            return await InstallMod(game);
        }
        
        public async Task<bool> CheckForModUpdate(Game game)
        {
            try
            {
                var availableVersions = await _modVersionService.GetLast5VersionsAsync(
                    game.Name, game.Platform, game.Config?.mod_filename_prefixes);
                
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
                    Content = "Are you sure you want to uninstall this mod?\n\nSaved presets for this game will remain in the Ultra+ Mod Manager preset library.",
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
                    Content = "Delete UE4SS files too or just Ultra+ components?\n\nSaved presets for this game will remain in the Ultra+ Mod Manager preset library.",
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
                        var addons = dataService.LoadData<Dictionary<string, List<InstallMetadata>>>("addon_registry.json");
                        if (addons.TryGetValue(game.Name, out var records) &&
                            records.RemoveAll(record => record.Ue4ssAddonName != null) > 0)
                            dataService.SaveData("addon_registry.json", addons);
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
                        
                    // Delete PAK files and the configured launch script, but only if tracked.
                    foreach (var filePath in metadata.InstalledFiles)
                    {
                        var resolvedPath = _pathService.ResolvePath(filePath) ?? filePath;
                        System.Diagnostics.Debug.WriteLine($"Checking file: {resolvedPath}, exists: {File.Exists(resolvedPath)}");
                        var isLaunchScript = !string.IsNullOrWhiteSpace(game.Config?.launch_script) &&
                            Path.GetFileName(resolvedPath).Equals(game.Config.launch_script, StringComparison.OrdinalIgnoreCase);
                        if (File.Exists(resolvedPath) && (isLaunchScript || resolvedPath.Contains("Content\\Paks", StringComparison.OrdinalIgnoreCase) || resolvedPath.Contains("Content/Paks", StringComparison.OrdinalIgnoreCase)))
                        {
                            File.Delete(resolvedPath);
                            System.Diagnostics.Debug.WriteLine($"Deleted Ultra+ file: {resolvedPath}");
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



        private bool InstallModFiles(
            Game game,
            string archiveFilePath,
            string version,
            bool skipUE4SS,
            IProgress<ArchiveTransferProgress> progress,
            System.Threading.CancellationToken cancellationToken,
            bool fromDrop)
        {
            // Rolls back on any exit without Commit: files written so far are removed and the
            // files they replaced are restored, so cancelling or failing leaves the prior install.
            using var transaction = new ArchiveInstallTransaction();
            try
            {
                if (!string.IsNullOrWhiteSpace(game.ModSourceError))
                    throw new InvalidOperationException(game.ModSourceError);
                LaunchScriptService.ValidateFileName(game.Config?.launch_script);
                var basePath = GamePathService.GetInstallPath(game, _pathService);
                var projectPath = game.Config?.install_root_only == true
                    ? null
                    : GamePathService.GetGameContentPath(game, _pathService);
                var executablePath = game.Config?.install_root_only == true
                    ? null
                    : GamePathService.GetExecutablePath(game, _pathService);
                
                if (basePath == null)
                {
                    throw new Exception($"Could not resolve game install path. The path may be a broken symlink.");
                }

                if (game.Config?.install_root_only != true && string.IsNullOrEmpty(executablePath))
                {
                    throw new Exception("Could not locate the true game executable. UE4SS was not installed to avoid deploying it to the wrong folder.");
                }

                if (game.Config?.install_root_only != true && string.IsNullOrEmpty(projectPath))
                {
                    throw new Exception("Could not locate the Unreal project directory for this game.");
                }
                
                if (!Directory.Exists(basePath))
                {
                    throw new Exception($"Game directory not found: {basePath}");
                }
                
                var destinationDirectories = new List<string> { basePath };
                if (game.Config?.install_root_only != true)
                {
                    destinationDirectories.Add(projectPath);
                    destinationDirectories.Add(Path.GetDirectoryName(executablePath));
                }

                foreach (var destinationDirectory in destinationDirectories
                             .Where(path => !string.IsNullOrWhiteSpace(path))
                             .Distinct(StringComparer.OrdinalIgnoreCase))
                {
                    if (!Directory.Exists(destinationDirectory))
                    {
                        throw new Exception($"Installation destination not found: {destinationDirectory}");
                    }

                    if (!_pathService.IsWritable(destinationDirectory))
                    {
                        throw new Exception($"Cannot write to installation destination: {destinationDirectory}. Check permissions or if the path is on a different drive via symlink.");
                    }
                }
                
                System.Diagnostics.Debug.WriteLine($"Installing to base path: {basePath}");

                string ResolveInstallPath(ModArchiveFile entry)
                {
                    var relativePath = entry.FullName;

                    // Skip UE4SS files if user manages their own
                    if (skipUE4SS &&
                        !UltraPlusArchiveFileFilter.ShouldInstallWithUserManagedUE4SS(relativePath, game.Config?.launch_script))
                    {
                        return null;
                    }

                    var destinationPath = ModArchivePathMapper.ResolveDestinationPath(
                        relativePath,
                        basePath,
                        projectPath,
                        executablePath,
                        game.Config?.install_root_only == true,
                        game.Config?.executable_directory);

                    return RedirectUserOwnedFileToStaging(destinationPath);
                }

                using var archive = ModArchive.Open(archiveFilePath);
                if (archive.Files.Count == 0)
                {
                    throw new Exception("The mod archive appears to be empty or corrupted.");
                }

                if (fromDrop && (!DroppedMod.ContainsUltraPlusFiles(archive.Files) || Ue4ssAddonLayout.Detect(archive.Files) != null))
                    throw new InvalidDataException("This archive does not contain recognizable Ultra+ mod files.");

                var incomingUE4SSSignatureFiles = GetArchiveUE4SSSignaturePaths(archive, ResolveInstallPath);
                
                // Cancellation is honoured only up to here; the remaining steps are quick and
                // not all of them can be undone.
                var installedFiles = ExtractArchiveToDisk(archive, ResolveInstallPath, transaction, progress, cancellationToken);
                
                if (!installedFiles.Any())
                {
                    throw new Exception("No files were installed from the mod archive.");
                }

                // Reconcile staged user-owned configs and record metadata before committing so
                // archive rollback still has every .umm-backup intact if either step fails.
                installedFiles = ApplyStagedUserOwnedFiles(installedFiles);

                // Save install metadata and commit archive backups.
                SaveInstallMetadata(game, installedFiles, version);
                transaction.Commit();

                // Clean stale UE4SS signatures strictly AFTER Commit() so .umm-backup files are
                // never wiped prior to a potential rollback.
                if (incomingUE4SSSignatureFiles.Any())
                {
                    try
                    {
                        var deletedCount = UE4SSSignatureCleanup.SynchronizeSignatureDirectories(
                            incomingUE4SSSignatureFiles,
                            _pathService);

                        System.Diagnostics.Debug.WriteLine(
                            $"Removed {deletedCount} file(s) not included in the new UE4SS signatures.");
                    }
                    catch (Exception cleanupEx)
                    {
                        System.Diagnostics.Debug.WriteLine($"Non-fatal UE4SS signature cleanup warning: {cleanupEx.Message}");
                    }
                }

                return true;
            }
            catch (Exception ex)
            {
                System.Diagnostics.Debug.WriteLine($"Install failed, rolling back: {ex.Message}");
                throw;
            }
        }

        private static List<string> GetArchiveUE4SSSignaturePaths(
            ModArchive archive,
            Func<ModArchiveFile, string> resolveDestinationPath)
        {
            return archive.Files
                .Select(resolveDestinationPath)
                .Where(destinationPath =>
                    destinationPath != null && UE4SSSignatureCleanup.IsSignaturePath(destinationPath))
                .ToList();
        }

        /// <summary>
        /// Streams archive files directly to disk through <paramref name="transaction"/> instead of
        /// buffering them in memory, so arbitrarily large files install and the caller can roll
        /// back. Files whose resolved destination is null are skipped. Cancellation surfaces as
        /// <see cref="OperationCanceledException"/>, never wrapped.
        /// </summary>
        private static List<string> ExtractArchiveToDisk(
            ModArchive archive,
            Func<ModArchiveFile, string> resolveDestPath,
            ArchiveInstallTransaction transaction,
            IProgress<ArchiveTransferProgress> progress,
            System.Threading.CancellationToken cancellationToken)
        {
            try
            {
                System.Diagnostics.Debug.WriteLine($"Archive file count: {archive.Files.Count}");
                archive.ReadFiles((entry, openEntry) =>
                {
                    var destPath = resolveDestPath(entry);
                    if (destPath == null) return;

                    try
                    {
                        System.Diagnostics.Debug.WriteLine($"Extracting: {entry.FullName} ({entry.Length} bytes) -> {destPath}");
                        using var entryStream = openEntry();
                        transaction.WriteFile(destPath, entryStream, cancellationToken);
                    }
                    catch (Exception ex) when (ex is not OperationCanceledException && !cancellationToken.IsCancellationRequested)
                    {
                        System.Diagnostics.Debug.WriteLine($"Failed to extract {entry.FullName}: {ex.Message}");
                        throw new ArchiveExtractionException($"Failed to extract '{entry.FullName}' from the archive: {ex.Message}", ex);
                    }
                }, progress, cancellationToken);
                System.Diagnostics.Debug.WriteLine($"Successfully extracted {transaction.WrittenFiles.Count} files to disk");
            }
            catch (Exception ex) when (ex is not ArchiveExtractionException and not OperationCanceledException && !cancellationToken.IsCancellationRequested)
            {
                System.Diagnostics.Debug.WriteLine($"Archive extraction failed: {ex.Message}");
                throw new ArchiveExtractionException($"Invalid or corrupted archive: {ex.Message}", ex);
            }

            return transaction.WrittenFiles.ToList();
        }

        private sealed class ArchiveExtractionException : Exception
        {
            public ArchiveExtractionException(string message, Exception innerException) : base(message, innerException)
            {
            }
        }

        /// <summary>
        /// Sends a user-owned file to a staging name so extraction never writes over the copy the
        /// user has been editing. Every other archive file installs straight to its destination.
        /// </summary>
        private static string RedirectUserOwnedFileToStaging(string destinationPath)
        {
            if (string.IsNullOrEmpty(destinationPath)) return destinationPath;

            var fileName = Path.GetFileName(destinationPath);
            var isUserOwned = UserOwnedFileNames.Any(
                userOwnedName => fileName.Equals(userOwnedName, StringComparison.OrdinalIgnoreCase));

            return isUserOwned ? destinationPath + StagedFileSuffix : destinationPath;
        }

        /// <summary>
        /// Folds every staged file into the user's copy and reports the paths that actually landed,
        /// so install metadata records the real files rather than the staging names.
        /// </summary>
        private List<string> ApplyStagedUserOwnedFiles(List<string> installedFiles)
        {
            var appliedFiles = new List<string>(installedFiles.Count);

            foreach (var installedFile in installedFiles)
            {
                if (!installedFile.EndsWith(StagedFileSuffix, StringComparison.OrdinalIgnoreCase))
                {
                    appliedFiles.Add(installedFile);
                    continue;
                }

                appliedFiles.AddRange(ApplyStagedUserOwnedFile(installedFile));
            }

            return appliedFiles;
        }

        /// <summary>
        /// Merges one staged file over the user's copy, or adopts it wholesale on a first install.
        /// The staged file is only removed once the merged result is in place.
        /// </summary>
        private IEnumerable<string> ApplyStagedUserOwnedFile(string stagedPath)
        {
            var targetPath = stagedPath.Substring(0, stagedPath.Length - StagedFileSuffix.Length);
            var appliedFiles = new List<string> { targetPath };

            // The pristine shipped config is what "restore defaults" and the settings UI read to
            // show a setting's default, so it is refreshed from the staged copy before merging.
            if (Path.GetFileName(targetPath).Equals(ConfigFileName, StringComparison.OrdinalIgnoreCase))
            {
                var defaultPath = Path.ChangeExtension(targetPath, ".default");
                File.Copy(stagedPath, defaultPath, true);
                appliedFiles.Add(defaultPath);
            }

            if (File.Exists(targetPath))
            {
                var mergedLines = UltraPlusConfigMerge.Merge(
                    File.ReadAllLines(stagedPath),
                    File.ReadAllLines(targetPath));

                WriteAllLinesAtomically(targetPath, mergedLines);
                File.Delete(stagedPath);

                System.Diagnostics.Debug.WriteLine($"Merged user settings into: {targetPath}");
            }
            else
            {
                File.Move(stagedPath, targetPath, overwrite: true);
                System.Diagnostics.Debug.WriteLine($"Installed shipped defaults to: {targetPath}");
            }

            return appliedFiles;
        }

        /// <summary>
        /// Writes through a sibling temp file and swaps it in, so an interrupted write cannot leave
        /// the user with a truncated config.
        /// </summary>
        private static void WriteAllLinesAtomically(string targetPath, IReadOnlyList<string> lines)
        {
            AtomicFile.WriteAllLines(targetPath, lines);
        }

        
        public Task<bool> RestoreDefaults(Game game)
        {
            try
            {
                var configPath = game.GetConfigPath();
                if (configPath != null)
                {
                    var defaultPath = Path.ChangeExtension(configPath, ".default");
                    if (File.Exists(defaultPath))
                    {
                        AtomicFile.CopyFileAtomically(defaultPath, configPath);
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
            var registry = _dataService.LoadData<InstallRegistry>("install_registry.json");
            
            registry.Installations[game.Name] = new InstallMetadata
            {
                GameKey = game.Name,
                InstallDate = DateTime.Now,
                InstalledFiles = installedFiles,
                Version = version
            };
            
            _dataService.SaveData("install_registry.json", registry);
        }
        
        public async Task<bool> InstallAddon(Game game, Windows.Storage.StorageFile file = null)
        {
            if (file == null)
            {
                return await InstallAddonFromS3(game);
            }

            // Stream directly from the file path — no need to load into memory.
            // Any error propagates to the caller (ViewModel), which owns the single
            // error dialog. Handling it here as well would open two dialogs and crash WinUI,
            // so the progress dialog is closed before the error leaves this method.
            // Cancelling surfaces as OperationCanceledException after the install is rolled back.
            using var transferDialog = new ArchiveTransferDialog(file.Name, App.MainWindow.Content.XamlRoot);
            transferDialog.ShowInstalling();
            try
            {
                return await InstallAddonFromArchive(
                    game, file.Path, file.Name, transferDialog.Progress, transferDialog.CancellationToken);
            }
            finally
            {
                await transferDialog.CloseAsync();
            }
        }

        private async Task<bool> InstallAddonFromArchive(
            Game game,
            string archiveFilePath,
            string fileName,
            IProgress<ArchiveTransferProgress> progress,
            System.Threading.CancellationToken cancellationToken)
        {
            // Rolls back on any exit without Commit, restoring files the add-on replaced.
            using var transaction = new ArchiveInstallTransaction();
            try
            {
                System.Diagnostics.Debug.WriteLine($"Installing addon from {fileName}...");
                bool installRootOnly = game.Config?.install_root_only == true;

                using var archive = await Task.Run(() => ModArchive.Open(archiveFilePath));
                if (archive.Files.Count == 0)
                {
                    throw new Exception("The add-on archive appears to be empty or corrupted.");
                }

                // First pass: validate the archive contains expected file types
                bool hasModFiles = false;
                bool hasPakFiles = false;
                bool hasExecutableDirFiles = false;
                foreach (var entry in archive.Files)
                {
                    if (installRootOnly)
                    {
                        hasModFiles = true;
                        if (AddonFilePlacement.IsAsiFile(entry.FullName) ||
                            AddonFilePlacement.IsReShadeAddonFile(entry.FullName))
                        {
                            hasExecutableDirFiles = true;
                        }
                        continue;
                    }

                    if (AddonFilePlacement.IsPakFile(entry.FullName))
                    {
                        hasModFiles = true;
                        hasPakFiles = true;
                    }
                    else if (AddonFilePlacement.IsAsiFile(entry.FullName) ||
                             AddonFilePlacement.IsReShadeAddonFile(entry.FullName))
                    {
                        hasModFiles = true;
                        hasExecutableDirFiles = true;
                    }
                }
                
                if (!hasModFiles)
                {
                    throw new Exception("The selected archive does not contain any PAK, UCAS, SIG, UTOC, ASI, or ADDON64 files.");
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

                if (hasExecutableDirFiles)
                {
                    var executablePath = GamePathService.GetExecutablePath(game, _pathService);
                    executableDirectory = string.IsNullOrEmpty(executablePath)
                        ? null
                        : Path.GetDirectoryName(executablePath);

                    if (string.IsNullOrEmpty(executableDirectory) || !Directory.Exists(executableDirectory))
                    {
                        throw new Exception("Could not locate the game executable directory for ASI or ReShade addon installation.");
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
                var installedFiles = await Task.Run(() =>
                {
                    return ExtractArchiveToDisk(archive, entry =>
                    {
                        if (installRootOnly)
                        {
                            if (AddonFilePlacement.IsAsiFile(entry.FullName) ||
                                AddonFilePlacement.IsReShadeAddonFile(entry.FullName))
                            {
                                return AddonFilePlacement.ResolveDestinationPath(
                                    entry.FullName,
                                    targetPath,
                                    executableDirectory);
                            }

                            return ModArchivePathMapper.ResolveDestinationPath(
                                entry.FullName,
                                targetPath,
                                null,
                                null,
                                installRootOnly: true);
                        }

                        return AddonFilePlacement.ResolveDestinationPath(
                            entry.FullName,
                            targetPath,
                            executableDirectory);
                    }, transaction, progress, cancellationToken);
                });
                
                if (!installedFiles.Any())
                {
                    throw new Exception("No addon files were installed.");
                }
                
                // Save addon install metadata
                SaveAddonInstallMetadata(game, fileName, installedFiles);
                transaction.Commit();
                return true;
            }
            catch (Exception ex)
            {
                System.Diagnostics.Debug.WriteLine($"Addon install error, rolling back: {ex.Message}\n{ex.StackTrace}");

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
                var addonToRemove = gameAddons.FirstOrDefault(a => addon.IsStandalone
                    ? string.Equals(a.Ue4ssAddonName, addon.FileName, StringComparison.OrdinalIgnoreCase)
                    : a.Ue4ssAddonName == null && ModVersionService.VersionMatchesAddon(a.Version, addon.FileName));
                
                if (addonToRemove == null)
                {
                    throw new Exception($"No installation data found for addon '{addon.Name}'.");
                }
                
                if (addon.IsStandalone)
                {
                    var dir = DroppedMod.Ue4ssDirectory(game);
                    if (dir == null || addonToRemove.InstalledFiles.Any(path =>
                        !Ue4ssAddonLayout.IsTrackedPathSafe(dir, addon.FileName, path)))
                        throw new InvalidDataException("The saved add-on paths no longer match this game's UE4SS folder. No files were removed.");
                    if ((await Task.Run(game.ProbeStatus)).IsRunning)
                        throw new InvalidOperationException($"Close {game.DisplayName} before removing this add-on.");
                }

                var deletedFiles = 0;
                var failedFiles = new List<string>();
                var remainingFiles = new List<string>();
                
                // Delete tracked files
                foreach (var filePath in addonToRemove.InstalledFiles)
                {
                    try
                    {
                        if (File.Exists(filePath))
                        {
                            AtomicFile.ClearReadOnly(filePath);
                            File.Delete(filePath);
                            deletedFiles++;
                        }
                    }
                    catch (Exception ex)
                    {
                        failedFiles.Add($"{Path.GetFileName(filePath)}: {ex.Message}");
                        remainingFiles.Add(filePath);
                    }
                }
                
                if (remainingFiles.Any())
                {
                    // Keep failed files tracked in the registry so the user can retry uninstalling them.
                    addonToRemove.InstalledFiles = remainingFiles;
                    _dataService.SaveData("addon_registry.json", registry);
                    throw new Exception($"Partially uninstalled. Failed to delete {failedFiles.Count} files: {string.Join(", ", failedFiles.Take(3))}{(failedFiles.Count > 3 ? "..." : "")}");
                }

                // Remove from registry only after all tracked files were removed
                gameAddons.Remove(addonToRemove);
                _dataService.SaveData("addon_registry.json", registry);
                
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
            registry[game.Name].RemoveAll(a => a.Ue4ssAddonName == null &&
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
                await _updateService.UpdateManifests();
                
                var availableAddons = await _modVersionService.GetAvailableAddonsAsync(game.Name, addonName);
                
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
                
                using var transferDialog = new ArchiveTransferDialog(selectedAddon.FileName, App.MainWindow.Content.XamlRoot);
                transferDialog.ShowDownloading();

                string tempFile;
                try
                {
                    // Off the UI thread; Progress<T> marshals updates back to the dialog.
                    tempFile = await Task.Run(() => _s3ModService.DownloadModToFileAsync(
                        selectedAddon, transferDialog.Progress, transferDialog.CancellationToken));
                }
                catch (OperationCanceledException) when (transferDialog.CancellationToken.IsCancellationRequested)
                {
                    await transferDialog.CloseAsync();
                    return false;
                }
                catch
                {
                    await transferDialog.CloseAsync();
                    throw;
                }

                try
                {
                    // Cancel pressed as the last bytes arrived.
                    if (transferDialog.CancellationToken.IsCancellationRequested) return false;

                    transferDialog.ShowInstalling();
                    return await InstallAddonFromArchive(
                        game, tempFile, selectedAddon.FileName, transferDialog.Progress, transferDialog.CancellationToken);
                }
                catch (OperationCanceledException) when (transferDialog.CancellationToken.IsCancellationRequested)
                {
                    // Cancelled during extraction; the install was rolled back.
                    return false;
                }
                finally
                {
                    await transferDialog.CloseAsync();
                    AtomicFile.SafeDelete(tempFile);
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
            // Drop the archive extension first: ".7z" would otherwise read as a version component.
            if (ModArchive.HasSupportedExtension(filename))
            {
                filename = Path.GetFileNameWithoutExtension(filename);
            }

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