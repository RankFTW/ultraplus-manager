using System;
using System.Collections.Generic;
using System.Linq;
using FsCheck;
using FsCheck.Xunit;
using Xunit;

namespace UltraPlusModManager.Tests.Properties
{
    /// <summary>
    /// Property-based tests for ConfigCategoryService categorization behavior.
    /// Feature: external-ui-categories
    /// 
    /// Tests Property 2: Categorization completeness and correctness
    /// For any set of settings and any valid categories map, CategorizeSettings SHALL place
    /// every input setting into exactly one output category, where each setting appears in
    /// its defined category if one exists, or in the "Other" category otherwise.
    /// 
    /// Validates: Requirements 4.1, 4.2
    /// </summary>
    public class CategorizationCompletenessTests
    {
        /// <summary>
        /// Represents a simplified ConfigSetting for testing purposes.
        /// We avoid depending on the WinUI-dependent ConfigSetting model.
        /// </summary>
        private class TestSetting
        {
            public string Key { get; set; } = "";
        }

        /// <summary>
        /// Represents a categorized group of settings (mirrors ConfigCategory).
        /// </summary>
        private class TestCategory
        {
            public string Name { get; set; } = "";
            public List<TestSetting> Settings { get; set; } = new();
        }

        /// <summary>
        /// Test helper that implements the same categorization logic as ConfigCategoryService.CategorizeSettings().
        /// This allows us to test the core logic without WinUI or file system dependencies.
        /// </summary>
        private static List<TestCategory> CategorizeSettings(
            Dictionary<string, List<string>> categoryMap,
            List<TestSetting> settings)
        {
            var categories = new List<TestCategory>();
            var categorizedKeys = new HashSet<string>();
            var settingsDict = settings.ToDictionary(s => s.Key, s => s);

            foreach (var category in categoryMap)
            {
                var categorySettings = new List<TestSetting>();
                foreach (var settingKey in category.Value)
                {
                    if (settingsDict.TryGetValue(settingKey, out var setting))
                    {
                        categorySettings.Add(setting);
                        categorizedKeys.Add(settingKey);
                    }
                }

                if (categorySettings.Any())
                {
                    categories.Add(new TestCategory
                    {
                        Name = category.Key,
                        Settings = categorySettings
                    });
                }
            }

            // Uncategorized settings go to "Other" (Requirement 4.2)
            var uncategorized = settings.Where(s => !categorizedKeys.Contains(s.Key)).ToList();
            if (uncategorized.Any())
            {
                categories.Add(new TestCategory
                {
                    Name = "Other",
                    Settings = uncategorized
                });
            }

            return categories;
        }

        #region Generators

        /// <summary>
        /// Generates valid setting key strings (non-empty, alphanumeric with dots/underscores).
        /// </summary>
        private static Gen<string> SettingKeyGen()
        {
            var keyChars = "abcdefghijklmnopqrstuvwxyzABCDEFGHIJKLMNOPQRSTUVWXYZ0123456789._".ToCharArray();
            return from length in Gen.Choose(1, 30)
                   from chars in Gen.ArrayOf(length, Gen.Elements(keyChars))
                   select new string(chars);
        }

        /// <summary>
        /// Generates valid category name strings.
        /// </summary>
        private static Gen<string> CategoryNameGen()
        {
            return Gen.Elements(
                "System", "Lighting", "Reflections", "Shadows", "PostProcessing",
                "Performance", "Quality", "LOD", "Textures", "Effects",
                "RayTracing", "DLSS", "Rendering", "Audio", "Display");
        }

        /// <summary>
        /// Generates a list of settings with unique keys.
        /// </summary>
        private static Gen<List<TestSetting>> SettingsListGen()
        {
            return from count in Gen.Choose(1, 30)
                   from keys in Gen.ArrayOf(count, SettingKeyGen())
                   let uniqueKeys = keys.Distinct().ToArray()
                   select uniqueKeys.Select(k => new TestSetting { Key = k }).ToList();
        }

