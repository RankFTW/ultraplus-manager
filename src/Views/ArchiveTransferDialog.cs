using System;
using System.Threading;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using UltraPlusModManager.Services;

namespace UltraPlusModManager.Views
{
    /// <summary>
    /// Shows download and extraction progress for a mod or add-on archive, with Cancel for both
    /// stages. Installs write through <see cref="ArchiveInstallTransaction"/>, so cancelling
    /// mid-extraction restores the previous files. Once extraction reports 100% the remaining
    /// steps are quick and not fully reversible, so Cancel is withdrawn ("Finishing...").
    /// After Cancel the dialog stays open showing "Cancelling..." until the owner calls
    /// <see cref="Close"/>, which every path must do once the operation has stopped.
    /// Create and use it on the UI thread; <see cref="Progress"/> marshals reports back to it.
    /// Close it before showing any other ContentDialog, since WinUI allows only one at a time.
    /// </summary>
    public sealed class ArchiveTransferDialog
    {
        private const string CancelText = "Cancel";

        private readonly string _fileName;
        private readonly ContentDialog _dialog;
        private readonly ProgressBar _progressBar;
        private readonly TextBlock _statusText;
        private readonly CancellationTokenSource _cancellation = new();
        private ArchiveTransferStage _stage;
        private bool _canCancel;
        private bool _isShown;
        private bool _isClosing;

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
            _dialog.Hide();
        }

        private void ShowDialog()
        {
            if (_isShown) return;
            _isShown = true;
            _ = _dialog.ShowAsync();
        }

        private void SetCancellable(bool canCancel)
        {
            _canCancel = canCancel;
            _dialog.CloseButtonText = canCancel ? CancelText : string.Empty;
        }

        private void Show(ArchiveTransferProgress progress)
        {
            // Late reports from a finished stage, or after Cancel, must not overwrite the status.
            if (_isClosing || _cancellation.IsCancellationRequested || progress.Stage != _stage) return;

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

            // Stay open until the owner calls Close: rolling back takes a moment, and the dialog
            // is the only feedback that the cancel is being handled.
            args.Cancel = true;
            if (!_canCancel) return;

            SetCancellable(false);
            _progressBar.IsIndeterminate = true;
            _statusText.Text = "Cancelling...";
            _cancellation.Cancel();
        }
    }
}
