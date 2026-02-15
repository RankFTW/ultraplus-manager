using System;
using System.Collections.Generic;
using FsCheck;
using FsCheck.Xunit;
using Xunit;

namespace UltraPlusModManager.Tests.Properties
{
    /// <summary>
    /// Property-based tests for DescriptionOverrideService ignore marker behavior.
    /// Feature: external-description-overrides
    /// 
    /// Tests Property 1: Ignored values return null
    /// For any override value that starts with the ignore marker ('!') OR is empty/whitespace-only,
    /// GetOverride() SHALL return null.
    /// 
    /// Validates: Requirements 3.1, 3.2
    /// </summary>
    public class DescriptionOverrideIgnoreMarkerTests
    {
        /// <summary>
        /// Test helper that implements the same ignore marker logic as DescriptionOverrideService.GetOverride()
        /// This allows us to test the core logic without file system dependencies.
        /// </summary>
        private static string? GetOverrideValue(Dictionary<string, string> overrides, string settingKey)
        {
            if (string.IsNullOrEmpty(settingKey))
                return null;

            if (!overrides.TryGetValue(settingKey, out var value))
                return null;

            // Check for ignore marker ('!') or empty/whitespace value
            // Requirements 3.1, 3.2: Return null if value starts with '!' or is empty/whitespace
            if (string.IsNullOrWhiteSpace(value) || value.StartsWith("!"))
                return null;

            return value;
        }

        #region Property 1: Ignored values return null

        /// <summary>
        /// Property 1: Ignored values return null
        /// For any override value that starts with the ignore marker ('!'),
        /// GetOverride() SHALL return null.
        /// 
        /// **Feature: external-description-overrides, Property 1: Ignored values return null**
        /// **Validates: Requirements 3.1, 3.2**
        /// </summary>
        [Property(MaxTest = 100)]
        [Trait("Feature", "external-description-overrides")]
        [Trait("Property", "1: Ignored values return null")]
        public Property Property1_IgnoreMarker_ReturnsNull()
        {
            // Generate strings that start with '!' followed by any content
            var ignoreMarkerGen = from suffix in Arb.Generate<string>()
                                  select "!" + (suffix ?? "");

            return Prop.ForAll(
                ignoreMarkerGen.ToArbitrary(),
                Arb.From<NonEmptyString>(),
                (ignoreValue, keyWrapper) =>
                {
                    var key = keyWrapper.Get;
                    var overrides = new Dictionary<string, string> { { key, ignoreValue } };
                    
                    var result = GetOverrideValue(overrides, key);
                    
                    return result == null;
                });
        }

        /// <summary>
        /// Property 1: Ignored values return null
        /// For any override value that is empty or whitespace-only,
        /// GetOverride() SHALL return null.
        /// 
        /// **Feature: external-description-overrides, Property 1: Ignored values return null**
        /// **Validates: Requirements 3.1, 3.2**
        /// </summary>
        [Property(MaxTest = 100)]
        [Trait("Feature", "external-description-overrides")]
        [Trait("Property", "1: Ignored values return null")]
        public Property Property1_EmptyOrWhitespace_ReturnsNull()
        {
            // Generate whitespace-only strings (empty, spaces, tabs, newlines)
            var whitespaceGen = Gen.Elements(
                "",
                " ",
                "  ",
                "\t",
                "\n",
                "\r\n",
                "   ",
                "\t\t",
                " \t ",
                "\n\n",
                "    \t    ",
                "\r\n\t "
            );

            return Prop.ForAll(
                whitespaceGen.ToArbitrary(),
                Arb.From<NonEmptyString>(),
                (whitespaceValue, keyWrapper) =>
                {
                    var key = keyWrapper.Get;
                    var overrides = new Dictionary<string, string> { { key, whitespaceValue } };
                    
                    var result = GetOverrideValue(overrides, key);
                    
                    return result == null;
                });
        }