        /// <summary>
        /// Generates a category map where some keys from the settings list are assigned to categories,
        /// and some are left uncategorized. This ensures we test both categorized and "Other" paths.
        /// </summary>
        private static Gen<(Dictionary<string, List<string>> CategoryMap, List<TestSetting> Settings)> CategoryMapAndSettingsGen()
        {
            return from settings in SettingsListGen()
                   from numCategories in Gen.Choose(0, 5)
                   from categoryNames in Gen.ArrayOf(numCategories, CategoryNameGen())
                   from fractionCategorized in Gen.Choose(0, 100)
                   let uniqueCategoryNames = categoryNames.Distinct().ToArray()
                   from shuffledKeys in Gen.Shuffle(settings.Select(s => s.Key).ToArray())
                   let categorizedCount = (int)Math.Ceiling(shuffledKeys.Length * fractionCategorized / 100.0)
                   let keysToAssign = shuffledKeys.Take(categorizedCount).ToArray()
                   let categoryMap = DistributeKeysToCategories(keysToAssign, uniqueCategoryNames)
                   select (categoryMap, settings);
        }

        /// <summary>
        /// Distributes setting keys across category names. Each key goes to exactly one category.
        /// </summary>
        private static Dictionary<string, List<string>> DistributeKeysToCategories(
            string[] keys, string[] categoryNames)
        {
            var map = new Dictionary<string, List<string>>();
            if (categoryNames.Length == 0 || keys.Length == 0)
                return map;

            foreach (var name in categoryNames)
            {
                map[name] = new List<string>();
            }

            for (int i = 0; i < keys.Length; i++)
            {
                var categoryIndex = i % categoryNames.Length;
                map[categoryNames[categoryIndex]].Add(keys[i]);
            }

            // Remove empty categories
            foreach (var emptyKey in map.Where(kvp => kvp.Value.Count == 0).Select(kvp => kvp.Key).ToList())
            {
                map.Remove(emptyKey);
            }

            return map;
        }

        #endregion

        #region Property 2: Categorization completeness and correctness

        /// <summary>
        /// Property 2: Categorization completeness and correctness
        /// Every input setting appears exactly once in the output categories.
        /// No setting is lost and no setting is duplicated.
        /// 
        /// **Feature: external-ui-categories, Property 2: Categorization completeness and correctness**
        /// **Validates: Requirements 4.1, 4.2**
        /// </summary>
        [Property(MaxTest = 100)]
        [Trait("Feature", "external-ui-categories")]
        [Trait("Property", "2: Categorization completeness and correctness")]
        public Property Property2_AllSettings_AppearExactlyOnce()
        {
            return Prop.ForAll(
                CategoryMapAndSettingsGen().ToArbitrary(),
                (tuple) =>
                {
                    var (categoryMap, settings) = tuple;
                    var result = CategorizeSettings(categoryMap, settings);

                    // Collect all settings from all output categories
                    var allOutputKeys = result
                        .SelectMany(c => c.Settings)
                        .Select(s => s.Key)
                        .ToList();

                    var inputKeys = settings.Select(s => s.Key).ToList();

                    // Every input setting must appear in the output
                    var allPresent = inputKeys.All(k => allOutputKeys.Contains(k));

                    // No duplicates in the output
                    var noDuplicates = allOutputKeys.Count == allOutputKeys.Distinct().Count();

                    // Same total count
                    var sameCount = allOutputKeys.Count == inputKeys.Count;

                    return allPresent && noDuplicates && sameCount;
                });
        }

        /// <summary>
        /// Property 2: Categorization completeness and correctness
        /// Each setting that has a defined category in the map appears in that category.
        /// 
        /// **Feature: external-ui-categories, Property 2: Categorization completeness and correctness**
        /// **Validates: Requirements 4.1, 4.2**
        /// </summary>
        [Property(MaxTest = 100)]
        [Trait("Feature", "external-ui-categories")]
        [Trait("Property", "2: Categorization completeness and correctness")]
        public Property Property2_CategorizedSettings_AppearInCorrectCategory()
        {
            return Prop.ForAll(
                CategoryMapAndSettingsGen().ToArbitrary(),
                (tuple) =>
                {
                    var (categoryMap, settings) = tuple;
                    var result = CategorizeSettings(categoryMap, settings);

                    // Build a reverse lookup: setting key -> expected category name
                    var expectedCategory = new Dictionary<string, string>();
                    foreach (var kvp in categoryMap)
                    {
                        foreach (var key in kvp.Value)
                        {
                            expectedCategory[key] = kvp.Key;
                        }
                    }

                    // Verify each setting in the output is in the correct category
                    foreach (var category in result)
                    {
                        foreach (var setting in category.Settings)
                        {
                            if (expectedCategory.TryGetValue(setting.Key, out var expected))
                            {
                                // Setting has a defined category - it must be in that category
                                if (category.Name != expected)
                                    return false;
                            }
                            else
                            {
                                // Setting has no defined category - it must be in "Other"
                                if (category.Name != "Other")
                                    return false;
                            }
                        }
                    }

                    return true;
                });
        }

