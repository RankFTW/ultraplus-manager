using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Platform.Storage;
using UltraPlusManager.Linux.Models;

namespace UltraPlusManager.Linux.Views;

public sealed record ModSourceDialogResult(int? EngineVersion, string ExecutablePath, bool DeleteUE4SS);

/// <summary>
/// Dialog for switching a game's mod source between Automatic (game-specific), UE4 Generic, and UE5 Generic.
/// Mirrors Windows MainViewModel.ChangeModSource.
/// </summary>
public sealed class ModSourceWindow : Window
{
    private readonly ComboBox _sourceCombo;
    private readonly TextBox _executableTextBox;
    private readonly Button _browseExeButton;
    private readonly Button _browseFolderButton;
    private readonly CheckBox _keepUe4ssCheckBox;
    private readonly bool _isManualGenericGame;

    public ModSourceWindow(
        Game game,
        int? currentGenericEngine,
        bool isManualGenericGame,
        string initialExecutablePath)
    {
        _isManualGenericGame = isManualGenericGame;

        Title = $"Mod Source — {game.DisplayName}";
        Width = 580;
        SizeToContent = SizeToContent.Height;
        CanResize = false;
        WindowStartupLocation = WindowStartupLocation.CenterOwner;
        Background = new SolidColorBrush(Color.Parse("#1E1E1E"));

        var items = isManualGenericGame
            ? new List<string> { "UE4 Generic (UE4_Generic)", "UE5 Generic (UE5_Generic)" }
            : new List<string> { "Automatic (game-specific)", "UE4 Generic (UE4_Generic)", "UE5 Generic (UE5_Generic)" };

        var selectedIndex = isManualGenericGame
            ? (currentGenericEngine == 4 ? 0 : 1)
            : (currentGenericEngine == null ? 0 : currentGenericEngine == 4 ? 1 : 2);

        _sourceCombo = new ComboBox
        {
            ItemsSource = items,
            SelectedIndex = selectedIndex,
            HorizontalAlignment = HorizontalAlignment.Stretch
        };

        _executableTextBox = new TextBox
        {
            Text = initialExecutablePath,
            Watermark = "Path to game folder or Windows .exe under Binaries/Win64 or WinGDK",
            HorizontalAlignment = HorizontalAlignment.Stretch
        };

        _browseExeButton = new Button { Content = "Browse .exe…" };
        _browseFolderButton = new Button { Content = "Browse Folder…" };
        _browseExeButton.Click += async (_, _) => await BrowseExecutableAsync();
        _browseFolderButton.Click += async (_, _) => await BrowseFolderAsync();

        _keepUe4ssCheckBox = new CheckBox
        {
            Content = "Keep existing UE4SS files when removing the current mod",
            IsVisible = game.HasUltraPlus && !game.IsRootOnlyMod
        };

        _sourceCombo.SelectionChanged += (_, _) => UpdateExecutableInputState();

        var root = new StackPanel { Margin = new Thickness(20), Spacing = 12 };

        root.Children.Add(new TextBlock
        {
            Text = "Mod source",
            FontWeight = FontWeight.SemiBold,
            Foreground = Brushes.White
        });
        root.Children.Add(_sourceCombo);

        root.Children.Add(new TextBlock
        {
            Text = "Game executable or install folder (correct this if detection is wrong)",
            FontWeight = FontWeight.SemiBold,
            Foreground = Brushes.White,
            Margin = new Thickness(0, 4, 0, 0)
        });
        root.Children.Add(_executableTextBox);

        var browseRow = new StackPanel
        {
            Orientation = Orientation.Horizontal,
            Spacing = 8
        };
        browseRow.Children.Add(_browseFolderButton);
        browseRow.Children.Add(_browseExeButton);
        root.Children.Add(browseRow);

        if (game.HasModSourceError)
        {
            root.Children.Add(new Border
            {
                Background = new SolidColorBrush(Color.Parse("#4A2626")),
                BorderBrush = new SolidColorBrush(Color.Parse("#E05A5A")),
                BorderThickness = new Thickness(1),
                CornerRadius = new CornerRadius(4),
                Padding = new Thickness(10),
                Child = new TextBlock
                {
                    Text = game.ModSourceError,
                    TextWrapping = TextWrapping.Wrap,
                    Foreground = Brushes.White
                }
            });
        }

        if (_keepUe4ssCheckBox.IsVisible)
            root.Children.Add(_keepUe4ssCheckBox);

        root.Children.Add(new TextBlock
        {
            Text = "Switching sources removes the tracked current mod first, then installs from the selected source. Saved library presets remain available. If installation is cancelled or fails after removal, the old mod is not restored. Generic compatibility is not guaranteed. Close the game before continuing.",
            TextWrapping = TextWrapping.Wrap,
            Foreground = new SolidColorBrush(Color.Parse("#CCCCCC")),
            FontSize = 12
        });

        var actions = new StackPanel
        {
            Orientation = Orientation.Horizontal,
            HorizontalAlignment = HorizontalAlignment.Right,
            Spacing = 8,
            Margin = new Thickness(0, 6, 0, 0)
        };

        var cancelButton = new Button { Content = "Cancel" };
        cancelButton.Click += (_, _) => Close(null);

        var applyButton = new Button
        {
            Content = "Switch and Install",
            Background = new SolidColorBrush(Color.Parse("#8C55F4")),
            Foreground = Brushes.White
        };
        applyButton.Click += (_, _) => OnApplyClicked();

        actions.Children.Add(cancelButton);
        actions.Children.Add(applyButton);
        root.Children.Add(actions);

        Content = root;
        UpdateExecutableInputState();
    }

    private int? SelectedEngineVersion
    {
        get
        {
            if (_isManualGenericGame)
                return _sourceCombo.SelectedIndex == 0 ? 4 : 5;

            return _sourceCombo.SelectedIndex switch
            {
                1 => 4,
                2 => 5,
                _ => null
            };
        }
    }

    private void UpdateExecutableInputState()
    {
        var isGeneric = SelectedEngineVersion.HasValue;
        _executableTextBox.IsEnabled = isGeneric;
        _browseExeButton.IsEnabled = isGeneric;
        _browseFolderButton.IsEnabled = isGeneric;
    }

    private async Task BrowseExecutableAsync()
    {
        var files = await StorageProvider.OpenFilePickerAsync(new FilePickerOpenOptions
        {
            Title = "Select Game Executable",
            AllowMultiple = false,
            FileTypeFilter = new[]
            {
                new FilePickerFileType("Windows executable") { Patterns = new[] { "*.exe", "*.EXE" } }
            }
        });

        if (files.Count > 0)
        {
            var localPath = files[0].TryGetLocalPath();
            if (!string.IsNullOrWhiteSpace(localPath))
                _executableTextBox.Text = localPath;
        }
    }

    private async Task BrowseFolderAsync()
    {
        var folders = await StorageProvider.OpenFolderPickerAsync(new FolderPickerOpenOptions
        {
            Title = "Select Game Install Folder",
            AllowMultiple = false
        });

        if (folders.Count > 0)
        {
            var localPath = folders[0].TryGetLocalPath() ?? folders[0].Path.LocalPath;
            if (!string.IsNullOrWhiteSpace(localPath))
                _executableTextBox.Text = localPath;
        }
    }

    private void OnApplyClicked()
    {
        var engine = SelectedEngineVersion;
        var executable = _executableTextBox.Text?.Trim() ?? string.Empty;
        var deleteUe4ss = _keepUe4ssCheckBox.IsChecked != true;
        Close(new ModSourceDialogResult(engine, executable, deleteUe4ss));
    }
}
