using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json;
using FsCheck;
using FsCheck.Xunit;
using Xunit;

namespace UltraPlusModManager.Tests.Properties
{
    /// <summary>
    /// Property-based tests for JSON minification of UI categories data.
    /// Feature: external-ui-categories
    /// 
    /// Tests Property 1: JSON minification produces valid compact JSON
    /// For any valid JSON dictionary mapping strings to string arrays, the minification process SHALL produce output that:
    /// 1. Is valid JSON that deserializes to an equivalent dictionary
    /// 2. Contains no unnecessary whitespace (no spaces after ':' or ',', no newlines)
    /// 
    /// Validates: Requirements 3.2
    /// </summary>
    public class UiCategoriesJsonMinificationTests
    {
        /// <summary>
        /// Minifies a dictionary to compact JSON using the same approach as the upload script.
        /// C# equivalent of Python's json.dumps(data, separators=(',', ':'), ensure_ascii=False)
        /// </summary>
        private static string MinifyJson(Dictionary<string, List<string>> data)
        {
            var options = new JsonSerializerOptions { WriteIndented = false };
            return JsonSerializer.Serialize(data, options);
        }

        /// <summary>
        /// Checks if JSON string contains unnecessary whitespace outside of string values.
        /// Unnecessary whitespace includes:
        /// - Spaces after ':' (outside of string values)
        /// - Spaces after ',' (outside of string values)
        /// - Newlines anywhere in the JSON
        /// </summary>
        private static bool ContainsUnnecessaryWhitespace(string json)
        {
            if (json.Contains('\n') || json.Contains('\r'))
                return true;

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

                if (!inString)
                {
                    if ((c == ':' || c == ',') && i + 1 < json.Length && json[i + 1] == ' ')
                        return true;

                    if (char.IsWhiteSpace(c))
                        return true;
                }
            }

            return false;
        }

        /// <summary>
        /// Generates valid dictionary keys (alphanumeric with underscores, typical category/setting names).
        /// </summary>
        private static Gen<string> ValidKeyGen()
        {
            var keyChars = "abcdefghijklmnopqrstuvwxyzABCDEFGHIJKLMNOPQRSTUVWXYZ0123456789_".ToCharArray();
            return from length in Gen.Choose(1, 30)
                   from chars in Gen.ArrayOf(length, Gen.Elements(keyChars))
                   select new string(chars);
        }

        /// <summary>
        /// Generates valid setting key strings for list values.
        /// </summary>
        private static Gen<string> ValidSettingKeyGen()
        {
            return Gen.OneOf(
                // Typical setting key format: r.Category.SettingName
                from prefix in Gen.Elements("r.", "sg.", "t.", "fx.")
                from category in Gen.Elements("RayTracing", "Lumen", "Shadow", "DLSS", "LOD", "Streaming")
                from setting in Gen.Elements("Enable", "Quality", "Distance", "Scale", "Mode", "Level")
                select prefix + category + "." + setting,

                // Simple alphanumeric keys
                from length in Gen.Choose(1, 40)
                from chars in Gen.ArrayOf(length, Gen.Elements("abcdefghijklmnopqrstuvwxyzABCDEFGHIJKLMNOPQRSTUVWXYZ0123456789_.".ToCharArray()))
                select new string(chars),

                // Strings with special characters that are valid in JSON
                Gen.Elements(
                    "EnableKeybinds",
                    "DLSSAutoExposure",
                    "HardwareLumen",
                    "BetterReflectionSDFs",
                    "ReflectionBias",
                    "DynamicLighting",
                    "AutoApplyConfig",
                    "Setting With Spaces",
                    "path/to/setting",
                    ""
                )
            );
        }

        /// <summary>
        /// Generates a list of setting key strings.
        /// </summary>
        private static Gen<List<string>> ValidSettingListGen()
        {
            return from count in Gen.Choose(0, 15)
                   from items in Gen.ArrayOf(count, ValidSettingKeyGen())
                   select items.ToList();
        }

        /// <summary>
        /// Generates valid dictionaries mapping category names to lists of setting keys.
        /// </summary>
        private static Gen<Dictionary<string, List<string>>> ValidCategoriesDictionaryGen()
        {
            return from count in Gen.Choose(0, 10)
                   from keys in Gen.ArrayOf(count, ValidKeyGen())
                   from values in Gen.ArrayOf(count, ValidSettingListGen())
                   select CreateDictionaryFromArrays(keys, values);
        }

        private static Dictionary<string, List<string>> CreateDictionaryFromArrays(string[] keys, List<string>[] values)
        {
            var dict = new Dictionary<string, List<string>>();
            for (int i = 0; i < Math.Min(keys.Length, values.Length); i++)
            {
                dict.TryAdd(keys[i], values[i]);
            }
            return dict;
        }

