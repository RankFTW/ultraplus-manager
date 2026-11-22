using FsCheck;
using FsCheck.Xunit;
using UltraPlusManager.Linux.Models;
using UltraPlusManager.Linux.Services;
using Xunit;

namespace UltraPlusManager.Linux.Tests.Properties;

/// <summary>
/// Property-based tests for ConfigService.
/// Feature: avalonia-linux-port
/// </summary>
public class ConfigServiceTests
{
    private readonly ConfigService _configService;

    public ConfigServiceTests()
    {
        _configService = new ConfigService(new PathService());
    }

    /// <summary>
    /// Property 10: Setting Value Mutation
    /// For any valid setting key and value, UpdateSettingValue should:
    /// - Return true and update the value if the key exists
    /// - Return false if the key doesn't exist
    /// - Respect option constraints when present
    /// Validates: Requirements 4.6
    /// </summary>
    [Property(MaxTest = 100)]
    public bool UpdateSettingValue_ExistingKey_UpdatesValue(NonEmptyString key, NonEmptyString newValue)
    {
        // Filter to valid key format
        var validKey = new string(key.Get.Where(c => char.IsLetterOrDigit(c) || c == '_').ToArray());
        if (string.IsNullOrEmpty(validKey)) return true;

        // Filter value to non-control characters
        var validValue = new string(newValue.Get.Where(c => !char.IsControl(c)).ToArray()).Trim();
        if (string.IsNullOrEmpty(validValue)) return true;

        var settings = new List<ConfigSetting>
        {
            new ConfigSetting { Key = validKey, Value = "original" }
        };

        var result = _configService.UpdateSettingValue(settings, validKey, validValue);

        return result && settings[0].Value == validValue;
    }

    /// <summary>
    /// Property: UpdateSettingValue returns false for non-existent keys.
    /// </summary>
    [Property(MaxTest = 50)]
    public bool UpdateSettingValue_NonExistentKey_ReturnsFalse(NonEmptyString key)
    {
        var validKey = new string(key.Get.Where(c => char.IsLetterOrDigit(c) || c == '_').ToArray());
        if (string.IsNullOrEmpty(validKey)) return true;

        var settings = new List<ConfigSetting>
        {
            new ConfigSetting { Key = "DifferentKey", Value = "value" }
        };

        var result = _configService.UpdateSettingValue(settings, validKey, "newValue");

        // Should return false unless the key happens to be "DifferentKey"
        return validKey == "DifferentKey" || !result;
    }

    /// <summary>
    /// UpdateSettingValue respects option constraints.
    /// </summary>
    [Fact]
    public void UpdateSettingValue_WithOptions_RejectsInvalidValue()
    {
        var settings = new List<ConfigSetting>
        {
            new ConfigSetting 
            { 
                Key = "Quality", 
                Value = "Medium",
                Options = new[] { "Low", "Medium", "High" }
            }
        };

        var result = _configService.UpdateSettingValue(settings, "Quality", "Invalid");

        Assert.False(result);
        Assert.Equal("Medium", settings[0].Value); // Value unchanged
    }

    /// <summary>
    /// UpdateSettingValue accepts valid option value.
    /// </summary>
    [Fact]
    public void UpdateSettingValue_WithOptions_AcceptsValidValue()
    {
        var settings = new List<ConfigSetting>
        {
            new ConfigSetting 
            { 
                Key = "Quality", 
                Value = "Medium",
                Options = new[] { "Low", "Medium", "High" }
            }
        };

        var result = _configService.UpdateSettingValue(settings, "Quality", "High");

        Assert.True(result);
        Assert.Equal("High", settings[0].Value);
    }

    /// <summary>
    /// UpdateSettingValue respects numeric range constraints.
    /// </summary>
    [Fact]
    public void UpdateSettingValue_WithRange_RejectsOutOfRangeValue()
    {
        var settings = new List<ConfigSetting>
        {
            new ConfigSetting 
            { 
                Key = "RenderScale", 
                Value = "1.0",
                Min = 0.5,
                Max = 2.0
            }
        };

        var result = _configService.UpdateSettingValue(settings, "RenderScale", "3.0");

        Assert.False(result);
        Assert.Equal("1.0", settings[0].Value); // Value unchanged
    }

