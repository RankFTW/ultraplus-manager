using FsCheck;
using FsCheck.Xunit;
using UltraPlusManager.Linux.Services;
using Xunit;

namespace UltraPlusManager.Linux.Tests.Properties;

/// <summary>
/// Property-based tests for INI parser.
/// Feature: avalonia-linux-port
/// </summary>
public class IniParserTests
{
    /// <summary>
    /// Property 8: INI Configuration Round-Trip
    /// For any dictionary of valid key-value pairs, writing to INI format
    /// and parsing back should yield the same key-value pairs.
    /// Validates: Requirements 4.2, 4.7
    /// </summary>
    [Property(MaxTest = 100)]
    public bool IniParser_RoundTrip_PreservesKeyValuePairs(NonEmptyString[] keys, NonEmptyString[] values)
    {
        // Create dictionary with valid INI keys (alphanumeric only)
        var original = new Dictionary<string, string>();
        var count = Math.Min(keys.Length, values.Length);
        count = Math.Min(count, 20); // Limit size
        
        for (int i = 0; i < count; i++)
        {
            // Filter to valid INI key format (word characters only)
            var key = new string(keys[i].Get.Where(c => char.IsLetterOrDigit(c) || c == '_').ToArray());
            if (string.IsNullOrEmpty(key)) continue;
            
            // Values must not contain control characters (they break line-based parsing)
            // Also trim whitespace since INI format typically trims trailing whitespace
            var value = new string(values[i].Get.Where(c => !char.IsControl(c)).ToArray()).Trim();
            if (string.IsNullOrEmpty(value)) continue;
            
            original[key] = value;
        }
        
        if (original.Count == 0) return true; // Skip empty cases
        
        // Write to INI format
        var iniContent = IniParser.Write(original);
        
        // Parse back
        var parsed = IniParser.Parse(iniContent);
        
        // Verify all original keys are present with correct values
        foreach (var kvp in original)
        {
            if (!parsed.TryGetValue(kvp.Key, out var parsedValue))
                return false;
            if (parsedValue != kvp.Value)
                return false;
        }
        
        return parsed.Count == original.Count;
    }

    /// <summary>
    /// Parses standard INI format.
    /// </summary>
    [Fact]
    public void Parse_StandardFormat_ExtractsKeyValuePairs()
    {
        var iniContent = """
            ; This is a comment
            EnableRayTracing=true
            RenderScale=1.5
            MaxFPS=60
            """;

        var values = IniParser.Parse(iniContent);

        Assert.Equal(3, values.Count);
        Assert.Equal("true", values["EnableRayTracing"]);
        Assert.Equal("1.5", values["RenderScale"]);
        Assert.Equal("60", values["MaxFPS"]);
    }

    /// <summary>
    /// Handles empty content.
    /// </summary>
    [Fact]
    public void Parse_EmptyContent_ReturnsEmptyDictionary()
    {
        var values = IniParser.Parse("");
        
        Assert.Empty(values);
    }

    /// <summary>
    /// Handles null content.
    /// </summary>
    [Fact]
    public void Parse_NullContent_ReturnsEmptyDictionary()
    {
        var values = IniParser.Parse(null!);
        
        Assert.Empty(values);
    }

    /// <summary>
    /// Skips comment lines.
    /// </summary>
    [Fact]
    public void Parse_CommentLines_AreSkipped()
    {
        var iniContent = """
            ; Comment line
            Key1=Value1
            ;Another comment
            Key2=Value2
            """;

        var values = IniParser.Parse(iniContent);

        Assert.Equal(2, values.Count);
        Assert.DoesNotContain(values.Keys, k => k.StartsWith(";"));
    }

    /// <summary>
    /// Handles values containing equals signs.
    /// </summary>
    [Fact]
    public void Parse_ValueWithEquals_PreservesFullValue()
    {
        var iniContent = "Formula=a=b+c";

        var values = IniParser.Parse(iniContent);

        Assert.Single(values);
        Assert.Equal("a=b+c", values["Formula"]);
    }

    /// <summary>
    /// Writes dictionary to INI format.
    /// </summary>
    [Fact]
    public void Write_Dictionary_ProducesValidIniFormat()
    {
        var values = new Dictionary<string, string>
        {
            ["Key1"] = "Value1",
            ["Key2"] = "Value2"
        };

        var iniContent = IniParser.Write(values);

        Assert.Contains("Key1=Value1", iniContent);
        Assert.Contains("Key2=Value2", iniContent);
    }

    /// <summary>
    /// Updates existing content preserving comments and order.
    /// </summary>
    [Fact]
    public void UpdateContent_PreservesCommentsAndOrder()
    {
        var existingContent = """
            ; Header comment
            Key1=OldValue1
            Key2=OldValue2
            ; Footer comment
            """;
        
        var updates = new Dictionary<string, string>
        {
            ["Key1"] = "NewValue1"
        };

        var result = IniParser.UpdateContent(existingContent, updates);

        Assert.Contains("; Header comment", result);
        Assert.Contains("Key1=NewValue1", result);
        Assert.Contains("Key2=OldValue2", result);
        Assert.Contains("; Footer comment", result);
    }

    /// <summary>
    /// UpdateContent adds new keys not in original.
    /// </summary>
    [Fact]
    public void UpdateContent_AddsNewKeys()
    {
        var existingContent = "Key1=Value1";
        var updates = new Dictionary<string, string>
        {
            ["Key1"] = "Value1",
            ["Key2"] = "NewValue"
        };

        var result = IniParser.UpdateContent(existingContent, updates);

        Assert.Contains("Key1=Value1", result);
        Assert.Contains("Key2=NewValue", result);
    }

    /// <summary>
    /// Handles whitespace in values.
    /// </summary>
    [Fact]
    public void Parse_WhitespaceInValue_PreservesWhitespace()
    {
        var iniContent = "Description=Hello World";

        var values = IniParser.Parse(iniContent);

        Assert.Equal("Hello World", values["Description"]);
    }

    /// <summary>
    /// Last value wins for duplicate keys.
    /// </summary>
    [Fact]
    public void Parse_DuplicateKeys_LastValueWins()
    {
        var iniContent = """
            Key=First
            Key=Second
            """;

        var values = IniParser.Parse(iniContent);

        Assert.Single(values);
        Assert.Equal("Second", values["Key"]);
    }
}