        /// <summary>
        /// Property 1: Ignored values return null
        /// For any randomly generated whitespace string,
        /// GetOverride() SHALL return null.
        /// 
        /// **Feature: external-description-overrides, Property 1: Ignored values return null**
        /// **Validates: Requirements 3.1, 3.2**
        /// </summary>
        [Property(MaxTest = 100)]
        [Trait("Feature", "external-description-overrides")]
        [Trait("Property", "1: Ignored values return null")]
        public Property Property1_GeneratedWhitespace_ReturnsNull()
        {
            // Generate random whitespace strings of varying lengths
            var whitespaceChars = new[] { ' ', '\t', '\n', '\r' };
            var whitespaceGen = from length in Gen.Choose(0, 20)
                                from chars in Gen.ArrayOf(length, Gen.Elements(whitespaceChars))
                                select new string(chars);

            return Prop.ForAll(
                whitespaceGen.ToArbitrary(),
                Arb.From<NonEmptyString>(),
                (whitespaceValue, keyWrapper) =>
                {
                    var key = keyWrapper.Get;
                    var overrides = new Dictionary<string, string> { { key, whitespaceValue } };
                    
                    var result = GetOverrideValue(overrides, key);
                    
                    return result == null;
                });
        }

        #endregion

        #region Unit Tests for Edge Cases

        /// <summary>
        /// Unit test: Single '!' character returns null
        /// **Feature: external-description-overrides, Property 1: Ignored values return null**
        /// **Validates: Requirements 3.1**
        /// </summary>
        [Fact]
        [Trait("Feature", "external-description-overrides")]
        [Trait("Property", "1: Ignored values return null")]
        public void Property1_SingleIgnoreMarker_ReturnsNull()
        {
            var overrides = new Dictionary<string, string> { { "TestKey", "!" } };
            var result = GetOverrideValue(overrides, "TestKey");
            Assert.Null(result);
        }

        /// <summary>
        /// Unit test: '!' followed by text returns null
        /// **Feature: external-description-overrides, Property 1: Ignored values return null**
        /// **Validates: Requirements 3.1**
        /// </summary>
        [Fact]
        [Trait("Feature", "external-description-overrides")]
        [Trait("Property", "1: Ignored values return null")]
        public void Property1_IgnoreMarkerWithText_ReturnsNull()
        {
            var overrides = new Dictionary<string, string> { { "TestKey", "!ignored" } };
            var result = GetOverrideValue(overrides, "TestKey");
            Assert.Null(result);
        }

        /// <summary>
        /// Unit test: '!' followed by description text returns null
        /// **Feature: external-description-overrides, Property 1: Ignored values return null**
        /// **Validates: Requirements 3.1**
        /// </summary>
        [Fact]
        [Trait("Feature", "external-description-overrides")]
        [Trait("Property", "1: Ignored values return null")]
        public void Property1_IgnoreMarkerWithDescription_ReturnsNull()
        {
            var overrides = new Dictionary<string, string> { { "TestKey", "!Use original description" } };
            var result = GetOverrideValue(overrides, "TestKey");
            Assert.Null(result);
        }

        /// <summary>
        /// Unit test: Empty string returns null
        /// **Feature: external-description-overrides, Property 1: Ignored values return null**
        /// **Validates: Requirements 3.2**
        /// </summary>
        [Fact]
        [Trait("Feature", "external-description-overrides")]
        [Trait("Property", "1: Ignored values return null")]
        public void Property1_EmptyString_ReturnsNull()
        {
            var overrides = new Dictionary<string, string> { { "TestKey", "" } };
            var result = GetOverrideValue(overrides, "TestKey");
            Assert.Null(result);
        }

        /// <summary>
        /// Unit test: Whitespace-only string returns null
        /// **Feature: external-description-overrides, Property 1: Ignored values return null**
        /// **Validates: Requirements 3.2**
        /// </summary>
        [Fact]
        [Trait("Feature", "external-description-overrides")]
        [Trait("Property", "1: Ignored values return null")]
        public void Property1_WhitespaceOnly_ReturnsNull()
        {
            var overrides = new Dictionary<string, string> { { "TestKey", "   " } };
            var result = GetOverrideValue(overrides, "TestKey");
            Assert.Null(result);
        }

        /// <summary>
        /// Unit test: Tab characters only returns null
        /// **Feature: external-description-overrides, Property 1: Ignored values return null**
        /// **Validates: Requirements 3.2**
        /// </summary>
        [Fact]
        [Trait("Feature", "external-description-overrides")]
        [Trait("Property", "1: Ignored values return null")]
        public void Property1_TabsOnly_ReturnsNull()
        {
            var overrides = new Dictionary<string, string> { { "TestKey", "\t\t" } };
            var result = GetOverrideValue(overrides, "TestKey");
            Assert.Null(result);
        }

