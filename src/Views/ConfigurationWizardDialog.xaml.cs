using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using UltraPlusModManager.Models;
using UltraPlusModManager.Services;

namespace UltraPlusModManager.Views
{
    /// <summary>
    /// Guides the user through configuration in tabs: choosing presets (defaults + optional quality),
    /// and optionally tweaking U+ Custom and Postprocessing settings. Preset selection is exposed via
    /// <see cref="GetSelectedPresets"/>; the individual settings the user changed are exposed via
    /// <see cref="GetChangedSettings"/>. Both are applied by the view model with presets first.
    /// </summary>
    public sealed partial class ConfigurationWizardDialog : ContentDialog
    {
        private const string DefaultsPreset = PresetNameAlias.RecommendedDisplayName;
        private const string NoQualityPresetTag = "";

        // Target content size and the space to leave for the dialog's title and command buttons so it
        // always fits within the window, even on small or heavily-scaled displays.
        private const double TargetContentWidth = 820;
        private const double TargetContentHeight = 820;
        private const double VerticalChrome = 220;
        private const double HorizontalChrome = 80;
        private const double MinContentWidth = 360;
        private const double MinContentHeight = 320;

        private readonly bool _hasDefaults;
        private readonly List<RadioButton> _qualityButtons = new();
        private readonly List<CheckBox> _otherPresetCheckBoxes = new();

        private readonly List<ConfigSetting> _customSettings;
        private readonly List<ConfigSetting> _postProcessingSettings;
        private readonly List<ConfigSetting> _systemSettings;
        private readonly List<ConfigSetting> _primarySettings = new();
        private readonly Dictionary<string, string> _originalValues = new();

        public ConfigurationWizardDialog(
            bool hasDefaults,
            bool canReset,
            IReadOnlyList<string> qualityPresets,
            IReadOnlyList<string> otherPresets,
            bool hasHdrSetting,
            bool hasDenoiserSetting,
            FaqEntry denoiserFaq,
            IReadOnlyList<ConfigSetting> systemSettings,
            IReadOnlyList<ConfigSetting> customSettings,
            IReadOnlyList<ConfigSetting> postProcessingSettings)
        {
            this.InitializeComponent();

            _hasDefaults = hasDefaults;
            _systemSettings = (systemSettings ?? new List<ConfigSetting>()).ToList();
            _customSettings = (customSettings ?? new List<ConfigSetting>()).ToList();
            _postProcessingSettings = (postProcessingSettings ?? new List<ConfigSetting>()).ToList();

            if (!canReset)
            {
                // No saved defaults to restore; hide the reset step.
                ResetSettingsCheckBox.IsChecked = false;
                ResetSection.Visibility = Visibility.Collapsed;
            }

            if (!hasDefaults)
            {
                // No baseline available; hide the defaults step and uncheck so nothing is applied for it.
                ApplyDefaultsCheckBox.IsChecked = false;
                DefaultsSection.Visibility = Visibility.Collapsed;
            }

            BuildSystemTab(hasHdrSetting, hasDenoiserSetting, denoiserFaq);
            BuildQualityOptions(qualityPresets ?? new List<string>());
            BuildSettingsTab(CustomTab, CustomSettingsItems, _customSettings);
            BuildSettingsTab(PostProcessingTab, PostProcessingSettingsItems, _postProcessingSettings);
            BuildOtherPresetOptions(otherPresets ?? new List<string>());

            UpdateNavButtons();

            // Clamp the content to the window once it's known so buttons can never fall off-screen.
            this.Opened += OnOpened;
        }