        /// <summary>
        /// Property 2: Categorization completeness and correctness
        /// Settings not in any category map entry are placed in the "Other" category.
        /// 
        /// **Feature: external-ui-categories, Property 2: Categorization completeness and correctness**
        /// **Validates: Requirements 4.1, 4.2**
        /// </summary>
        [Property(MaxTest = 100)]
        [Trait("Feature", "external-ui-categories")]
        [Trait("Property", "2: Categorization completeness and correctness")]
        public Property Property2_UncategorizedSettings_GoToOther()
        {
            return Prop.ForAll(
                CategoryMapAndSettingsGen().ToArbitrary(),
                (tuple) =>
                {
                    var (categoryMap, settings) = tuple;
                    var result = CategorizeSettings(categoryMap, settings);

                    // Collect all keys that are in the category map
                    var allMappedKeys = categoryMap.Values.SelectMany(v => v).ToHashSet();

                    // Find settings that are NOT in any category
                    var uncategorizedInputKeys = settings
                        .Where(s => !allMappedKeys.Contains(s.Key))
                        .Select(s => s.Key)
                        .ToHashSet();

                    if (uncategorizedInputKeys.Count == 0)
                    {
                        // No uncategorized settings - "Other" category should not exist
                        return !result.Any(c => c.Name == "Other");
                    }

                    // "Other" category should exist and contain exactly the uncategorized settings
                    var otherCategory = result.FirstOrDefault(c => c.Name == "Other");
                    if (otherCategory == null)
                        return false;

                    var otherKeys = otherCategory.Settings.Select(s => s.Key).ToHashSet();
                    return otherKeys.SetEquals(uncategorizedInputKeys);
                });
        }

        #endregion

        #region Unit Tests for Edge Cases

        /// <summary>
        /// Unit test: Empty settings list produces no categories
        /// **Feature: external-ui-categories, Property 2: Categorization completeness and correctness**
        /// **Validates: Requirements 4.1, 4.2**
        /// </summary>
        [Fact]
        [Trait("Feature", "external-ui-categories")]
        [Trait("Property", "2: Categorization completeness and correctness")]
        public void Property2_EmptySettings_ProducesNoCategories()
        {
            var categoryMap = new Dictionary<string, List<string>>
            {
                { "System", new List<string> { "Setting1", "Setting2" } }
            };
            var settings = new List<TestSetting>();

            var result = CategorizeSettings(categoryMap, settings);

            Assert.Empty(result);
        }

        /// <summary>
        /// Unit test: Empty category map puts all settings in "Other"
        /// **Feature: external-ui-categories, Property 2: Categorization completeness and correctness**
        /// **Validates: Requirements 4.2**
        /// </summary>
        [Fact]
        [Trait("Feature", "external-ui-categories")]
        [Trait("Property", "2: Categorization completeness and correctness")]
        public void Property2_EmptyCategoryMap_AllSettingsInOther()
        {
            var categoryMap = new Dictionary<string, List<string>>();
            var settings = new List<TestSetting>
            {
                new() { Key = "Setting1" },
                new() { Key = "Setting2" },
                new() { Key = "Setting3" }
            };

            var result = CategorizeSettings(categoryMap, settings);

            Assert.Single(result);
            Assert.Equal("Other", result[0].Name);
            Assert.Equal(3, result[0].Settings.Count);
        }

        /// <summary>
        /// Unit test: All settings categorized means no "Other" category
        /// **Feature: external-ui-categories, Property 2: Categorization completeness and correctness**
        /// **Validates: Requirements 4.1**
        /// </summary>
        [Fact]
        [Trait("Feature", "external-ui-categories")]
        [Trait("Property", "2: Categorization completeness and correctness")]
        public void Property2_AllSettingsCategorized_NoOtherCategory()
        {
            var categoryMap = new Dictionary<string, List<string>>
            {
                { "System", new List<string> { "Setting1" } },
                { "Lighting", new List<string> { "Setting2", "Setting3" } }
            };
            var settings = new List<TestSetting>
            {
                new() { Key = "Setting1" },
                new() { Key = "Setting2" },
                new() { Key = "Setting3" }
            };

            var result = CategorizeSettings(categoryMap, settings);

            Assert.Equal(2, result.Count);
            Assert.DoesNotContain(result, c => c.Name == "Other");
            Assert.Equal("System", result[0].Name);
            Assert.Single(result[0].Settings);
            Assert.Equal("Lighting", result[1].Name);
            Assert.Equal(2, result[1].Settings.Count);
        }

