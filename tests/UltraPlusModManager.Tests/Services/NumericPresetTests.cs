using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using Xunit;

namespace UltraPlusModManager.Tests.Services;

/// <summary>
/// Tests for numeric setting normalization and preset application.
/// Uses real config files from TestData/ and a minimal ConfigSetting stand-in
/// to avoid WinUI dependencies while testing the exact same logic.
/// </summary>
public class NumericPresetTests : IDisposable
{
    private readonly string _testDir;
    private readonly string _sourceDataDir;

    public NumericPresetTests()
    {
        _testDir = Path.Combine(Path.GetTempPath(), $"NumericPresetTests_{Guid.NewGuid()}");
        Directory.CreateDirectory(_testDir);
        _sourceDataDir = Path.Combine(AppContext.BaseDirectory, "TestData");
    }

    public void Dispose()
    {
        if (Directory.Exists(_testDir))
            Directory.Delete(_testDir, true);
    }

    #region NormalizeNumericString

    [Theory]
    [InlineData("2.0", 0.1, "2")]
    [InlineData("0.0", 0.1, "0")]
    [InlineData("0.10", 0.1, "0.1")]
    [InlineData("2.50", 0.05, "2.5")]
    [InlineData("30000.0", 5000.0, "30000")]
    [InlineData("0", 0.1, "0")]
    [InlineData("1", 0.1, "1")]
    [InlineData("3", 0.1, "3")]
    public void NormalizeNumericString_TrimsTrailingZeros(string input, double step, string expected)
    {
        Assert.Equal(expected, NormalizeNumericString(input, step));
    }

    [Theory]
    [InlineData("game", 0.1)]
    [InlineData("off", 0.1)]
    [InlineData("", 0.1)]
    public void NormalizeNumericString_PreservesNonNumericValues(string input, double step)
    {
        Assert.Equal(input, NormalizeNumericString(input, step));
    }

    #endregion

    #region Full preset flow with real files

    [Fact]
    public void ApplyPreset_WithRealFiles_AllSettingsApplied()
    {
        // Copy real test data into isolated temp dir
        CopyTestData(_testDir);

        // Rename preset to match the preset_{name}.ini convention
        var srcPreset = Path.Combine(_testDir, "uplus_defaults_preset.ini");
        var dstPreset = Path.Combine(_testDir, "preset_uplus_defaults.ini");
        File.Copy(srcPreset, dstPreset);

        // 1. Load parser-friendly settings (metadata)
        var parserPath = Path.Combine(_testDir, "parser_friendly_settings.ini");
        var parserSettings = LoadParserFriendlySettings(parserPath);

        // 2. Load current values from config
        var configPath = Path.Combine(_testDir, "UltraPlusConfig.ini");
        var currentValues = LoadCurrentValues(configPath);

        // 3. Build settings list (simulating LoadConfig)
        var settings = new List<TestSetting>();
        foreach (var ps in parserSettings)
        {
            // Set Type/Step BEFORE Value — this is the LoadConfig fix
            var setting = new TestSetting
            {
                Key = ps.Key,
                Type = ps.Type,
                Min = ps.Min,
                Max = ps.Max,
                Step = ps.Step,
                ValueType = ps.ValueType,
                DefaultValue = ps.DefaultValue,
                Options = ps.Options,
            };
            // Set value after type/step so normalization can work
            setting.Value = NormalizeSettingValue(
                currentValues.GetValueOrDefault(ps.Key, ps.DefaultValue ?? ""),
                setting.Type, setting.Step);
            settings.Add(setting);
        }

        // 4. Apply preset
        var presetValues = LoadCurrentValues(dstPreset);
        ApplyPreset(presetValues, settings);

        // 5. Verify ALL preset values were applied
        var expectedValues = new Dictionary<string, string>
        {
            ["Bloom"] = "0.2",
            ["ChromaticAberration"] = "off",
            ["CustomLocalExposure"] = "on",
            ["Denoiser"] = "none_temporalgihigh",
            ["HardwareLumen"] = "game",
            ["LightingAO"] = "lumen_less_noise",
            ["LightingMode"] = "standard",
            ["LightingNoiseQuality"] = "high",
            ["LightingQuality"] = "high",
            ["LightingResolution"] = "veryhigh",
            ["LightingUpdateSpeed"] = "default",
            ["LumenDiffuseColorBoost"] = "2",
            ["LumenTraceDistance"] = "game",
            ["RayTracingCullingRadius"] = "30000",
            ["ReduceInputLatency"] = "game",
            ["ReflectionBias"] = "0",
            ["ReflectionQuality"] = "game",
            ["ScreenSpaceGI"] = "game",
            ["ScreenSpaceReflections"] = "game",
            ["Sharpness"] = "0",
            ["SkylightIntensity"] = "game",
            ["SunMoonIndirectIntensity"] = "2.5",
        };

        foreach (var expected in expectedValues)
        {
            var setting = settings.FirstOrDefault(s => s.Key == expected.Key);
            Assert.NotNull(setting);
            Assert.True(setting.Value == expected.Value,
                $"{expected.Key}: expected '{expected.Value}' but got '{setting.Value}'");
        }
    }

