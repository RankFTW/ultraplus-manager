using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;

namespace UltraPlusModManager.Views
{
    /// <summary>
    /// Guides the user through applying up to two presets in order: the Ultra+ defaults baseline
    /// followed by an optional quality preset. Exposes the ordered selection via <see cref="GetSelectedPresets"/>.
    /// </summary>
    public sealed partial class ConfigurationWizardDialog : ContentDialog
    {
        private const string DefaultsPreset = "uplus_defaults";
        private const string NoQualityPresetTag = "";

        private readonly bool _hasDefaults;
        private readonly List<RadioButton> _qualityButtons = new();

        public ConfigurationWizardDialog(bool hasDefaults, IReadOnlyList<string> qualityPresets)
        {
            this.InitializeComponent();

            _hasDefaults = hasDefaults;

            if (!hasDefaults)
            {
                // No baseline available; hide the defaults step and uncheck so nothing is applied for it.
                ApplyDefaultsCheckBox.IsChecked = false;
                DefaultsSection.Visibility = Visibility.Collapsed;
            }

            BuildQualityOptions(qualityPresets ?? new List<string>());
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

            return result;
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