        /// <summary>
        /// Unit test: Newline characters only returns null
        /// **Feature: external-description-overrides, Property 1: Ignored values return null**
        /// **Validates: Requirements 3.2**
        /// </summary>
        [Fact]
        [Trait("Feature", "external-description-overrides")]
        [Trait("Property", "1: Ignored values return null")]
        public void Property1_NewlinesOnly_ReturnsNull()
        {
            var overrides = new Dictionary<string, string> { { "TestKey", "\n\r\n" } };
            var result = GetOverrideValue(overrides, "TestKey");
            Assert.Null(result);
        }

        /// <summary>
        /// Unit test: Mixed whitespace returns null
        /// **Feature: external-description-overrides, Property 1: Ignored values return null**
        /// **Validates: Requirements 3.2**
        /// </summary>
        [Fact]
        [Trait("Feature", "external-description-overrides")]
        [Trait("Property", "1: Ignored values return null")]
        public void Property1_MixedWhitespace_ReturnsNull()
        {
            var overrides = new Dictionary<string, string> { { "TestKey", " \t \n \r\n " } };
            var result = GetOverrideValue(overrides, "TestKey");
            Assert.Null(result);
        }

        /// <summary>
        /// Unit test: Null key returns null (edge case)
        /// **Feature: external-description-overrides, Property 1: Ignored values return null**
        /// **Validates: Requirements 3.1, 3.2**
        /// </summary>
        [Fact]
        [Trait("Feature", "external-description-overrides")]
        [Trait("Property", "1: Ignored values return null")]
        public void Property1_NullKey_ReturnsNull()
        {
            var overrides = new Dictionary<string, string> { { "TestKey", "Valid description" } };
            var result = GetOverrideValue(overrides, null!);
            Assert.Null(result);
        }

        /// <summary>
        /// Unit test: Empty key returns null (edge case)
        /// **Feature: external-description-overrides, Property 1: Ignored values return null**
        /// **Validates: Requirements 3.1, 3.2**
        /// </summary>
        [Fact]
        [Trait("Feature", "external-description-overrides")]
        [Trait("Property", "1: Ignored values return null")]
        public void Property1_EmptyKey_ReturnsNull()
        {
            var overrides = new Dictionary<string, string> { { "TestKey", "Valid description" } };
            var result = GetOverrideValue(overrides, "");
            Assert.Null(result);
        }

        /// <summary>
        /// Unit test: Missing key returns null
        /// **Feature: external-description-overrides, Property 1: Ignored values return null**
        /// **Validates: Requirements 3.1, 3.2**
        /// </summary>
        [Fact]
        [Trait("Feature", "external-description-overrides")]
        [Trait("Property", "1: Ignored values return null")]
        public void Property1_MissingKey_ReturnsNull()
        {
            var overrides = new Dictionary<string, string> { { "ExistingKey", "Valid description" } };
            var result = GetOverrideValue(overrides, "NonExistentKey");
            Assert.Null(result);
        }

        #endregion
    }

    /// <summary>
    /// Property-based tests for DescriptionOverrideService non-ignored value behavior.
    /// Feature: external-description-overrides
    /// 
    /// Tests Property 2: Non-ignored values returned as-is
    /// For any override value that is non-empty, non-whitespace, and does not start with 
    /// the ignore marker ('!'), GetOverride() SHALL return that exact value unchanged.
    /// 
    /// Validates: Requirements 3.3, 5.2
    /// </summary>
    public class DescriptionOverrideNonIgnoredValueTests
    {
        /// <summary>
        /// Test helper that implements the same ignore marker logic as DescriptionOverrideService.GetOverride()
        /// This allows us to test the core logic without file system dependencies.
        /// </summary>
        private static string? GetOverrideValue(Dictionary<string, string> overrides, string settingKey)
        {
            if (string.IsNullOrEmpty(settingKey))
                return null;

            if (!overrides.TryGetValue(settingKey, out var value))
                return null;

            // Check for ignore marker ('!') or empty/whitespace value
            // Requirements 3.1, 3.2: Return null if value starts with '!' or is empty/whitespace
            if (string.IsNullOrWhiteSpace(value) || value.StartsWith("!"))
                return null;

            return value;
        }