    [Fact]
    public void ApplyPreset_NumericValues_ExistInGeneratedOptions()
    {
        // After applying preset, every numeric value must exist in the
        // generated options list (otherwise the ComboBox won't display it)
        CopyTestData(_testDir);

        var parserPath = Path.Combine(_testDir, "parser_friendly_settings.ini");
        var parserSettings = LoadParserFriendlySettings(parserPath);

        var presetPath = Path.Combine(_testDir, "uplus_defaults_preset.ini");
        var presetValues = LoadCurrentValues(presetPath);

        foreach (var ps in parserSettings.Where(p => p.Type == "numeric"))
        {
            if (!presetValues.TryGetValue(ps.Key, out var rawPresetValue))
                continue;

            var normalized = NormalizeNumericString(rawPresetValue, ps.Step);
            var options = GenerateNumericOptions(ps);

            Assert.True(options.Contains(normalized),
                $"{ps.Key}: normalized preset value '{normalized}' (raw: '{rawPresetValue}') " +
                $"not found in options [{string.Join(", ", options.Take(10))}...]");
        }
    }

    [Fact]
    public void LoadConfig_NumericValues_AreNormalized()
    {
        // Values loaded from config should be normalized so they match
        // the generated options list
        CopyTestData(_testDir);

        var parserPath = Path.Combine(_testDir, "parser_friendly_settings.ini");
        var parserSettings = LoadParserFriendlySettings(parserPath);

        var configPath = Path.Combine(_testDir, "UltraPlusConfig.default");
        var currentValues = LoadCurrentValues(configPath);

        foreach (var ps in parserSettings.Where(p => p.Type == "numeric"))
        {
            var rawValue = currentValues.GetValueOrDefault(ps.Key, ps.DefaultValue ?? "");
            var normalized = NormalizeSettingValue(rawValue, ps.Type, ps.Step);
            var options = GenerateNumericOptions(ps);

            Assert.True(options.Contains(normalized),
                $"{ps.Key}: loaded value '{normalized}' (raw: '{rawValue}') " +
                $"not found in options [{string.Join(", ", options.Take(10))}...]");
        }
    }

    #endregion

    #region Helpers — mirrors production logic

    private void CopyTestData(string destDir)
    {
        foreach (var file in Directory.GetFiles(_sourceDataDir))
        {
            File.Copy(file, Path.Combine(destDir, Path.GetFileName(file)), true);
        }
    }

    /// <summary>Exact copy of ConfigSetting.NormalizeNumericString</summary>
    private static string NormalizeNumericString(string value, double? step)
    {
        if (!double.TryParse(value, NumberStyles.Float, CultureInfo.InvariantCulture, out var numValue))
            return value;

        if (step.HasValue)
        {
            var decimalPlaces = Math.Max(0, -(int)Math.Floor(Math.Log10(step.Value))) + 1;
            var rounded = Math.Round(numValue, decimalPlaces);
            var str = rounded.ToString(CultureInfo.InvariantCulture);
            if (str.Contains(".")) str = str.TrimEnd('0').TrimEnd('.');
            return str;
        }
        else
        {
            var rounded = Math.Round(numValue, 6);
            var str = rounded.ToString(CultureInfo.InvariantCulture);
            if (str.Contains(".")) str = str.TrimEnd('0').TrimEnd('.');
            return str;
        }
    }

    private static string NormalizeSettingValue(string value, string type, double? step)
    {
        if (type == "numeric" && double.TryParse(value, NumberStyles.Float, CultureInfo.InvariantCulture, out _))
            return NormalizeNumericString(value, step);
        return value;
    }

