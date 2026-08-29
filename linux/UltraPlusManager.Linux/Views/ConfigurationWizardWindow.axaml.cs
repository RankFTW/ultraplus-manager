using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using Avalonia.Controls;
using Avalonia.Interactivity;
using UltraPlusManager.Linux.Models;
using UltraPlusManager.Linux.Services;

namespace UltraPlusManager.Linux.Views;

/// <summary>
/// Guides the user through configuration in tabs: choosing presets (defaults + optional
/// quality), and optionally tweaking System/U+ Custom/Postprocessing settings. Ported from
/// the Windows app's ConfigurationWizardDialog (a WinUI ContentDialog) as an Avalonia Window
/// shown via ShowDialog, following this app's existing PresetShareWindow pattern.
/// Preset selection is exposed via <see cref="GetSelectedPresets"/>; the individual settings
/// the user changed are exposed via <see cref="GetChangedSettings"/>. Both are applied by the
/// view model with presets first, so overrides take precedence.
/// </summary>
public partial class ConfigurationWizardWindow : Window
{
    private const string NoQualityPresetTag = "";

    private bool _hasDefaults;
    private readonly List<RadioButton> _qualityButtons = new();
    private readonly List<CheckBox> _otherPresetCheckBoxes = new();

    private List<ConfigSetting> _systemSettings = new();
    private List<ConfigSetting> _customSettings = new();
    private List<ConfigSetting> _postProcessingSettings = new();
    private readonly Dictionary<string, string> _originalValues = new();

    public ConfigurationWizardWindow()
    {
        InitializeComponent();
    }

    /// <summary>
    /// Populates the wizard. Must be called once before showing the window.
    /// </summary>
    public void Configure(
        bool hasDefaults,
        bool canReset,
        IReadOnlyList<string> qualityPresets,
        IReadOnlyList<string> otherPresets,
        bool hasHdrSetting,
        bool hasDenoiserSetting,
        FaqEntry? denoiserFaq,
        IReadOnlyList<ConfigSetting> systemSettings,
        IReadOnlyList<ConfigSetting> customSettings,
        IReadOnlyList<ConfigSetting> postProcessingSettings)
    {
        _hasDefaults = hasDefaults;
        _systemSettings = systemSettings.ToList();
        _customSettings = customSettings.ToList();
        _postProcessingSettings = postProcessingSettings.ToList();

        if (!canReset)
        {
            ResetSettingsCheckBox.IsChecked = false;
            ResetSection.IsVisible = false;
        }

        if (!hasDefaults)
        {
            ApplyDefaultsCheckBox.IsChecked = false;
            DefaultsSection.IsVisible = false;
        }

        BuildSystemTab(hasHdrSetting, hasDenoiserSetting, denoiserFaq);
        BuildQualityOptions(qualityPresets);
        BuildSettingsTab(CustomTab, CustomSettingsItems, _customSettings);
        BuildSettingsTab(PostProcessingTab, PostProcessingSettingsItems, _postProcessingSettings);
        BuildOtherPresetOptions(otherPresets);

        UpdateNavButtons();
    }

    /// <summary>
    /// Shows the System tab's conditional guidance and wires up its editable settings.
    /// </summary>
    private void BuildSystemTab(bool hasHdrSetting, bool hasDenoiserSetting, FaqEntry? denoiserFaq)
    {
        if (hasHdrSetting)
            HdrOptionRecommendation.IsVisible = true;

        if (hasDenoiserSetting && denoiserFaq != null)
        {
            DenoiserQuestion.Text = denoiserFaq.Question;
            DenoiserAnswer.Text = denoiserFaq.Answer;
            DenoiserSection.IsVisible = true;
        }

        if (_systemSettings.Count == 0)
        {
            SystemSettingsSection.IsVisible = false;
            return;
        }

        foreach (var setting in _systemSettings)
            _originalValues[setting.Key] = setting.Value;

        SystemSettingsItems.ItemsSource = _systemSettings;
    }