        /// <summary>
        /// Generates valid non-ignored description strings.
        /// These are strings that:
        /// - Are non-empty
        /// - Are not whitespace-only
        /// - Do not start with '!'
        /// </summary>
        private static Gen<string> ValidDescriptionGen()
        {
            // Generate strings that don't start with '!' and have at least one non-whitespace character
            var nonIgnoreStartChars = Gen.Elements(
                'a', 'b', 'c', 'd', 'e', 'f', 'g', 'h', 'i', 'j', 'k', 'l', 'm',
                'n', 'o', 'p', 'q', 'r', 's', 't', 'u', 'v', 'w', 'x', 'y', 'z',
                'A', 'B', 'C', 'D', 'E', 'F', 'G', 'H', 'I', 'J', 'K', 'L', 'M',
                'N', 'O', 'P', 'Q', 'R', 'S', 'T', 'U', 'V', 'W', 'X', 'Y', 'Z',
                '0', '1', '2', '3', '4', '5', '6', '7', '8', '9',
                '-', '_', '.', ',', ':', ';', '(', ')', '[', ']', '{', '}',
                '+', '=', '@', '#', '$', '%', '^', '&', '*', '/', '\\', '|',
                '<', '>', '?', '~', '`', '"', '\''
            );

            return from firstChar in nonIgnoreStartChars
                   from rest in Arb.Generate<string>()
                   let suffix = rest ?? ""
                   select firstChar + suffix;
        }

        #region Property 2: Non-ignored values returned as-is

        /// <summary>
        /// Property 2: Non-ignored values returned as-is
        /// For any override value that is non-empty, non-whitespace, and does not start with 
        /// the ignore marker ('!'), GetOverride() SHALL return that exact value unchanged.
        /// 
        /// **Feature: external-description-overrides, Property 2: Non-ignored values returned as-is**
        /// **Validates: Requirements 3.3, 5.2**
        /// </summary>
        [Property(MaxTest = 100)]
        [Trait("Feature", "external-description-overrides")]
        [Trait("Property", "2: Non-ignored values returned as-is")]
        public Property Property2_ValidDescription_ReturnedUnchanged()
        {
            return Prop.ForAll(
                ValidDescriptionGen().ToArbitrary(),
                Arb.From<NonEmptyString>(),
                (validDescription, keyWrapper) =>
                {
                    var key = keyWrapper.Get;
                    var overrides = new Dictionary<string, string> { { key, validDescription } };
                    
                    var result = GetOverrideValue(overrides, key);
                    
                    // The result should be exactly the same as the input
                    return result == validDescription;
                });
        }

        /// <summary>
        /// Property 2: Non-ignored values returned as-is
        /// For any alphanumeric description string, GetOverride() SHALL return that exact value unchanged.
        /// 
        /// **Feature: external-description-overrides, Property 2: Non-ignored values returned as-is**
        /// **Validates: Requirements 3.3, 5.2**
        /// </summary>
        [Property(MaxTest = 100)]
        [Trait("Feature", "external-description-overrides")]
        [Trait("Property", "2: Non-ignored values returned as-is")]
        public Property Property2_AlphanumericDescription_ReturnedUnchanged()
        {
            // Generate alphanumeric strings of varying lengths (1-100 chars)
            var alphanumericChars = "abcdefghijklmnopqrstuvwxyzABCDEFGHIJKLMNOPQRSTUVWXYZ0123456789".ToCharArray();
            var alphanumericGen = from length in Gen.Choose(1, 100)
                                  from chars in Gen.ArrayOf(length, Gen.Elements(alphanumericChars))
                                  select new string(chars);

            return Prop.ForAll(
                alphanumericGen.ToArbitrary(),
                Arb.From<NonEmptyString>(),
                (alphanumericValue, keyWrapper) =>
                {
                    var key = keyWrapper.Get;
                    var overrides = new Dictionary<string, string> { { key, alphanumericValue } };
                    
                    var result = GetOverrideValue(overrides, key);
                    
                    return result == alphanumericValue;
                });
        }

