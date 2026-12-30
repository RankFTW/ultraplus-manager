using System;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using UltraPlusModManager.Services;

namespace UltraPlusModManager.Views
{
    /// <summary>
    /// Shows download and extraction progress for a mod or add-on archive, with Cancel for both
    /// stages. Installs write through <see cref="ArchiveInstallTransaction"/>, so cancelling
    /// mid-extraction restores the previous files.
    /// </summary>
    public sealed class ArchiveTransferDialog : IDisposable
    {
        private const string CancelText = "Cancel";

        private readonly string _fileName;
        private readonly ContentDialog _dialog;
        private readonly ProgressBar _progressBar;
        private readonly TextBlock _statusText;
        private readonly CancellationTokenSource _cancellation = new();
        private Task<ContentDialogResult> _showTask;
        private ArchiveTransferStage _stage;
        private bool _canCancel;
        private bool _isShown;
        private bool _isClosing;
        private bool _disposed;

        public ArchiveTransferDialog(string fileName, XamlRoot xamlRoot)
        {
            _fileName = fileName;
            _progressBar = new ProgressBar
            {
                Minimum = 0,
                Maximum = 100,
                Width = 300,
                IsIndeterminate = true
            };
            _statusText = new TextBlock
            {
                Margin = new Thickness(0, 8, 0, 0),
                HorizontalAlignment = HorizontalAlignment.Center
            };

            var panel = new StackPanel();
            panel.Children.Add(_progressBar);
            panel.Children.Add(_statusText);

            _dialog = new ContentDialog
            {
                Content = panel,
                XamlRoot = xamlRoot
            };
            _dialog.Closing += OnClosing;

            Progress = new Progress<ArchiveTransferProgress>(Show);
        }

        public IProgress<ArchiveTransferProgress> Progress { get; }

        /// <summary>Cancelled when the user presses Cancel (or Escape) while it is offered.</summary>
        public CancellationToken CancellationToken => _cancellation.Token;

        public void ShowDownloading()
        {
            _stage = ArchiveTransferStage.Downloading;
            _dialog.Title = $"Downloading {_fileName}";
            _statusText.Text = "Starting download...";
            SetCancellable(true);
            ShowDialog();
        }

        public void ShowInstalling()
        {
            _stage = ArchiveTransferStage.Extracting;
            _dialog.Title = $"Installing {_fileName}";
            _progressBar.IsIndeterminate = true;
            _statusText.Text = "Installing...";
            SetCancellable(true);
            ShowDialog();
        }

        public void Close()
        {
            _isClosing = true;
            try { _dialog.Hide(); } catch { }
        }

        /// <summary>
        /// Closes the dialog and awaits completion of its <see cref="ContentDialog.ShowAsync"/>
        /// lifecycle so a subsequent <see cref="ContentDialog"/> does not race with WinUI's
        /// single-active-dialog limit.
        /// </summary>
        public async Task CloseAsync()
        {
            Close();
            if (_showTask != null)
            {
                try { await _showTask; } catch { }
            }
        }

        public void Dispose()
        {
            if (_disposed) return;
            _disposed = true;
            _dialog.Closing -= OnClosing;
            Close();
            _cancellation.Dispose();
        }

        private void ShowDialog()
        {
            if (_isShown) return;
            _isShown = true;
            _showTask = ShowDialogSafeAsync();
        }

        private async Task<ContentDialogResult> ShowDialogSafeAsync()
        {
            try
            {
                return await _dialog.ShowAsync();
            }
            catch (Exception ex)
            {
                System.Diagnostics.Debug.WriteLine($"ArchiveTransferDialog.ShowAsync failed: {ex.Message}");
                return ContentDialogResult.None;
            }
        }

        private void SetCancellable(bool canCancel)
        {
            _canCancel = canCancel;
            _dialog.CloseButtonText = canCancel ? CancelText : string.Empty;
        }

        private void Show(ArchiveTransferProgress progress)
        {
            // Late reports from a finished stage, or after Cancel, must not overwrite the status.
            if (_isClosing || _disposed || _cancellation.IsCancellationRequested || progress.Stage != _stage) return;

            _progressBar.IsIndeterminate = !progress.IsDeterminate;
            _progressBar.Value = progress.Percent;

            if (progress.Stage == ArchiveTransferStage.Extracting &&
                progress.IsDeterminate &&
                progress.CompletedBytes >= progress.TotalBytes)
            {
                SetCancellable(false);
                _statusText.Text = "Finishing...";
                return;
            }

            _statusText.Text = progress.Describe();
        }

        private void OnClosing(ContentDialog sender, ContentDialogClosingEventArgs args)
        {
            if (_isClosing) return;

            args.Cancel = true;
            if (!_canCancel) return;

            SetCancellable(false);
            _progressBar.IsIndeterminate = true;
            _statusText.Text = "Cancelling...";
            if (!_disposed)
            {
                try { _cancellation.Cancel(); } catch { }
            }
        }
    }
}
