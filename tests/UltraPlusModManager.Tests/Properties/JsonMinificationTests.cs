using System;
using System.Collections.Generic;
using System.Text.Json;
using System.Text.RegularExpressions;
using FsCheck;
using FsCheck.Xunit;
using Xunit;

namespace UltraPlusModManager.Tests.Properties
{
    /// <summary>
    /// Property-based tests for JSON minification behavior.
    /// Feature: external-description-overrides
    /// 
    /// Tests Property 3: JSON minification produces valid compact JSON
    /// For any valid JSON dictionary input, the minification process SHALL produce output that:
    /// 1. Is valid JSON that deserializes to an equivalent dictionary
    /// 2. Contains no unnecessary whitespace (no spaces after ':' or ',', no newlines)
    /// 
    /// Validates: Requirements 4.2
    /// </summary>
    public class JsonMinificationTests
    {
        /// <summary>
        /// Minifies a dictionary to compact JSON using the same approach as the upload script.
        /// C# equivalent of Python's json.dumps(data, separators=(',', ':'))
        /// </summary>
        private static string MinifyJson(Dictionary<string, string> data)
        {
            var options = new JsonSerializerOptions { WriteIndented = false };
            return JsonSerializer.Serialize(data, options);
        }

        /// <summary>
        /// Checks if JSON string contains unnecessary whitespace.
        /// Unnecessary whitespace includes:
        /// - Spaces after ':' (outside of string values)
        /// - Spaces after ',' (outside of string values)
        /// - Newlines anywhere in the JSON
        /// </summary>
        private static bool ContainsUnnecessaryWhitespace(string json)
        {
            // Check for newlines
            if (json.Contains('\n') || json.Contains('\r'))
                return true;

            // Parse the JSON to check structural whitespace
            // We need to be careful not to flag whitespace inside string values
            bool inString = false;
            bool escaped = false;

            for (int i = 0; i < json.Length; i++)
            {
                char c = json[i];

                if (escaped)
                {
                    escaped = false;
                    continue;
                }

                if (c == '\\' && inString)
                {
                    escaped = true;
                    continue;
                }

                if (c == '"')
                {
                    inString = !inString;
                    continue;
                }

                // Only check for unnecessary whitespace outside of strings
                if (!inString)
                {
                    // Check for space after ':' or ','
                    if ((c == ':' || c == ',') && i + 1 < json.Length && json[i + 1] == ' ')
                        return true;

                    // Check for any whitespace characters outside strings (except inside values)
                    if (char.IsWhiteSpace(c))
                        return true;
                }
            }

            return false;
        }

        /// <summary>
        /// Generates valid dictionary keys (non-empty strings without null characters).
        /// </summary>
        private static Gen<string> ValidKeyGen()
        {
            // Generate alphanumeric keys with underscores (typical setting key format)
            var keyChars = "abcdefghijklmnopqrstuvwxyzABCDEFGHIJKLMNOPQRSTUVWXYZ0123456789_".ToCharArray();
            return from length in Gen.Choose(1, 50)
                   from chars in Gen.ArrayOf(length, Gen.Elements(keyChars))
                   select new string(chars);
        }

        /// <summary>
        /// Generates valid dictionary values (strings that can be JSON serialized).
        /// </summary>
        private static Gen<string> ValidValueGen()
        {
            // Generate various types of string values
            return Gen.OneOf(
                // Simple alphanumeric strings
                from length in Gen.Choose(0, 100)
                from chars in Gen.ArrayOf(length, Gen.Elements("abcdefghijklmnopqrstuvwxyzABCDEFGHIJKLMNOPQRSTUVWXYZ0123456789 ".ToCharArray()))
                select new string(chars),

                // Strings with special characters
                Gen.Elements(
                    "",
                    "Simple description",
                    "Description with spaces and punctuation!",
                    "Value with \"quotes\"",
                    "Value with 'single quotes'",
                    "Path: C:\\Users\\Test",
                    "URL: https://example.com",
                    "Unicode: café résumé naïve",
                    "Emoji: 🎮 🖥️",
                    "Newline\\nescaped",
                    "Tab\\tescaped",
                    "!ignored marker",
                    "   whitespace   ",
                    "Numbers: 123.456",
                    "Special: @#$%^&*()"
                ),

                // Strings with embedded whitespace
                from prefix in Gen.Elements("", " ", "  ")
                from content in Gen.Elements("test", "value", "description")
                from suffix in Gen.Elements("", " ", "  ")
                select prefix + content + suffix
            );
        }