        /// <summary>
        /// Compares two dictionaries for equivalence (same keys, same list values in same order).
        /// </summary>
        private static bool AreDictionariesEquivalent(
            Dictionary<string, List<string>> a,
            Dictionary<string, List<string>> b)
        {
            if (a.Count != b.Count)
                return false;

            foreach (var kvp in a)
            {
                if (!b.TryGetValue(kvp.Key, out var bList))
                    return false;

                if (kvp.Value.Count != bList.Count)
                    return false;

                for (int i = 0; i < kvp.Value.Count; i++)
                {
                    if (kvp.Value[i] != bList[i])
                        return false;
                }
            }

            return true;
        }

        #region Property 1: JSON minification produces valid compact JSON

        /// <summary>
        /// Property 1: JSON minification produces valid compact JSON
        /// For any valid JSON dictionary mapping strings to string arrays, the minification process
        /// SHALL produce output that is valid JSON that deserializes to an equivalent dictionary.
        /// 
        /// **Feature: external-ui-categories, Property 1: JSON minification produces valid compact JSON**
        /// **Validates: Requirements 3.2**
        /// </summary>
        [Property(MaxTest = 100)]
        [Trait("Feature", "external-ui-categories")]
        [Trait("Property", "1: JSON minification produces valid compact JSON")]
        public Property Property1_MinifiedJson_IsValidAndEquivalent()
        {
            return Prop.ForAll(
                ValidCategoriesDictionaryGen().ToArbitrary(),
                (inputDict) =>
                {
                    var minified = MinifyJson(inputDict);

                    Dictionary<string, List<string>>? deserialized;
                    try
                    {
                        deserialized = JsonSerializer.Deserialize<Dictionary<string, List<string>>>(minified);
                    }
                    catch
                    {
                        return false;
                    }

                    if (deserialized == null)
                        return inputDict.Count == 0;

                    return AreDictionariesEquivalent(inputDict, deserialized);
                });
        }

        /// <summary>
        /// Property 1: JSON minification produces valid compact JSON
        /// For any valid JSON dictionary mapping strings to string arrays, the minification process
        /// SHALL produce output that contains no unnecessary whitespace (no spaces after ':' or ',', no newlines).
        /// 
        /// **Feature: external-ui-categories, Property 1: JSON minification produces valid compact JSON**
        /// **Validates: Requirements 3.2**
        /// </summary>
        [Property(MaxTest = 100)]
        [Trait("Feature", "external-ui-categories")]
        [Trait("Property", "1: JSON minification produces valid compact JSON")]
        public Property Property1_MinifiedJson_ContainsNoUnnecessaryWhitespace()
        {
            return Prop.ForAll(
                ValidCategoriesDictionaryGen().ToArbitrary(),
                (inputDict) =>
                {
                    var minified = MinifyJson(inputDict);
                    return !ContainsUnnecessaryWhitespace(minified);
                });
        }

        #endregion

        #region Unit Tests for Edge Cases

        /// <summary>
        /// Unit test: Empty dictionary produces valid minimal JSON
        /// **Feature: external-ui-categories, Property 1: JSON minification produces valid compact JSON**
        /// **Validates: Requirements 3.2**
        /// </summary>
        [Fact]
        [Trait("Feature", "external-ui-categories")]
        [Trait("Property", "1: JSON minification produces valid compact JSON")]
        public void Property1_EmptyDictionary_ProducesValidJson()
        {
            var input = new Dictionary<string, List<string>>();
            var minified = MinifyJson(input);

            Assert.Equal("{}", minified);
            Assert.False(ContainsUnnecessaryWhitespace(minified));

            var deserialized = JsonSerializer.Deserialize<Dictionary<string, List<string>>>(minified);
            Assert.NotNull(deserialized);
            Assert.Empty(deserialized);
        }

        /// <summary>
        /// Unit test: Single category with empty list produces compact JSON
        /// **Feature: external-ui-categories, Property 1: JSON minification produces valid compact JSON**
        /// **Validates: Requirements 3.2**
        /// </summary>
        [Fact]
        [Trait("Feature", "external-ui-categories")]
        [Trait("Property", "1: JSON minification produces valid compact JSON")]
        public void Property1_SingleCategoryEmptyList_ProducesCompactJson()
        {
            var input = new Dictionary<string, List<string>>
            {
                { "System", new List<string>() }
            };
            var minified = MinifyJson(input);

            Assert.Equal("{\"System\":[]}", minified);
            Assert.False(ContainsUnnecessaryWhitespace(minified));
        }