    private void WizardTabs_SelectionChanged(object? sender, SelectionChangedEventArgs e) => UpdateNavButtons();

    private void PrevTab_Click(object? sender, RoutedEventArgs e)
    {
        if (WizardTabs.SelectedIndex > 0)
            WizardTabs.SelectedIndex--;
    }

    private void NextTab_Click(object? sender, RoutedEventArgs e)
    {
        if (WizardTabs.SelectedIndex < WizardTabs.Items.Count - 1)
            WizardTabs.SelectedIndex++;
    }

    /// <summary>
    /// Enables the prev/next buttons only when there is a tab to move to in that direction.
    /// WizardTabs fires SelectionChanged as soon as it initializes its default selection,
    /// which happens during InitializeComponent - before PrevTabButton/NextTabButton (declared
    /// later in the XAML) have been assigned by the generated code, so this can run with both
    /// still null.
    /// </summary>
    private void UpdateNavButtons()
    {
        if (PrevTabButton == null || NextTabButton == null) return;

        var index = WizardTabs.SelectedIndex;
        var lastIndex = WizardTabs.Items.Count - 1;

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

        if (qualityPresets.Count == 0)
            QualitySection.IsVisible = false;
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
            OtherPresetsSection.IsVisible = false;
            return;
        }

        foreach (var preset in otherPresets)
        {
            var checkBox = new CheckBox { Content = FormatPresetName(preset), Tag = preset };
            _otherPresetCheckBoxes.Add(checkBox);
            OtherPresetOptions.Children.Add(checkBox);
        }
    }

    /// <summary>
    /// Wires a category's staged settings into its tab, snapshots their original values for
    /// change detection, and removes the tab entirely when the game has no settings in it.
    /// </summary>
    private void BuildSettingsTab(TabItem tab, ItemsControl itemsControl, List<ConfigSetting> settings)
    {
        if (settings.Count == 0)
        {
            WizardTabs.Items.Remove(tab);
            return;
        }

        foreach (var setting in settings)
            _originalValues[setting.Key] = setting.Value;

        itemsControl.ItemsSource = settings;
    }

    private void OnCancelClick(object? sender, RoutedEventArgs e) => Close(false);

    private void OnApplyClick(object? sender, RoutedEventArgs e) => Close(true);

    /// <summary>Whether the user asked to reset all settings to defaults before applying anything else.</summary>
    public bool GetResetRequested() => ResetSettingsCheckBox.IsChecked == true;

    /// <summary>
    /// Returns the presets to apply, in order: defaults first (when selected and available),
    /// then the chosen quality preset (when one other than "None" is selected), then any
    /// selected additional presets.
    /// </summary>
    public List<string> GetSelectedPresets()
    {
        var result = new List<string>();

        if (_hasDefaults && ApplyDefaultsCheckBox.IsChecked == true)
            result.Add(PresetNameAlias.RecommendedDisplayName);

        var selectedQuality = _qualityButtons.FirstOrDefault(b => b.IsChecked == true)?.Tag as string;
        if (!string.IsNullOrEmpty(selectedQuality))
            result.Add(selectedQuality);

        result.AddRange(_otherPresetCheckBoxes
            .Where(checkBox => checkBox.IsChecked == true)
            .Select(checkBox => checkBox.Tag as string)
            .Where(preset => !string.IsNullOrEmpty(preset))!);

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
        return result;
    }

    private void CollectChanges(List<ConfigSetting> settings, Dictionary<string, string> result)
    {
        foreach (var setting in settings)
        {
            if (!_originalValues.TryGetValue(setting.Key, out var original))
                continue;

            if (original == setting.Value)
                continue;

            if (string.IsNullOrWhiteSpace(setting.Value))
                continue;

            result[setting.Key] = setting.Value;
        }
    }

    /// <summary>Converts a preset key like "veryhigh_raytracing" into a readable label like "Very High (Ray Tracing)".</summary>
    private static string FormatPresetName(string preset)
    {
        var isRaytracing = preset.EndsWith("_raytracing", StringComparison.OrdinalIgnoreCase);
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
