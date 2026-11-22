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
        private uint _hotkeyModifiers;
        private uint _hotkeyKey;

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
            Closed += (_, _) => MainWindow.SuspendPresetHotkeys(false);
            HotkeyStatusText.Text = MainWindow.PresetHotkeyStatus ?? string.Empty;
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
            HotkeyBox.IsEnabled = hasSelection;
            SaveHotkeyButton.IsEnabled = false;
            ClearHotkeyButton.IsEnabled = hasSelection && SelectedPreset.HotkeyKey != 0;
            _hotkeyModifiers = SelectedPreset?.HotkeyModifiers ?? 0;
            _hotkeyKey = SelectedPreset?.HotkeyKey ?? 0;
            UpdateHotkeyText();
        }

        private void UpdateHotkeyText()
        {
            var parts = new List<string>();
            if ((_hotkeyModifiers & 2) != 0) parts.Add("Ctrl");
            if ((_hotkeyModifiers & 1) != 0) parts.Add("Alt");
            if ((_hotkeyModifiers & 4) != 0) parts.Add("Shift");
            if (_hotkeyKey != 0) parts.Add(((Windows.System.VirtualKey)_hotkeyKey).ToString());
            HotkeyBox.Text = string.Join("+", parts);
        }

        private void HotkeyBox_PreviewKeyDown(object sender, Microsoft.UI.Xaml.Input.KeyRoutedEventArgs e)
        {
            if (e.Key == Windows.System.VirtualKey.Tab) return;
            e.Handled = true;
            var key = (uint)e.Key;
            if (key == 0x10 || key == 0x11 || key == 0x12) return;
            _hotkeyModifiers = 0;
            bool IsDown(Windows.System.VirtualKey modifier) =>
                (Microsoft.UI.Input.InputKeyboardSource.GetKeyStateForCurrentThread(modifier) &
                 Windows.UI.Core.CoreVirtualKeyStates.Down) != 0;
            if (IsDown(Windows.System.VirtualKey.Control)) _hotkeyModifiers |= 2;
            if (IsDown(Windows.System.VirtualKey.Menu)) _hotkeyModifiers |= 1;
            if (IsDown(Windows.System.VirtualKey.Shift)) _hotkeyModifiers |= 4;
            _hotkeyKey = key;
            UpdateHotkeyText();
            SaveHotkeyButton.IsEnabled = SelectedPreset != null;
        }

        private void SaveHotkey_Click(object sender, Microsoft.UI.Xaml.RoutedEventArgs e) => SaveHotkey(_hotkeyModifiers, _hotkeyKey);
        private void ClearHotkey_Click(object sender, Microsoft.UI.Xaml.RoutedEventArgs e) => SaveHotkey(0, 0);

        private void SaveHotkey(uint modifiers, uint key)
        {
            if (SelectedPreset == null) return;
            var error = MainWindow.AssignPresetHotkey(SelectedPreset, modifiers, key);
            HotkeyStatusText.Text = error ?? (key == 0 ? "Shortcut cleared." : "Shortcut saved. Active only while this preset's game is in the foreground.");
            if (error != null) return;
            _hotkeyModifiers = SelectedPreset.HotkeyModifiers;
            _hotkeyKey = SelectedPreset.HotkeyKey;
            UpdateHotkeyText();
            SaveHotkeyButton.IsEnabled = false;
            ClearHotkeyButton.IsEnabled = key != 0;
        }

        private void OnOpened(ContentDialog sender, ContentDialogOpenedEventArgs args)
        {
            MainWindow.SuspendPresetHotkeys(true);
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