        /// <summary>
        /// Shows the System tab's conditional guidance: an extra HDR recommendation when the game has an
        /// HDR option, and the denoiser FAQ entry when the game exposes a Denoiser option. Also wires up
        /// the editable System category settings (the System tab itself always stays visible for the
        /// HDR guidance, so the settings list is just hidden when the game has none).
        /// </summary>
        private void BuildSystemTab(bool hasHdrSetting, bool hasDenoiserSetting, FaqEntry denoiserFaq)
        {
            if (hasHdrSetting)
                HdrOptionRecommendation.Visibility = Visibility.Visible;

            if (hasDenoiserSetting && denoiserFaq != null)
            {
                DenoiserQuestion.Text = denoiserFaq.Question;
                DenoiserAnswer.Text = denoiserFaq.Answer;
                DenoiserSection.Visibility = Visibility.Visible;
            }

            if (_systemSettings.Count == 0)
            {
                SystemSettingsSection.Visibility = Visibility.Collapsed;
                return;
            }

            foreach (var setting in _systemSettings)
                _originalValues[setting.Key] = setting.Value;

            SystemSettingsItems.ItemsSource = _systemSettings;
        }

        /// <summary>
        /// Adds the staged Upscaler editor to the primary page before the dialog is shown.
        /// </summary>
        public void ConfigureUpscalerSetting(ConfigSetting setting)
        {
            _primarySettings.Clear();
            UpscalerSection.Visibility = setting == null ? Visibility.Collapsed : Visibility.Visible;
            UpscalerEditor.DataContext = setting;
            if (setting == null) return;

            _primarySettings.Add(setting);
            _originalValues[setting.Key] = setting.Value;
        }

        private void OnOpened(ContentDialog sender, ContentDialogOpenedEventArgs args)
        {
            var available = this.XamlRoot?.Size;
            if (available == null) return;

            var maxHeight = available.Value.Height - VerticalChrome;
            var maxWidth = available.Value.Width - HorizontalChrome;

            ContentRoot.Height = System.Math.Max(MinContentHeight, System.Math.Min(TargetContentHeight, maxHeight));
            ContentRoot.Width = System.Math.Max(MinContentWidth, System.Math.Min(TargetContentWidth, maxWidth));
        }

        private void WizardTabs_SelectionChanged(object sender, SelectionChangedEventArgs e)
        {
            UpdateNavButtons();
        }

        private void PrevTab_Click(object sender, RoutedEventArgs e)
        {
            if (WizardTabs.SelectedIndex > 0)
                WizardTabs.SelectedIndex--;
        }

        private void NextTab_Click(object sender, RoutedEventArgs e)
        {
            if (WizardTabs.SelectedIndex < WizardTabs.TabItems.Count - 1)
                WizardTabs.SelectedIndex++;
        }

        /// <summary>
        /// Enables the prev/next arrows only when there is a page to move to in that direction, so the
        /// arrows themselves signal that more tabs exist.
        /// </summary>
        private void UpdateNavButtons()
        {
            var index = WizardTabs.SelectedIndex;
            var lastIndex = WizardTabs.TabItems.Count - 1;

            PrevTabButton.IsEnabled = index > 0;
            NextTabButton.IsEnabled = index < lastIndex;
        }

        private void BuildQualityOptions(IReadOnlyList<string> qualityPresets)
        {
            // "None" lets the user apply only the baseline defaults.
            var noneButton = CreateQualityRadio("None", NoQualityPresetTag, isChecked: true);
            QualityPresetOptions.Children.Add(noneButton);

            foreach (var preset in qualityPresets)
            {
                var button = CreateQualityRadio(FormatPresetName(preset), preset, isChecked: false);
                QualityPresetOptions.Children.Add(button);
            }

            // If no quality presets exist for this game, hide the whole step.
            if (qualityPresets.Count == 0)
                QualitySection.Visibility = Visibility.Collapsed;
        }

        private RadioButton CreateQualityRadio(string label, string presetTag, bool isChecked)
        {
            var radio = new RadioButton
            {
                Content = label,
                Tag = presetTag,
                GroupName = "QualityPreset",
                IsChecked = isChecked
            };
            _qualityButtons.Add(radio);
            return radio;
        }

