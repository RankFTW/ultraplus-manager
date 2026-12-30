using System;
using System.Diagnostics;
using System.IO;
using System.Threading;
using System.Threading.Tasks;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;
using UltraPlusManager.Linux.Services;
using UltraPlusModManager.Models;
using UltraPlusModManager.Services;

namespace UltraPlusManager.Linux.Views;

/// <summary>
/// Modal update notification and download/install window for Linux releases.
/// Mirrors Windows MainViewModel.ShowUpdateDialog + DownloadAndInstallUpdate.
/// </summary>
public sealed class AppUpdateWindow : Window
{
    private readonly VersionInfo _versionInfo;
    private readonly IAppUpdateService _updateService;
    private readonly Action _requestAppShutdown;
    private readonly ProgressBar _progressBar;
    private readonly TextBlock _statusText;
    private readonly Button _primaryButton;
    private readonly Button _secondaryButton;

    private CancellationTokenSource? _downloadCts;
    private AppUpdateDownloadResult? _downloadResult;
    private bool _isDownloading;

    public AppUpdateWindow(
        VersionInfo versionInfo,
        string currentVersion,
        IAppUpdateService updateService,
        Action requestAppShutdown)
    {
        _versionInfo = versionInfo;
        _updateService = updateService;
        _requestAppShutdown = requestAppShutdown;

        Title = "Update Available";
        Width = 540;
        SizeToContent = SizeToContent.Height;
        CanResize = false;
        WindowStartupLocation = WindowStartupLocation.CenterOwner;
        Background = new SolidColorBrush(Color.Parse("#1E1E1E"));

        var sizeMb = versionInfo.InstallerSize / (1024.0 * 1024.0);
        var sizeSuffix = versionInfo.InstallerSize > 0 ? $" ({sizeMb:F1} MB)" : string.Empty;

        var root = new StackPanel { Margin = new Thickness(20), Spacing = 12 };

        root.Children.Add(new TextBlock
        {
            Text = $"Ultra+ Manager v{versionInfo.Version} is available{sizeSuffix}",
            FontSize = 18,
            FontWeight = FontWeight.Bold,
            Foreground = Brushes.White,
            TextWrapping = TextWrapping.Wrap
        });

        root.Children.Add(new TextBlock
        {
            Text = $"Current version: v{currentVersion}",
            Opacity = 0.75,
            Foreground = Brushes.White
        });

        if (!string.IsNullOrWhiteSpace(versionInfo.Changelog))
        {
            root.Children.Add(new TextBlock
            {
                Text = "What's New:",
                FontWeight = FontWeight.SemiBold,
                Foreground = Brushes.White,
                Margin = new Thickness(0, 4, 0, 0)
            });

            root.Children.Add(new Border
            {
                Background = new SolidColorBrush(Color.Parse("#2D2D30")),
                CornerRadius = new CornerRadius(6),
                Padding = new Thickness(12),
                MaxHeight = 260,
                Child = new ScrollViewer
                {
                    Content = new TextBlock
                    {
                        Text = versionInfo.Changelog.Trim(),
                        TextWrapping = TextWrapping.Wrap,
                        Foreground = Brushes.White,
                        FontSize = 12
                    }
                }
            });
        }

        _progressBar = new ProgressBar
        {
            Minimum = 0,
            Maximum = 100,
            Height = 6,
            IsVisible = false
        };

        _statusText = new TextBlock
        {
            FontSize = 12,
            Opacity = 0.85,
            Foreground = Brushes.White,
            TextWrapping = TextWrapping.Wrap,
            IsVisible = false
        };

        root.Children.Add(_progressBar);
        root.Children.Add(_statusText);

        _secondaryButton = new Button { Content = "Later" };
        _secondaryButton.Click += (_, _) => OnSecondaryClicked();

        _primaryButton = new Button
        {
            Content = "Download & Update",
            Background = new SolidColorBrush(Color.Parse("#8C55F4")),
            Foreground = Brushes.White
        };
        _primaryButton.Click += async (_, _) => await OnPrimaryClickedAsync();

        var actions = new StackPanel
        {
            Orientation = Orientation.Horizontal,
            HorizontalAlignment = HorizontalAlignment.Right,
            Spacing = 8,
            Margin = new Thickness(0, 4, 0, 0)
        };
        actions.Children.Add(_secondaryButton);
        actions.Children.Add(_primaryButton);
        root.Children.Add(actions);

        Content = root;
        Closing += (_, _) =>
        {
            _downloadCts?.Cancel();
            if (_downloadResult is { Success: true, CanSelfUpdate: true })
                _updateService.CleanupUpdateArtifacts(_downloadResult.ArchivePath, _downloadResult.StagingRootDirectory);
        };
    }