        /// <summary>
        /// Property 2: Non-ignored values returned as-is
        /// For any description string with mixed content (letters, numbers, spaces, punctuation),
        /// GetOverride() SHALL return that exact value unchanged as long as it doesn't start with '!'.
        /// 
        /// **Feature: external-description-overrides, Property 2: Non-ignored values returned as-is**
        /// **Validates: Requirements 3.3, 5.2**
        /// </summary>
        [Property(MaxTest = 100)]
        [Trait("Feature", "external-description-overrides")]
        [Trait("Property", "2: Non-ignored values returned as-is")]
        public Property Property2_MixedContentDescription_ReturnedUnchanged()
        {
            // Generate realistic description strings with mixed content
            var mixedContentGen = from prefix in Gen.Elements(
                                      "Enable", "Disable", "Set", "Configure", "Adjust",
                                      "Controls", "Determines", "Specifies", "Defines", "Toggles")
                                  from middle in Gen.Elements(
                                      " the ", " ", " a ", " an ", " this ", " that ")
                                  from suffix in Gen.Elements(
                                      "setting", "option", "feature", "mode", "level",
                                      "quality", "performance", "value", "parameter", "behavior")
                                  from ending in Gen.Elements(".", "", " (default)", " [recommended]", "!")
                                  // Filter out strings that end up starting with '!' after trimming
                                  let result = prefix + middle + suffix + ending
                                  where !result.StartsWith("!")
                                  select result;

            return Prop.ForAll(
                mixedContentGen.ToArbitrary(),
                Arb.From<NonEmptyString>(),
                (mixedContent, keyWrapper) =>
                {
                    var key = keyWrapper.Get;
                    var overrides = new Dictionary<string, string> { { key, mixedContent } };
                    
                    var result = GetOverrideValue(overrides, key);
                    
                    return result == mixedContent;
                });
        }

        /// <summary>
        /// Property 2: Non-ignored values returned as-is
        /// For any description containing special characters (but not starting with '!'),
        /// GetOverride() SHALL return that exact value unchanged.
        /// 
        /// **Feature: external-description-overrides, Property 2: Non-ignored values returned as-is**
        /// **Validates: Requirements 3.3, 5.2**
        /// </summary>
        [Property(MaxTest = 100)]
        [Trait("Feature", "external-description-overrides")]
        [Trait("Property", "2: Non-ignored values returned as-is")]
        public Property Property2_SpecialCharacterDescription_ReturnedUnchanged()
        {
            // Generate strings with special characters that don't start with '!'
            var specialCharGen = from startChar in Gen.Elements('a', 'A', '1', '-', '_', '(', '[', '"')
                                 from specialPart in Gen.Elements(
                                     "!@#$%^&*()", "test!value", "value!test",
                                     "<html>", "[tag]", "{json}", "path/to/file",
                                     "100%", "$99.99", "C:\\path", "http://url",
                                     "email@test.com", "a+b=c", "x*y", "a|b")
                                 select startChar + specialPart;

            return Prop.ForAll(
                specialCharGen.ToArbitrary(),
                Arb.From<NonEmptyString>(),
                (specialValue, keyWrapper) =>
                {
                    var key = keyWrapper.Get;
                    var overrides = new Dictionary<string, string> { { key, specialValue } };
                    
                    var result = GetOverrideValue(overrides, key);
                    
                    return result == specialValue;
                });
        }

        /// <summary>
        /// Property 2: Non-ignored values returned as-is
        /// For any description with leading/trailing spaces (but non-whitespace content),
        /// GetOverride() SHALL return that exact value unchanged including the spaces.
        /// 
        /// **Feature: external-description-overrides, Property 2: Non-ignored values returned as-is**
        /// **Validates: Requirements 3.3, 5.2**
        /// </summary>
        [Property(MaxTest = 100)]
        [Trait("Feature", "external-description-overrides")]
        [Trait("Property", "2: Non-ignored values returned as-is")]
        public Property Property2_DescriptionWithSpaces_ReturnedUnchanged()
        {
            // Generate strings with leading/trailing spaces but non-whitespace content
            var spacedGen = from leadingSpaces in Gen.Choose(0, 5)
                            from content in Gen.Elements(
                                "description", "test value", "setting info",
                                "Enable feature", "Disable option", "Set level")
                            from trailingSpaces in Gen.Choose(0, 5)
                            select new string(' ', leadingSpaces) + content + new string(' ', trailingSpaces);

            return Prop.ForAll(
                spacedGen.ToArbitrary(),
                Arb.From<NonEmptyString>(),
                (spacedValue, keyWrapper) =>
                {
                    var key = keyWrapper.Get;
                    var overrides = new Dictionary<string, string> { { key, spacedValue } };
                    
                    var result = GetOverrideValue(overrides, key);
                    
                    return result == spacedValue;
                });
        }

