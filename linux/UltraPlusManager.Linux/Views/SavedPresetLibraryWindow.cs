using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Linq;
using System.Threading.Tasks;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;
using UltraPlusModManager.Models;

namespace UltraPlusManager.Linux.Views;

public sealed record SavePresetDialogResult(string Name, string Description);

/// <summary>
/// Dialogs for saving a named preset with a description and browsing/restoring/deleting
/// saved presets from the durable preset library.
/// </summary>
public sealed class SavedPresetLibraryWindow : Window
{
    private readonly List<SavedGamePreset> _allPresets;
    private readonly ObservableCollection<SavedGamePreset> _filteredPresets = new();
    private readonly string _currentGameKey;
    private readonly CheckBox _currentGameOnlyCheckBox;
    private readonly ListBox _presetList;
    private readonly TextBlock _detailsTitle;
    private readonly TextBlock _detailsMeta;
    private readonly TextBlock _detailsDescription;
    private readonly Button _restoreButton;
    private readonly Button _deleteButton;
    private readonly Func<SavedGamePreset, Task<bool>> _onRestore;
    private readonly Func<SavedGamePreset, Task<bool>> _onDelete;

    public SavedPresetLibraryWindow(
        string currentGameKey,
        string currentGameDisplayName,
        IReadOnlyList<SavedGamePreset> presets,
        Func<SavedGamePreset, Task<bool>> onRestore,
        Func<SavedGamePreset, Task<bool>> onDelete)
    {
        _currentGameKey = currentGameKey;
        _allPresets = presets.ToList();
        _onRestore = onRestore;
        _onDelete = onDelete;

        Title = $"Saved Preset Library — {currentGameDisplayName}";
        Width = 680;
        Height = 460;
        MinWidth = 540;
        MinHeight = 360;
        WindowStartupLocation = WindowStartupLocation.CenterOwner;
        Background = new SolidColorBrush(Color.Parse("#1E1E1E"));

        _currentGameOnlyCheckBox = new CheckBox
        {
            Content = $"Show only presets for {currentGameDisplayName}",
            IsChecked = true,
            Foreground = Brushes.White
        };
        _currentGameOnlyCheckBox.IsCheckedChanged += (_, _) => ApplyFilter();

        _presetList = new ListBox
        {
            ItemsSource = _filteredPresets,
            Background = new SolidColorBrush(Color.Parse("#2D2D30")),
            MinHeight = 200,
            ItemTemplate = new Avalonia.Controls.Templates.FuncDataTemplate<SavedGamePreset>((preset, _) =>
            {
                var stack = new StackPanel { Margin = new Thickness(6, 4) };
                stack.Children.Add(new TextBlock
                {
                    Text = preset?.Name ?? string.Empty,
                    FontWeight = FontWeight.SemiBold,
                    Foreground = Brushes.White
                });
                stack.Children.Add(new TextBlock
                {
                    Text = preset != null ? $"{preset.GameDisplayName} · {preset.SettingCountDisplay}" : string.Empty,
                    FontSize = 11,
                    Opacity = 0.7,
                    Foreground = Brushes.White
                });
                return stack;
            })
        };
        _presetList.SelectionChanged += (_, _) => UpdateDetails();

        _detailsTitle = new TextBlock { FontSize = 16, FontWeight = FontWeight.Bold, Foreground = Brushes.White, TextWrapping = TextWrapping.Wrap };
        _detailsMeta = new TextBlock { FontSize = 12, Opacity = 0.75, Foreground = Brushes.White, TextWrapping = TextWrapping.Wrap };
        _detailsDescription = new TextBlock { Foreground = Brushes.White, TextWrapping = TextWrapping.Wrap };

        _restoreButton = new Button
        {
            Content = "Apply to Current Game",
            Background = new SolidColorBrush(Color.Parse("#8C55F4")),
            Foreground = Brushes.White,
            IsEnabled = false
        };
        _restoreButton.Click += async (_, _) => await RestoreSelectedAsync();

        _deleteButton = new Button
        {
            Content = "Delete",
            IsEnabled = false
        };
        _deleteButton.Click += async (_, _) => await DeleteSelectedAsync();

        var closeButton = new Button { Content = "Close" };
        closeButton.Click += (_, _) => Close();

        var detailsPanel = new Border
        {
            Background = new SolidColorBrush(Color.Parse("#2D2D30")),
            CornerRadius = new CornerRadius(6),
            Padding = new Thickness(14),
            Child = new StackPanel
            {
                Spacing = 8,
                Children =
                {
                    _detailsTitle,
                    _detailsMeta,
                    new ScrollViewer
                    {
                        MaxHeight = 200,
                        Content = _detailsDescription
                    }
                }
            }
        };

        var body = new Grid
        {
            ColumnDefinitions = new ColumnDefinitions("*,*"),
            ColumnSpacing = 12
        };
        Grid.SetColumn(_presetList, 0);
        Grid.SetColumn(detailsPanel, 1);
        body.Children.Add(_presetList);
        body.Children.Add(detailsPanel);

        var footer = new StackPanel
        {
            Orientation = Orientation.Horizontal,
            HorizontalAlignment = HorizontalAlignment.Right,
            Spacing = 8
        };
        footer.Children.Add(_deleteButton);
        footer.Children.Add(_restoreButton);
        footer.Children.Add(closeButton);

        var root = new Grid
        {
            Margin = new Thickness(20),
            RowDefinitions = new RowDefinitions("Auto,*,Auto"),
            RowSpacing = 12
        };
        Grid.SetRow(_currentGameOnlyCheckBox, 0);
        Grid.SetRow(body, 1);
        Grid.SetRow(footer, 2);
        root.Children.Add(_currentGameOnlyCheckBox);
        root.Children.Add(body);
        root.Children.Add(footer);

        Content = root;
        ApplyFilter();
    }