    /// <summary>
    /// UpdateSettingValue accepts value within numeric range.
    /// </summary>
    [Fact]
    public void UpdateSettingValue_WithRange_AcceptsInRangeValue()
    {
        var settings = new List<ConfigSetting>
        {
            new ConfigSetting 
            { 
                Key = "RenderScale", 
                Value = "1.0",
                Min = 0.5,
                Max = 2.0
            }
        };

        var result = _configService.UpdateSettingValue(settings, "RenderScale", "1.5");

        Assert.True(result);
        Assert.Equal("1.5", settings[0].Value);
    }

    /// <summary>
    /// LoadConfig returns empty list for non-existent file.
    /// </summary>
    [Fact]
    public void LoadConfig_NonExistentFile_ReturnsEmptyList()
    {
        var settings = _configService.LoadConfig("/nonexistent/path/config.ini");

        Assert.Empty(settings);
    }

    /// <summary>
    /// LoadConfig returns empty list for null path.
    /// </summary>
    [Fact]
    public void LoadConfig_NullPath_ReturnsEmptyList()
    {
        var settings = _configService.LoadConfig(null!);

        Assert.Empty(settings);
    }

    /// <summary>
    /// GetConfigPath returns null for null game.
    /// </summary>
    [Fact]
    public void GetConfigPath_NullGame_ReturnsNull()
    {
        var path = _configService.GetConfigPath(null!);

        Assert.Null(path);
    }

    /// <summary>
    /// GetConfigPath returns null for game with no path.
    /// </summary>
    [Fact]
    public void GetConfigPath_GameWithNoPath_ReturnsNull()
    {
        var game = new Game { Name = "TestGame", Path = null! };

        var path = _configService.GetConfigPath(game);

        Assert.Null(path);
    }
}


/// <summary>
/// Property 9: UI Control Type Selection
/// Settings with Options array should use "dropdown" control type.
/// Settings with Min/Max should use "numeric" control type.
/// Other settings should use "text" control type.
/// Validates: Requirements 4.4, 4.5
/// </summary>
public class ControlTypeSelectionTests
{
    [Fact]
    public void ControlType_WithOptions_ReturnsDropdown()
    {
        var setting = new ConfigSetting
        {
            Key = "Quality",
            Value = "High",
            Options = new[] { "Low", "Medium", "High" }
        };

        Assert.Equal("dropdown", setting.ControlType);
    }

    [Fact]
    public void ControlType_WithMinMax_ReturnsNumeric()
    {
        var setting = new ConfigSetting
        {
            Key = "RenderScale",
            Value = "1.0",
            Min = 0.5,
            Max = 2.0
        };

        Assert.Equal("numeric", setting.ControlType);
    }

    [Fact]
    public void ControlType_WithoutOptionsOrRange_ReturnsText()
    {
        var setting = new ConfigSetting
        {
            Key = "CustomPath",
            Value = "/some/path"
        };

        Assert.Equal("text", setting.ControlType);
    }

    [Fact]
    public void ControlType_OptionsOverridesMinMax()
    {
        // If both Options and Min/Max are set, Options takes precedence
        var setting = new ConfigSetting
        {
            Key = "Quality",
            Value = "High",
            Options = new[] { "Low", "Medium", "High" },
            Min = 0,
            Max = 2
        };

        Assert.Equal("dropdown", setting.ControlType);
    }

    [Property(MaxTest = 50)]
    public bool ControlType_AlwaysReturnsValidType(NonEmptyString key, NonEmptyString value)
    {
        var setting = new ConfigSetting
        {
            Key = key.Get,
            Value = value.Get
        };

        var controlType = setting.ControlType;
        return controlType == "dropdown" || controlType == "numeric" || controlType == "text";
    }
}