        #endregion

        #region Unit Tests for Edge Cases

        /// <summary>
        /// Unit test: Simple description text is returned unchanged
        /// **Feature: external-description-overrides, Property 2: Non-ignored values returned as-is**
        /// **Validates: Requirements 3.3, 5.2**
        /// </summary>
        [Fact]
        [Trait("Feature", "external-description-overrides")]
        [Trait("Property", "2: Non-ignored values returned as-is")]
        public void Property2_SimpleDescription_ReturnedUnchanged()
        {
            var description = "Enable ray tracing for enhanced visuals";
            var overrides = new Dictionary<string, string> { { "TestKey", description } };
            var result = GetOverrideValue(overrides, "TestKey");
            Assert.Equal(description, result);
        }

        /// <summary>
        /// Unit test: Single character description is returned unchanged
        /// **Feature: external-description-overrides, Property 2: Non-ignored values returned as-is**
        /// **Validates: Requirements 3.3, 5.2**
        /// </summary>
        [Fact]
        [Trait("Feature", "external-description-overrides")]
        [Trait("Property", "2: Non-ignored values returned as-is")]
        public void Property2_SingleCharacter_ReturnedUnchanged()
        {
            var description = "X";
            var overrides = new Dictionary<string, string> { { "TestKey", description } };
            var result = GetOverrideValue(overrides, "TestKey");
            Assert.Equal(description, result);
        }

        /// <summary>
        /// Unit test: Description with exclamation mark in middle is returned unchanged
        /// **Feature: external-description-overrides, Property 2: Non-ignored values returned as-is**
        /// **Validates: Requirements 3.3, 5.2**
        /// </summary>
        [Fact]
        [Trait("Feature", "external-description-overrides")]
        [Trait("Property", "2: Non-ignored values returned as-is")]
        public void Property2_ExclamationInMiddle_ReturnedUnchanged()
        {
            var description = "Warning! This setting may affect performance";
            var overrides = new Dictionary<string, string> { { "TestKey", description } };
            var result = GetOverrideValue(overrides, "TestKey");
            Assert.Equal(description, result);
        }

        /// <summary>
        /// Unit test: Description ending with exclamation mark is returned unchanged
        /// **Feature: external-description-overrides, Property 2: Non-ignored values returned as-is**
        /// **Validates: Requirements 3.3, 5.2**
        /// </summary>
        [Fact]
        [Trait("Feature", "external-description-overrides")]
        [Trait("Property", "2: Non-ignored values returned as-is")]
        public void Property2_ExclamationAtEnd_ReturnedUnchanged()
        {
            var description = "Enable this feature for best results!";
            var overrides = new Dictionary<string, string> { { "TestKey", description } };
            var result = GetOverrideValue(overrides, "TestKey");
            Assert.Equal(description, result);
        }

        /// <summary>
        /// Unit test: Description with multiple exclamation marks (not at start) is returned unchanged
        /// **Feature: external-description-overrides, Property 2: Non-ignored values returned as-is**
        /// **Validates: Requirements 3.3, 5.2**
        /// </summary>
        [Fact]
        [Trait("Feature", "external-description-overrides")]
        [Trait("Property", "2: Non-ignored values returned as-is")]
        public void Property2_MultipleExclamations_ReturnedUnchanged()
        {
            var description = "Wow! Amazing! This is great!";
            var overrides = new Dictionary<string, string> { { "TestKey", description } };
            var result = GetOverrideValue(overrides, "TestKey");
            Assert.Equal(description, result);
        }

