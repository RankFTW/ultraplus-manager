using System;
using System.Collections.Generic;
using System.Linq;
using Microsoft.UI.Xaml.Controls;
using UltraPlusModManager.Models;

namespace UltraPlusModManager.Views
{
    /// <summary>
    /// Browses durable presets for one game and returns the user's requested action through the
    /// normal ContentDialog result and <see cref="SelectedPreset"/>.
    /// </summary>
    public sealed partial class SavedPresetLibraryDialog : ContentDialog
    {
        private const double TargetContentWidth = 680;
        private const double TargetContentHeight = 480;
        private const double HorizontalChrome = 80;
        private const double VerticalChrome = 220;

        private readonly string _currentGameKey;
        private readonly string _currentGameDisplayName;
        private readonly List<SavedGamePreset> _presets;

        public SavedGamePreset SelectedPreset => PresetList.SelectedItem as SavedGamePreset;
        public string SelectedSourceGameKey =>
            (SourceGameComboBox.SelectedItem as SavedPresetGameOption)?.GameKey;

        public SavedPresetLibraryDialog(
            string currentGameKey,
            string gameDisplayName,
            IReadOnlyList<SavedGamePreset> presets,
            string preferredSourceGameKey = null)
        {
            InitializeComponent();

            _currentGameKey = currentGameKey ?? string.Empty;
            _currentGameDisplayName = string.IsNullOrWhiteSpace(gameDisplayName)
                ? _currentGameKey
                : gameDisplayName;
            _presets = presets?.ToList() ?? new List<SavedGamePreset>();

            var gameOptions = _presets
                .GroupBy(preset => preset.GameKey, StringComparer.OrdinalIgnoreCase)
                .Select(group => new SavedPresetGameOption
                {
                    GameKey = group.Key,
                    DisplayName = group.Select(preset => preset.GameDisplayName)
                        .FirstOrDefault(name => !string.IsNullOrWhiteSpace(name)) ?? group.Key
                })
                .ToList();

            if (!gameOptions.Any(option =>
                    string.Equals(option.GameKey, _currentGameKey, StringComparison.OrdinalIgnoreCase)))
            {
                gameOptions.Add(new SavedPresetGameOption
                {
                    GameKey = _currentGameKey,
                    DisplayName = _currentGameDisplayName
                });
            }

            gameOptions = gameOptions
                .OrderByDescending(option =>
                    string.Equals(option.GameKey, _currentGameKey, StringComparison.OrdinalIgnoreCase))
                .ThenBy(option => option.DisplayName, StringComparer.CurrentCultureIgnoreCase)
                .ToList();

            SourceGameComboBox.ItemsSource = gameOptions;
            SourceGameComboBox.SelectedItem = gameOptions.FirstOrDefault(option =>
                string.Equals(
                    option.GameKey,
                    preferredSourceGameKey ?? _currentGameKey,
                    StringComparison.OrdinalIgnoreCase)) ?? gameOptions.FirstOrDefault();

            IsPrimaryButtonEnabled = false;
            IsSecondaryButtonEnabled = false;
            Opened += OnOpened;
        }

        private void SourceGameComboBox_SelectionChanged(object sender, SelectionChangedEventArgs e)
        {
            var sourceGameKey = SelectedSourceGameKey;
            var sourceGameName = (SourceGameComboBox.SelectedItem as SavedPresetGameOption)?.DisplayName
                ?? sourceGameKey;
            var isCrossGame = !string.Equals(
                sourceGameKey,
                _currentGameKey,
                StringComparison.OrdinalIgnoreCase);

            var items = _presets
                .Where(preset => string.Equals(
                    preset.GameKey,
                    sourceGameKey,
                    StringComparison.OrdinalIgnoreCase))
                .OrderBy(preset => preset.Name, StringComparer.CurrentCultureIgnoreCase)
                .ToList();

            PresetList.ItemsSource = items;
            PresetList.SelectedItem = null;
            PrimaryButtonText = isCrossGame ? "Import" : "Restore";
            CrossGameInfoBar.IsOpen = isCrossGame;
            SummaryText.Text = items.Count == 0
                ? $"No saved presets exist for {_currentGameDisplayName}. Select another game to import compatible settings from."
                : isCrossGame
                    ? $"Choose a preset from {sourceGameName} to import into {_currentGameDisplayName}."
                    : $"These presets for {_currentGameDisplayName} remain available after the game or mod is removed.";

            IsPrimaryButtonEnabled = false;
            IsSecondaryButtonEnabled = false;
        }

        private void PresetList_SelectionChanged(object sender, SelectionChangedEventArgs e)
        {
            var hasSelection = SelectedPreset != null;
            IsPrimaryButtonEnabled = hasSelection;
            IsSecondaryButtonEnabled = hasSelection;
        }

        private void OnOpened(ContentDialog sender, ContentDialogOpenedEventArgs args)
        {
            var available = XamlRoot?.Size;
            if (available == null) return;

            ContentRoot.Width = Math.Max(320, Math.Min(TargetContentWidth, available.Value.Width - HorizontalChrome));
            ContentRoot.Height = Math.Max(260, Math.Min(TargetContentHeight, available.Value.Height - VerticalChrome));
        }
    }

    public sealed class SavedPresetGameOption
    {
        public string GameKey { get; set; } = string.Empty;
        public string DisplayName { get; set; } = string.Empty;
    }
}