        /// <summary>
        /// Unit test: Single category with settings produces compact JSON
        /// **Feature: external-ui-categories, Property 1: JSON minification produces valid compact JSON**
        /// **Validates: Requirements 3.2**
        /// </summary>
        [Fact]
        [Trait("Feature", "external-ui-categories")]
        [Trait("Property", "1: JSON minification produces valid compact JSON")]
        public void Property1_SingleCategoryWithSettings_ProducesCompactJson()
        {
            var input = new Dictionary<string, List<string>>
            {
                { "Lighting", new List<string> { "DynamicLighting", "HardwareLumen" } }
            };
            var minified = MinifyJson(input);

            Assert.Equal("{\"Lighting\":[\"DynamicLighting\",\"HardwareLumen\"]}", minified);
            Assert.False(ContainsUnnecessaryWhitespace(minified));

            var deserialized = JsonSerializer.Deserialize<Dictionary<string, List<string>>>(minified);
            Assert.NotNull(deserialized);
            Assert.Single(deserialized);
            Assert.Equal(new List<string> { "DynamicLighting", "HardwareLumen" }, deserialized["Lighting"]);
        }

        /// <summary>
        /// Unit test: Multiple categories produce compact JSON without spaces after separators
        /// **Feature: external-ui-categories, Property 1: JSON minification produces valid compact JSON**
        /// **Validates: Requirements 3.2**
        /// </summary>
        [Fact]
        [Trait("Feature", "external-ui-categories")]
        [Trait("Property", "1: JSON minification produces valid compact JSON")]
        public void Property1_MultipleCategories_NoSpacesAfterSeparators()
        {
            var input = new Dictionary<string, List<string>>
            {
                { "System", new List<string> { "AutoApplyConfig", "EnableKeybinds" } },
                { "Lighting", new List<string> { "DynamicLighting" } }
            };
            var minified = MinifyJson(input);

            Assert.False(ContainsUnnecessaryWhitespace(minified));
            Assert.DoesNotContain("\n", minified);
            Assert.DoesNotContain("\r", minified);

            var deserialized = JsonSerializer.Deserialize<Dictionary<string, List<string>>>(minified);
            Assert.NotNull(deserialized);
            Assert.Equal(2, deserialized.Count);
        }

        /// <summary>
        /// Unit test: Realistic UI categories structure produces valid compact JSON
        /// **Feature: external-ui-categories, Property 1: JSON minification produces valid compact JSON**
        /// **Validates: Requirements 3.2**
        /// </summary>
        [Fact]
        [Trait("Feature", "external-ui-categories")]
        [Trait("Property", "1: JSON minification produces valid compact JSON")]
        public void Property1_RealisticUiCategories_ProducesValidCompactJson()
        {
            var input = new Dictionary<string, List<string>>
            {
                { "System", new List<string> { "AutoApplyConfig", "EnableKeybinds", "DLSSAutoExposure" } },
                { "Lighting", new List<string> { "DynamicLighting", "HardwareLumen" } },
                { "Reflections", new List<string> { "BetterReflectionSDFs", "ReflectionBias" } },
                { "Shadows", new List<string> { "r.Shadow.Quality", "r.Shadow.Distance" } },
                { "LOD", new List<string> { "r.LOD.DistanceScale" } }
            };
            var minified = MinifyJson(input);

            Assert.False(ContainsUnnecessaryWhitespace(minified));

            var deserialized = JsonSerializer.Deserialize<Dictionary<string, List<string>>>(minified);
            Assert.NotNull(deserialized);
            Assert.Equal(5, deserialized.Count);
            Assert.Equal(new List<string> { "AutoApplyConfig", "EnableKeybinds", "DLSSAutoExposure" }, deserialized["System"]);
            Assert.Equal(new List<string> { "BetterReflectionSDFs", "ReflectionBias" }, deserialized["Reflections"]);
        }

        /// <summary>
        /// Unit test: Setting keys with special characters are preserved
        /// **Feature: external-ui-categories, Property 1: JSON minification produces valid compact JSON**
        /// **Validates: Requirements 3.2**
        /// </summary>
        [Fact]
        [Trait("Feature", "external-ui-categories")]
        [Trait("Property", "1: JSON minification produces valid compact JSON")]
        public void Property1_SettingKeysWithSpecialChars_ArePreserved()
        {
            var input = new Dictionary<string, List<string>>
            {
                { "Special", new List<string> { "r.RayTracing.Enable", "sg.ViewDistance", "path/to/setting" } }
            };
            var minified = MinifyJson(input);
            var deserialized = JsonSerializer.Deserialize<Dictionary<string, List<string>>>(minified);

            Assert.NotNull(deserialized);
            Assert.Equal(new List<string> { "r.RayTracing.Enable", "sg.ViewDistance", "path/to/setting" }, deserialized["Special"]);
        }

        #endregion
    }
}