    /// <summary>Mirrors NumericRangeConverter.Convert</summary>
    private static List<string> GenerateNumericOptions(TestSetting setting)
    {
        var values = new List<string>();

        if (setting.DefaultValue == "game")
            values.Add("game");

        if (!setting.Min.HasValue || !setting.Max.HasValue || !setting.Step.HasValue)
            return values;

        var steps = (int)Math.Round((setting.Max.Value - setting.Min.Value) / setting.Step.Value) + 1;

        for (int idx = 0; idx < steps; idx++)
        {
            var i = setting.Min.Value + (idx * setting.Step.Value);

            if (setting.ValueType == "int")
            {
                values.Add(((int)Math.Round(i)).ToString(CultureInfo.InvariantCulture));
            }
            else
            {
                var decimalPlaces = Math.Max(0, -(int)Math.Floor(Math.Log10(setting.Step.Value))) + 1;
                var rounded = Math.Round(i, decimalPlaces);
                var str = rounded.ToString(CultureInfo.InvariantCulture);
                if (str.Contains(".")) str = str.TrimEnd('0').TrimEnd('.');
                values.Add(str);
            }
        }

        return values;
    }

    /// <summary>Mirrors ConfigService.LoadCurrentValues</summary>
    private static Dictionary<string, string> LoadCurrentValues(string path)
    {
        var values = new Dictionary<string, string>();
        foreach (var line in File.ReadAllLines(path))
        {
            var trimmed = line.Trim();
            if (string.IsNullOrEmpty(trimmed) || trimmed.StartsWith(";")) continue;
            var match = Regex.Match(trimmed, @"^(\w+)=(.+)$");
            if (match.Success)
                values[match.Groups[1].Value] = match.Groups[2].Value;
        }
        return values;
    }

    /// <summary>Mirrors ConfigService.ApplyPreset with the normalization fix</summary>
    private static void ApplyPreset(Dictionary<string, string> presetValues, List<TestSetting> settings)
    {
        foreach (var kvp in presetValues)
        {
            var setting = settings.FirstOrDefault(s => s.Key == kvp.Key);
            if (setting == null) continue;

            var presetValue = kvp.Value;

            if (setting.Type == "numeric")
                presetValue = NormalizeNumericString(presetValue, setting.Step);

            if (setting.Options == null || setting.Options.Length == 0 || setting.Options.Contains(presetValue))
                setting.Value = presetValue;
        }
    }

    /// <summary>Mirrors ConfigService.LoadParserFriendlySettings</summary>
    private static List<TestSetting> LoadParserFriendlySettings(string parserPath)
    {
        var settings = new List<TestSetting>();
        if (!File.Exists(parserPath)) return settings;

        var lines = File.ReadAllLines(parserPath);
        var current = new TestSetting();

        foreach (var line in lines)
        {
            var trimmed = line.Trim();
            if (string.IsNullOrEmpty(trimmed))
            {
                if (!string.IsNullOrEmpty(current.Key))
                {
                    settings.Add(current);
                    current = new TestSetting();
                }
                continue;
            }

            var parts = trimmed.Split('=', 2);
            if (parts.Length != 2) continue;

            var keyParts = parts[0].Split('.');
            if (keyParts.Length != 2) continue;

            var settingKey = keyParts[0];
            var property = keyParts[1];
            var value = parts[1].Trim('"');

            if (current.Key != settingKey)
            {
                if (!string.IsNullOrEmpty(current.Key))
                    settings.Add(current);
                current = new TestSetting { Key = settingKey };
            }

            switch (property)
            {
                case "Type": current.Type = value; break;
                case "Default": current.DefaultValue = value; break;
                case "Values":
                case "UserSettings": current.Options = value.Split(','); break;
                case "ValueType": current.ValueType = value; break;
                case "Min":
                    if (double.TryParse(value, NumberStyles.Float, CultureInfo.InvariantCulture, out var min))
                        current.Min = min;
                    break;
                case "Max":
                    if (double.TryParse(value, NumberStyles.Float, CultureInfo.InvariantCulture, out var max))
                        current.Max = max;
                    break;
                case "Step":
                    if (double.TryParse(value, NumberStyles.Float, CultureInfo.InvariantCulture, out var step))
                        current.Step = step;
                    break;
            }
        }

        if (!string.IsNullOrEmpty(current.Key))
            settings.Add(current);

        return settings;
    }

    public class TestSetting
    {
        public string Key { get; set; } = "";
        public string Value { get; set; } = "";
        public string Type { get; set; } = "";
        public string[]? Options { get; set; }
        public string? DefaultValue { get; set; }
        public string? ValueType { get; set; }
        public double? Min { get; set; }
        public double? Max { get; set; }
        public double? Step { get; set; }
    }

    #endregion
}