        /// <summary>
        /// Generates valid dictionaries with random key-value pairs.
        /// </summary>
        private static Gen<Dictionary<string, string>> ValidDictionaryGen()
        {
            return from count in Gen.Choose(0, 20)
                   from keys in Gen.ArrayOf(count, ValidKeyGen())
                   from values in Gen.ArrayOf(count, ValidValueGen())
                   select CreateDictionaryFromArrays(keys, values);
        }

        #region Property 3: JSON minification produces valid compact JSON

        /// <summary>
        /// Property 3: JSON minification produces valid compact JSON
        /// For any valid JSON dictionary input, the minification process SHALL produce output that
        /// is valid JSON that deserializes to an equivalent dictionary.
        /// 
        /// **Feature: external-description-overrides, Property 3: JSON minification produces valid compact JSON**
        /// **Validates: Requirements 4.2**
        /// </summary>
        [Property(MaxTest = 100)]
        [Trait("Feature", "external-description-overrides")]
        [Trait("Property", "3: JSON minification produces valid compact JSON")]
        public Property Property3_MinifiedJson_IsValidAndEquivalent()
        {
            return Prop.ForAll(
                ValidDictionaryGen().ToArbitrary(),
                (inputDict) =>
                {
                    // Minify the dictionary
                    var minified = MinifyJson(inputDict);

                    // Verify it can be deserialized back
                    Dictionary<string, string>? deserialized;
                    try
                    {
                        deserialized = JsonSerializer.Deserialize<Dictionary<string, string>>(minified);
                    }
                    catch
                    {
                        return false; // Invalid JSON
                    }

                    if (deserialized == null)
                        return inputDict.Count == 0; // Empty dict case

                    // Verify the deserialized dictionary is equivalent to the input
                    if (deserialized.Count != inputDict.Count)
                        return false;

                    foreach (var kvp in inputDict)
                    {
                        if (!deserialized.TryGetValue(kvp.Key, out var value) || value != kvp.Value)
                            return false;
                    }

                    return true;
                });
        }

        /// <summary>
        /// Property 3: JSON minification produces valid compact JSON
        /// For any valid JSON dictionary input, the minification process SHALL produce output that
        /// contains no unnecessary whitespace (no spaces after ':' or ',', no newlines).
        /// 
        /// **Feature: external-description-overrides, Property 3: JSON minification produces valid compact JSON**
        /// **Validates: Requirements 4.2**
        /// </summary>
        [Property(MaxTest = 100)]
        [Trait("Feature", "external-description-overrides")]
        [Trait("Property", "3: JSON minification produces valid compact JSON")]
        public Property Property3_MinifiedJson_ContainsNoUnnecessaryWhitespace()
        {
            return Prop.ForAll(
                ValidDictionaryGen().ToArbitrary(),
                (inputDict) =>
                {
                    // Minify the dictionary
                    var minified = MinifyJson(inputDict);

                    // Verify no unnecessary whitespace
                    return !ContainsUnnecessaryWhitespace(minified);
                });
        }