    private SavedGamePreset? SelectedPreset => _presetList.SelectedItem as SavedGamePreset;

    private void ApplyFilter()
    {
        var onlyCurrent = _currentGameOnlyCheckBox.IsChecked == true;
        var previous = SelectedPreset;
        _filteredPresets.Clear();
        foreach (var preset in _allPresets)
        {
            if (onlyCurrent && !string.Equals(preset.GameKey, _currentGameKey, StringComparison.OrdinalIgnoreCase))
                continue;
            _filteredPresets.Add(preset);
        }

        _presetList.SelectedItem = previous != null && _filteredPresets.Contains(previous)
            ? previous
            : _filteredPresets.FirstOrDefault();
        UpdateDetails();
    }

    private void UpdateDetails()
    {
        var selected = SelectedPreset;
        _restoreButton.IsEnabled = selected != null;
        _deleteButton.IsEnabled = selected != null;

        if (selected == null)
        {
            _detailsTitle.Text = "No saved presets";
            _detailsMeta.Text = "Use Save Preset to store snapshots outside the game folder.";
            _detailsDescription.Text = string.Empty;
            return;
        }

        _detailsTitle.Text = selected.Name;
        _detailsMeta.Text = $"{selected.GameDisplayName} · {selected.SettingCountDisplay} · {selected.UpdatedDisplay}";
        _detailsDescription.Text = selected.DescriptionDisplay;
    }

    private async Task RestoreSelectedAsync()
    {
        var selected = SelectedPreset;
        if (selected == null) return;
        if (await _onRestore(selected))
            Close();
    }

    private async Task DeleteSelectedAsync()
    {
        var selected = SelectedPreset;
        if (selected == null) return;
        if (await _onDelete(selected))
        {
            _allPresets.Remove(selected);
            ApplyFilter();
        }
    }

    public static Task<SavePresetDialogResult?> ShowSaveDialogAsync(Window owner, string gameDisplayName)
    {
        var dialog = new Window
        {
            Title = $"Save Preset — {gameDisplayName}",
            Width = 480,
            SizeToContent = SizeToContent.Height,
            CanResize = false,
            WindowStartupLocation = WindowStartupLocation.CenterOwner,
            Background = new SolidColorBrush(Color.Parse("#1E1E1E"))
        };

        var nameBox = new TextBox { Watermark = "Preset name (e.g., Balanced RT)" };
        var descriptionBox = new TextBox
        {
            Watermark = "Optional notes about this preset...",
            AcceptsReturn = true,
            TextWrapping = TextWrapping.Wrap,
            Height = 90
        };
        var errorText = new TextBlock
        {
            Foreground = new SolidColorBrush(Color.Parse("#FF6B6B")),
            IsVisible = false,
            TextWrapping = TextWrapping.Wrap
        };

        var saveButton = new Button
        {
            Content = "Save Preset",
            Background = new SolidColorBrush(Color.Parse("#8C55F4")),
            Foreground = Brushes.White
        };
        var cancelButton = new Button { Content = "Cancel" };

        saveButton.Click += (_, _) =>
        {
            var error = Services.GamePresetLibraryService.ValidatePresetName(nameBox.Text);
            if (error != null)
            {
                errorText.Text = error;
                errorText.IsVisible = true;
                return;
            }
            dialog.Close(new SavePresetDialogResult(nameBox.Text!.Trim(), descriptionBox.Text?.Trim() ?? string.Empty));
        };
        cancelButton.Click += (_, _) => dialog.Close(null);

        var buttons = new StackPanel
        {
            Orientation = Orientation.Horizontal,
            HorizontalAlignment = HorizontalAlignment.Right,
            Spacing = 8
        };
        buttons.Children.Add(cancelButton);
        buttons.Children.Add(saveButton);

        dialog.Content = new StackPanel
        {
            Margin = new Thickness(20),
            Spacing = 10,
            Children =
            {
                new TextBlock { Text = "Preset Name", FontWeight = FontWeight.SemiBold, Foreground = Brushes.White },
                nameBox,
                new TextBlock { Text = "Description (optional)", FontWeight = FontWeight.SemiBold, Foreground = Brushes.White },
                descriptionBox,
                errorText,
                new TextBlock
                {
                    Text = "Saved presets are stored in your Ultra+ Manager data folder and survive mod updates or uninstalls.",
                    Opacity = 0.7,
                    FontSize = 12,
                    TextWrapping = TextWrapping.Wrap,
                    Foreground = Brushes.White
                },
                buttons
            }
        };

        return dialog.ShowDialog<SavePresetDialogResult?>(owner);
    }
}