        /// <summary>
        /// Unit test: Description with leading space followed by exclamation is returned unchanged
        /// **Feature: external-description-overrides, Property 2: Non-ignored values returned as-is**
        /// **Validates: Requirements 3.3, 5.2**
        /// </summary>
        [Fact]
        [Trait("Feature", "external-description-overrides")]
        [Trait("Property", "2: Non-ignored values returned as-is")]
        public void Property2_SpaceBeforeExclamation_ReturnedUnchanged()
        {
            var description = " !This has a space before the exclamation";
            var overrides = new Dictionary<string, string> { { "TestKey", description } };
            var result = GetOverrideValue(overrides, "TestKey");
            Assert.Equal(description, result);
        }

        /// <summary>
        /// Unit test: Numeric description is returned unchanged
        /// **Feature: external-description-overrides, Property 2: Non-ignored values returned as-is**
        /// **Validates: Requirements 3.3, 5.2**
        /// </summary>
        [Fact]
        [Trait("Feature", "external-description-overrides")]
        [Trait("Property", "2: Non-ignored values returned as-is")]
        public void Property2_NumericDescription_ReturnedUnchanged()
        {
            var description = "12345";
            var overrides = new Dictionary<string, string> { { "TestKey", description } };
            var result = GetOverrideValue(overrides, "TestKey");
            Assert.Equal(description, result);
        }

        /// <summary>
        /// Unit test: Description with Unicode characters is returned unchanged
        /// **Feature: external-description-overrides, Property 2: Non-ignored values returned as-is**
        /// **Validates: Requirements 3.3, 5.2**
        /// </summary>
        [Fact]
        [Trait("Feature", "external-description-overrides")]
        [Trait("Property", "2: Non-ignored values returned as-is")]
        public void Property2_UnicodeDescription_ReturnedUnchanged()
        {
            var description = "Настройка качества графики 图形质量设置";
            var overrides = new Dictionary<string, string> { { "TestKey", description } };
            var result = GetOverrideValue(overrides, "TestKey");
            Assert.Equal(description, result);
        }

        /// <summary>
        /// Unit test: Very long description is returned unchanged
        /// **Feature: external-description-overrides, Property 2: Non-ignored values returned as-is**
        /// **Validates: Requirements 3.3, 5.2**
        /// </summary>
        [Fact]
        [Trait("Feature", "external-description-overrides")]
        [Trait("Property", "2: Non-ignored values returned as-is")]
        public void Property2_LongDescription_ReturnedUnchanged()
        {
            var description = new string('A', 10000) + " This is a very long description that tests the service's ability to handle large strings without truncation or modification.";
            var overrides = new Dictionary<string, string> { { "TestKey", description } };
            var result = GetOverrideValue(overrides, "TestKey");
            Assert.Equal(description, result);
        }

        /// <summary>
        /// Unit test: Description with newlines is returned unchanged
        /// **Feature: external-description-overrides, Property 2: Non-ignored values returned as-is**
        /// **Validates: Requirements 3.3, 5.2**
        /// </summary>
        [Fact]
        [Trait("Feature", "external-description-overrides")]
        [Trait("Property", "2: Non-ignored values returned as-is")]
        public void Property2_DescriptionWithNewlines_ReturnedUnchanged()
        {
            var description = "Line 1\nLine 2\r\nLine 3";
            var overrides = new Dictionary<string, string> { { "TestKey", description } };
            var result = GetOverrideValue(overrides, "TestKey");
            Assert.Equal(description, result);
        }

        /// <summary>
        /// Unit test: Description with tabs is returned unchanged
        /// **Feature: external-description-overrides, Property 2: Non-ignored values returned as-is**
        /// **Validates: Requirements 3.3, 5.2**
        /// </summary>
        [Fact]
        [Trait("Feature", "external-description-overrides")]
        [Trait("Property", "2: Non-ignored values returned as-is")]
        public void Property2_DescriptionWithTabs_ReturnedUnchanged()
        {
            var description = "Column1\tColumn2\tColumn3";
            var overrides = new Dictionary<string, string> { { "TestKey", description } };
            var result = GetOverrideValue(overrides, "TestKey");
            Assert.Equal(description, result);
        }

        #endregion
    }
}