        /// <summary>
        /// Property 3: JSON minification produces valid compact JSON
        /// For any valid JSON dictionary with various string values, minification preserves all data.
        /// 
        /// **Feature: external-description-overrides, Property 3: JSON minification produces valid compact JSON**
        /// **Validates: Requirements 4.2**
        /// </summary>
        [Property(MaxTest = 100)]
        [Trait("Feature", "external-description-overrides")]
        [Trait("Property", "3: JSON minification produces valid compact JSON")]
        public Property Property3_MinifiedJson_PreservesAllValues()
        {
            // Generate dictionaries with more complex values
            var complexValueGen = Gen.OneOf(
                // Values with whitespace that should be preserved
                Gen.Constant("  leading spaces"),
                Gen.Constant("trailing spaces  "),
                Gen.Constant("  both sides  "),
                Gen.Constant("internal   spaces"),
                
                // Values with special JSON characters
                Gen.Constant("quote: \"test\""),
                Gen.Constant("backslash: \\path"),
                Gen.Constant("newline: line1\\nline2"),
                Gen.Constant("tab: col1\\tcol2"),
                
                // Unicode values
                Gen.Constant("unicode: αβγδ"),
                Gen.Constant("emoji: 🎮🎯"),
                Gen.Constant("accents: café résumé"),
                
                // Empty and whitespace-only
                Gen.Constant(""),
                Gen.Constant("   "),
                
                // Normal descriptions
                Gen.Constant("Enable ray tracing"),
                Gen.Constant("Set quality level to ultra")
            );

            var complexDictGen = from count in Gen.Choose(1, 10)
                                 from keys in Gen.ArrayOf(count, ValidKeyGen())
                                 from values in Gen.ArrayOf(count, complexValueGen)
                                 select CreateDictionaryFromArrays(keys, values);

            return Prop.ForAll(
                complexDictGen.ToArbitrary(),
                (inputDict) =>
                {
                    var minified = MinifyJson(inputDict);
                    var deserialized = JsonSerializer.Deserialize<Dictionary<string, string>>(minified);

                    if (deserialized == null)
                        return false;

                    // Every value must be preserved exactly
                    foreach (var kvp in inputDict)
                    {
                        if (!deserialized.TryGetValue(kvp.Key, out var value) || value != kvp.Value)
                            return false;
                    }

                    return true;
                });
        }

        private static Dictionary<string, string> CreateDictionaryFromArrays(string[] keys, string[] values)
        {
            var dict = new Dictionary<string, string>();
            for (int i = 0; i < Math.Min(keys.Length, values.Length); i++)
            {
                dict.TryAdd(keys[i], values[i]);
            }
            return dict;
        }

        #endregion

        #region Unit Tests for Edge Cases

        /// <summary>
        /// Unit test: Empty dictionary produces valid minimal JSON
        /// **Feature: external-description-overrides, Property 3: JSON minification produces valid compact JSON**
        /// **Validates: Requirements 4.2**
        /// </summary>
        [Fact]
        [Trait("Feature", "external-description-overrides")]
        [Trait("Property", "3: JSON minification produces valid compact JSON")]
        public void Property3_EmptyDictionary_ProducesValidJson()
        {
            var input = new Dictionary<string, string>();
            var minified = MinifyJson(input);
            
            Assert.Equal("{}", minified);
            Assert.False(ContainsUnnecessaryWhitespace(minified));
            
            var deserialized = JsonSerializer.Deserialize<Dictionary<string, string>>(minified);
            Assert.NotNull(deserialized);
            Assert.Empty(deserialized);
        }

        /// <summary>
        /// Unit test: Single key-value pair produces compact JSON
        /// **Feature: external-description-overrides, Property 3: JSON minification produces valid compact JSON**
        /// **Validates: Requirements 4.2**
        /// </summary>
        [Fact]
        [Trait("Feature", "external-description-overrides")]
        [Trait("Property", "3: JSON minification produces valid compact JSON")]
        public void Property3_SinglePair_ProducesCompactJson()
        {
            var input = new Dictionary<string, string> { { "key", "value" } };
            var minified = MinifyJson(input);
            
            Assert.Equal("{\"key\":\"value\"}", minified);
            Assert.False(ContainsUnnecessaryWhitespace(minified));
        }

        /// <summary>
        /// Unit test: Multiple key-value pairs produce compact JSON without spaces after separators
        /// **Feature: external-description-overrides, Property 3: JSON minification produces valid compact JSON**
        /// **Validates: Requirements 4.2**
        /// </summary>
        [Fact]
        [Trait("Feature", "external-description-overrides")]
        [Trait("Property", "3: JSON minification produces valid compact JSON")]
        public void Property3_MultiplePairs_NoSpacesAfterSeparators()
        {
            var input = new Dictionary<string, string>
            {
                { "key1", "value1" },
                { "key2", "value2" }
            };
            var minified = MinifyJson(input);
            
            // Should not contain ": " or ", " patterns outside of string values
            Assert.False(ContainsUnnecessaryWhitespace(minified));
            Assert.DoesNotContain("\n", minified);
            Assert.DoesNotContain("\r", minified);
        }