        private void BuildOtherPresetOptions(IReadOnlyList<string> otherPresets)
        {
            if (otherPresets.Count == 0)
            {
                OtherPresetsSection.Visibility = Visibility.Collapsed;
                return;
            }

            foreach (var preset in otherPresets)
            {
                var checkBox = new CheckBox
                {
                    Content = FormatPresetName(preset),
                    Tag = preset
                };
                _otherPresetCheckBoxes.Add(checkBox);
                OtherPresetOptions.Children.Add(checkBox);
            }
        }

        /// <summary>
        /// Wires a category's staged settings into its tab, snapshots their original values for change
        /// detection, and removes the tab entirely when the game has no settings in that category.
        /// </summary>
        private void BuildSettingsTab(TabViewItem tab, ItemsControl itemsControl, List<ConfigSetting> settings)
        {
            if (settings.Count == 0)
            {
                WizardTabs.TabItems.Remove(tab);
                return;
            }

            foreach (var setting in settings)
                _originalValues[setting.Key] = setting.Value;

            itemsControl.ItemsSource = settings;
        }

        /// <summary>
        /// Whether the user asked to reset all settings to defaults before applying anything else.
        /// </summary>
        public bool GetResetRequested() => ResetSettingsCheckBox.IsChecked == true;

        /// <summary>
        /// Returns the presets to apply, in order: defaults first (when selected and available),
        /// then the chosen quality preset (when one other than "None" is selected).
        /// </summary>
        public List<string> GetSelectedPresets()
        {
            var result = new List<string>();

            if (_hasDefaults && ApplyDefaultsCheckBox.IsChecked == true)
                result.Add(DefaultsPreset);

            var selectedQuality = _qualityButtons.FirstOrDefault(b => b.IsChecked == true)?.Tag as string;
            if (!string.IsNullOrEmpty(selectedQuality))
                result.Add(selectedQuality);

            result.AddRange(_otherPresetCheckBoxes
                .Where(checkBox => checkBox.IsChecked == true)
                .Select(checkBox => checkBox.Tag as string)
                .Where(preset => !string.IsNullOrEmpty(preset)));

            return result;
        }

        /// <summary>
        /// Returns the settings the user actually changed across the tabs, as key/value pairs.
        /// These are applied after the presets so they take precedence.
        /// </summary>
        public Dictionary<string, string> GetChangedSettings()
        {
            var result = new Dictionary<string, string>();
            CollectChanges(_systemSettings, result);
            CollectChanges(_customSettings, result);
            CollectChanges(_postProcessingSettings, result);
            CollectChanges(_primarySettings, result);
            return result;
        }

        private void CollectChanges(List<ConfigSetting> settings, Dictionary<string, string> result)
        {
            foreach (var setting in settings)
            {
                // Only settings the user actually changed become overrides: compare the current value
                // against the value shown when the wizard opened. Untouched settings keep matching their
                // original and are skipped, so they never override the applied preset.
                if (!_originalValues.TryGetValue(setting.Key, out var original))
                    continue;

                if (original == setting.Value)
                    continue;

                // Defensive: never push an empty value as an override.
                if (string.IsNullOrWhiteSpace(setting.Value))
                    continue;

                result[setting.Key] = setting.Value;
            }
        }

        /// <summary>
        /// Converts a preset key like "veryhigh_raytracing" into a readable label like "Very High (Ray Tracing)".
        /// </summary>
        private static string FormatPresetName(string preset)
        {
            var isRaytracing = preset.EndsWith("_raytracing", System.StringComparison.OrdinalIgnoreCase);
            var baseName = isRaytracing ? preset[..^"_raytracing".Length] : preset;

            var label = baseName.ToLowerInvariant() switch
            {
                "low" => "Low",
                "medium" => "Medium",
                "high" => "High",
                "veryhigh" => "Very High",
                "epic" => "Epic",
                _ => CultureInfo.CurrentCulture.TextInfo.ToTitleCase(baseName.Replace('_', ' '))
            };

            return isRaytracing ? $"{label} (Ray Tracing)" : label;
        }
    }
}