        /// <summary>
        /// Unit test: Mixed categorized and uncategorized settings
        /// **Feature: external-ui-categories, Property 2: Categorization completeness and correctness**
        /// **Validates: Requirements 4.1, 4.2**
        /// </summary>
        [Fact]
        [Trait("Feature", "external-ui-categories")]
        [Trait("Property", "2: Categorization completeness and correctness")]
        public void Property2_MixedSettings_CorrectCategorization()
        {
            var categoryMap = new Dictionary<string, List<string>>
            {
                { "System", new List<string> { "AutoApply", "EnableKeybinds" } },
                { "Lighting", new List<string> { "DynamicLighting" } }
            };
            var settings = new List<TestSetting>
            {
                new() { Key = "AutoApply" },
                new() { Key = "DynamicLighting" },
                new() { Key = "UnknownSetting" },
                new() { Key = "AnotherUnknown" }
            };

            var result = CategorizeSettings(categoryMap, settings);

            // System category should have AutoApply (EnableKeybinds not in settings)
            var system = result.First(c => c.Name == "System");
            Assert.Single(system.Settings);
            Assert.Equal("AutoApply", system.Settings[0].Key);

            // Lighting category should have DynamicLighting
            var lighting = result.First(c => c.Name == "Lighting");
            Assert.Single(lighting.Settings);
            Assert.Equal("DynamicLighting", lighting.Settings[0].Key);

            // Other category should have the two unknown settings
            var other = result.First(c => c.Name == "Other");
            Assert.Equal(2, other.Settings.Count);
            Assert.Contains(other.Settings, s => s.Key == "UnknownSetting");
            Assert.Contains(other.Settings, s => s.Key == "AnotherUnknown");

            // Total settings in output should equal input
            var totalOutput = result.Sum(c => c.Settings.Count);
            Assert.Equal(4, totalOutput);
        }

        /// <summary>
        /// Unit test: Category map references keys not in settings - those are simply skipped
        /// **Feature: external-ui-categories, Property 2: Categorization completeness and correctness**
        /// **Validates: Requirements 4.1**
        /// </summary>
        [Fact]
        [Trait("Feature", "external-ui-categories")]
        [Trait("Property", "2: Categorization completeness and correctness")]
        public void Property2_CategoryMapWithExtraKeys_SkipsNonExistentSettings()
        {
            var categoryMap = new Dictionary<string, List<string>>
            {
                { "System", new List<string> { "Setting1", "NonExistent1", "NonExistent2" } }
            };
            var settings = new List<TestSetting>
            {
                new() { Key = "Setting1" },
                new() { Key = "Setting2" }
            };

            var result = CategorizeSettings(categoryMap, settings);

            Assert.Equal(2, result.Count);

            var system = result.First(c => c.Name == "System");
            Assert.Single(system.Settings);
            Assert.Equal("Setting1", system.Settings[0].Key);

            var other = result.First(c => c.Name == "Other");
            Assert.Single(other.Settings);
            Assert.Equal("Setting2", other.Settings[0].Key);
        }

        /// <summary>
        /// Unit test: Single setting in single category
        /// **Feature: external-ui-categories, Property 2: Categorization completeness and correctness**
        /// **Validates: Requirements 4.1**
        /// </summary>
        [Fact]
        [Trait("Feature", "external-ui-categories")]
        [Trait("Property", "2: Categorization completeness and correctness")]
        public void Property2_SingleSettingSingleCategory_CorrectPlacement()
        {
            var categoryMap = new Dictionary<string, List<string>>
            {
                { "System", new List<string> { "OnlySetting" } }
            };
            var settings = new List<TestSetting>
            {
                new() { Key = "OnlySetting" }
            };

            var result = CategorizeSettings(categoryMap, settings);

            Assert.Single(result);
            Assert.Equal("System", result[0].Name);
            Assert.Single(result[0].Settings);
            Assert.Equal("OnlySetting", result[0].Settings[0].Key);
        }

        #endregion
    }
}