        /// <summary>
        /// Unit test: Values with internal whitespace are preserved
        /// **Feature: external-description-overrides, Property 3: JSON minification produces valid compact JSON**
        /// **Validates: Requirements 4.2**
        /// </summary>
        [Fact]
        [Trait("Feature", "external-description-overrides")]
        [Trait("Property", "3: JSON minification produces valid compact JSON")]
        public void Property3_ValuesWithWhitespace_ArePreserved()
        {
            var input = new Dictionary<string, string>
            {
                { "key1", "value with spaces" },
                { "key2", "  leading spaces" },
                { "key3", "trailing spaces  " }
            };
            var minified = MinifyJson(input);
            var deserialized = JsonSerializer.Deserialize<Dictionary<string, string>>(minified);
            
            Assert.NotNull(deserialized);
            Assert.Equal("value with spaces", deserialized["key1"]);
            Assert.Equal("  leading spaces", deserialized["key2"]);
            Assert.Equal("trailing spaces  ", deserialized["key3"]);
        }

        /// <summary>
        /// Unit test: Values with special characters are properly escaped and preserved
        /// **Feature: external-description-overrides, Property 3: JSON minification produces valid compact JSON**
        /// **Validates: Requirements 4.2**
        /// </summary>
        [Fact]
        [Trait("Feature", "external-description-overrides")]
        [Trait("Property", "3: JSON minification produces valid compact JSON")]
        public void Property3_SpecialCharacters_AreEscapedAndPreserved()
        {
            var input = new Dictionary<string, string>
            {
                { "quotes", "He said \"hello\"" },
                { "backslash", "C:\\Users\\Test" },
                { "newline", "Line1\nLine2" },
                { "tab", "Col1\tCol2" }
            };
            var minified = MinifyJson(input);
            var deserialized = JsonSerializer.Deserialize<Dictionary<string, string>>(minified);
            
            Assert.NotNull(deserialized);
            Assert.Equal("He said \"hello\"", deserialized["quotes"]);
            Assert.Equal("C:\\Users\\Test", deserialized["backslash"]);
            Assert.Equal("Line1\nLine2", deserialized["newline"]);
            Assert.Equal("Col1\tCol2", deserialized["tab"]);
        }

        /// <summary>
        /// Unit test: Unicode characters are preserved
        /// **Feature: external-description-overrides, Property 3: JSON minification produces valid compact JSON**
        /// **Validates: Requirements 4.2**
        /// </summary>
        [Fact]
        [Trait("Feature", "external-description-overrides")]
        [Trait("Property", "3: JSON minification produces valid compact JSON")]
        public void Property3_UnicodeCharacters_ArePreserved()
        {
            var input = new Dictionary<string, string>
            {
                { "greek", "αβγδ" },
                { "accents", "café résumé naïve" },
                { "emoji", "🎮🖥️" },
                { "chinese", "你好世界" }
            };
            var minified = MinifyJson(input);
            var deserialized = JsonSerializer.Deserialize<Dictionary<string, string>>(minified);
            
            Assert.NotNull(deserialized);
            Assert.Equal("αβγδ", deserialized["greek"]);
            Assert.Equal("café résumé naïve", deserialized["accents"]);
            Assert.Equal("🎮🖥️", deserialized["emoji"]);
            Assert.Equal("你好世界", deserialized["chinese"]);
        }

        /// <summary>
        /// Unit test: Empty string values are preserved
        /// **Feature: external-description-overrides, Property 3: JSON minification produces valid compact JSON**
        /// **Validates: Requirements 4.2**
        /// </summary>
        [Fact]
        [Trait("Feature", "external-description-overrides")]
        [Trait("Property", "3: JSON minification produces valid compact JSON")]
        public void Property3_EmptyStringValues_ArePreserved()
        {
            var input = new Dictionary<string, string>
            {
                { "empty", "" },
                { "normal", "value" }
            };
            var minified = MinifyJson(input);
            var deserialized = JsonSerializer.Deserialize<Dictionary<string, string>>(minified);
            
            Assert.NotNull(deserialized);
            Assert.Equal("", deserialized["empty"]);
            Assert.Equal("value", deserialized["normal"]);
        }