    private async Task OnPrimaryClickedAsync()
    {
        // Step 2: Apply already downloaded update
        if (_downloadResult is { Success: true })
        {
            if (_downloadResult.CanSelfUpdate &&
                !string.IsNullOrWhiteSpace(_downloadResult.StagingRootDirectory) &&
                !string.IsNullOrWhiteSpace(_downloadResult.ArchivePath))
            {
                try
                {
                    var launched = _updateService.LaunchSelfUpdate(
                        _downloadResult.StagingRootDirectory,
                        _downloadResult.ArchivePath);
                    if (launched)
                    {
                        // Prevent Closing handler from deleting the staged update the helper script is about to apply
                        _downloadResult = null;
                        Close();
                        _requestAppShutdown();
                        return;
                    }
                }
                catch (Exception ex)
                {
                    _statusText.Text = $"Could not launch updater: {ex.Message}";
                    _statusText.IsVisible = true;
                    return;
                }
            }
            else if (!string.IsNullOrWhiteSpace(_downloadResult.ArchivePath))
            {
                var folder = Path.GetDirectoryName(_downloadResult.ArchivePath);
                if (!string.IsNullOrEmpty(folder))
                {
                    try
                    {
                        Process.Start(new ProcessStartInfo { FileName = folder, UseShellExecute = true });
                    }
                    catch { }
                }
                Close();
                return;
            }
        }

        if (_isDownloading) return;

        // Step 1: Download, verify, and stage
        _isDownloading = true;
        _primaryButton.IsEnabled = false;
        _secondaryButton.Content = "Cancel";
        _progressBar.IsVisible = true;
        _progressBar.IsIndeterminate = true;
        _statusText.IsVisible = true;
        _statusText.Text = "Downloading update...";

        _downloadCts = new CancellationTokenSource();
        var progress = new Progress<ArchiveTransferProgress>(report =>
        {
            _progressBar.IsIndeterminate = !report.IsDeterminate;
            _progressBar.Value = report.Percent;
            _statusText.Text = report.Describe();
        });

        try
        {
            var result = await _updateService.DownloadAndStageUpdateAsync(_versionInfo, progress, _downloadCts.Token);
            _downloadResult = result;

            if (result.Success)
            {
                _progressBar.IsIndeterminate = false;
                _progressBar.Value = 100;
                if (result.CanSelfUpdate)
                {
                    _statusText.Text = "Update downloaded and verified. Click Install & Relaunch to apply it now.";
                    _primaryButton.Content = "Install & Relaunch";
                    _primaryButton.IsEnabled = true;
                    _secondaryButton.Content = "Cancel";
                }
                else
                {
                    _statusText.Text =
                        $"Update downloaded and verified to:\n{result.ArchivePath}\n\n" +
                        "This install folder is read-only, so extract the archive manually to update.";
                    _primaryButton.Content = "Open Updates Folder";
                    _primaryButton.IsEnabled = true;
                    _secondaryButton.Content = "Close";
                }
            }
            else
            {
                _progressBar.IsVisible = false;
                _statusText.Text = result.ErrorMessage ?? "Failed to download or verify the update.";
                _primaryButton.Content = "Retry Download";
                _primaryButton.IsEnabled = true;
                _secondaryButton.Content = "Close";
            }
        }
        finally
        {
            _isDownloading = false;
            _downloadCts?.Dispose();
            _downloadCts = null;
        }
    }

    private void OnSecondaryClicked()
    {
        if (_isDownloading)
        {
            _downloadCts?.Cancel();
            return;
        }
        Close();
    }
}