        /// <summary>
        /// Unit test: Ignore marker values are preserved (minification doesn't interpret content)
        /// **Feature: external-description-overrides, Property 3: JSON minification produces valid compact JSON**
        /// **Validates: Requirements 4.2**
        /// </summary>
        [Fact]
        [Trait("Feature", "external-description-overrides")]
        [Trait("Property", "3: JSON minification produces valid compact JSON")]
        public void Property3_IgnoreMarkerValues_ArePreserved()
        {
            var input = new Dictionary<string, string>
            {
                { "ignored1", "!" },
                { "ignored2", "!use original" },
                { "normal", "Regular description" }
            };
            var minified = MinifyJson(input);
            var deserialized = JsonSerializer.Deserialize<Dictionary<string, string>>(minified);
            
            Assert.NotNull(deserialized);
            Assert.Equal("!", deserialized["ignored1"]);
            Assert.Equal("!use original", deserialized["ignored2"]);
            Assert.Equal("Regular description", deserialized["normal"]);
        }

        /// <summary>
        /// Unit test: Large dictionary produces valid compact JSON
        /// **Feature: external-description-overrides, Property 3: JSON minification produces valid compact JSON**
        /// **Validates: Requirements 4.2**
        /// </summary>
        [Fact]
        [Trait("Feature", "external-description-overrides")]
        [Trait("Property", "3: JSON minification produces valid compact JSON")]
        public void Property3_LargeDictionary_ProducesValidCompactJson()
        {
            var input = new Dictionary<string, string>();
            for (int i = 0; i < 100; i++)
            {
                input[$"setting_{i}"] = $"Description for setting {i} with some additional text to make it longer";
            }
            
            var minified = MinifyJson(input);
            
            Assert.False(ContainsUnnecessaryWhitespace(minified));
            
            var deserialized = JsonSerializer.Deserialize<Dictionary<string, string>>(minified);
            Assert.NotNull(deserialized);
            Assert.Equal(100, deserialized.Count);
            
            for (int i = 0; i < 100; i++)
            {
                Assert.Equal($"Description for setting {i} with some additional text to make it longer", deserialized[$"setting_{i}"]);
            }
        }

        /// <summary>
        /// Unit test: Realistic description overrides dictionary produces valid compact JSON
        /// **Feature: external-description-overrides, Property 3: JSON minification produces valid compact JSON**
        /// **Validates: Requirements 4.2**
        /// </summary>
        [Fact]
        [Trait("Feature", "external-description-overrides")]
        [Trait("Property", "3: JSON minification produces valid compact JSON")]
        public void Property3_RealisticOverrides_ProducesValidCompactJson()
        {
            // Simulate a realistic description_overrides.json structure
            var input = new Dictionary<string, string>
            {
                { "r.RayTracing.Enable", "Enable hardware ray tracing for enhanced lighting and reflections" },
                { "r.DLSS.Enable", "Enable NVIDIA DLSS for improved performance with AI upscaling" },
                { "r.Lumen.Enable", "!" }, // Ignored - use mod file description
                { "r.Shadow.Quality", "Set shadow quality level (0-4)" },
                { "r.ViewDistance", "" }, // Empty - use mod file description
                { "r.LOD.DistanceScale", "Controls level of detail distance scaling. Higher values = more detail at distance" },
                { "r.Streaming.PoolSize", "Texture streaming pool size in MB" }
            };
            
            var minified = MinifyJson(input);
            
            // Verify compact format
            Assert.False(ContainsUnnecessaryWhitespace(minified));
            Assert.DoesNotContain("\n", minified);
            
            // Verify all values preserved
            var deserialized = JsonSerializer.Deserialize<Dictionary<string, string>>(minified);
            Assert.NotNull(deserialized);
            Assert.Equal(7, deserialized.Count);
            Assert.Equal("Enable hardware ray tracing for enhanced lighting and reflections", deserialized["r.RayTracing.Enable"]);
            Assert.Equal("!", deserialized["r.Lumen.Enable"]);
            Assert.Equal("", deserialized["r.ViewDistance"]);
        }

        #endregion
    }
}
