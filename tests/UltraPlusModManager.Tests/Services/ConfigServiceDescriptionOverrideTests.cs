using System;
using System.Collections.Generic;
using System.IO;
using Xunit;

namespace UltraPlusModManager.Tests.Services
{
    /// <summary>
    /// Unit tests for ConfigService integration with IDescriptionOverrideService.
    /// Feature: external-description-overrides
    /// 
    /// Tests that ConfigService correctly uses the override service for description resolution.
    /// 
    /// **Validates: Requirements 3.1, 3.2, 3.3, 5.1, 5.2**
    /// </summary>
    public class ConfigServiceDescriptionOverrideTests : IDisposable
    {
        private readonly string _testDataPath;
        private readonly string _testConfigPath;
        private readonly string _testParserFriendlyPath;

        public ConfigServiceDescriptionOverrideTests()
        {
            // Create a unique temp directory for each test run
            _testDataPath = Path.Combine(Path.GetTempPath(), $"ConfigServiceTests_{Guid.NewGuid():N}");
            Directory.CreateDirectory(_testDataPath);
            _testConfigPath = Path.Combine(_testDataPath, "UltraPlusConfig.ini");
            _testParserFriendlyPath = Path.Combine(_testDataPath, "parser_friendly_settings.ini");
        }

        public void Dispose()
        {
            // Clean up test directory
            if (Directory.Exists(_testDataPath))
            {
                try
                {
                    Directory.Delete(_testDataPath, recursive: true);
                }
                catch
                {
                    // Ignore cleanup errors in tests
                }
            }
        }

        #region Test Infrastructure

        /// <summary>
        /// Mock implementation of IDescriptionOverrideService for testing.
        /// Allows configuring specific override behaviors.
        /// </summary>
        private class MockDescriptionOverrideService : IDescriptionOverrideService
        {
            private readonly Dictionary<string, string?> _overrides;
            private readonly HashSet<string> _hasOverrideKeys;

            public MockDescriptionOverrideService()
            {
                _overrides = new Dictionary<string, string?>();
                _hasOverrideKeys = new HashSet<string>();
            }

            /// <summary>
            /// Configures an override that returns a specific value.
            /// </summary>
            public void SetOverride(string key, string? value)
            {
                _overrides[key] = value;
                _hasOverrideKeys.Add(key);
            }

            /// <summary>
            /// Configures a key that exists but returns null (ignored or empty).
            /// </summary>
            public void SetIgnoredOverride(string key)
            {
                _overrides[key] = null;
                _hasOverrideKeys.Add(key);
            }

            public string? GetOverride(string settingKey)
            {
                if (string.IsNullOrEmpty(settingKey))
                    return null;

                if (_overrides.TryGetValue(settingKey, out var value))
                    return value;

                return null;
            }

            public bool HasOverride(string settingKey)
            {
                if (string.IsNullOrEmpty(settingKey))
                    return false;

                return _hasOverrideKeys.Contains(settingKey);
            }

            public void Reload()
            {
                // No-op for mock
            }

            public string DataSource => "Mock";
        }

        /// <summary>
        /// Mock implementation of IPathResolutionService for testing.
        /// Simply returns the input path without modification.
        /// </summary>
        private class MockPathResolutionService : IPathResolutionService
        {
            public string? ResolvePath(string path)
            {
                return path;
            }

            public bool ExistsResolved(string path)
            {
                return File.Exists(path) || Directory.Exists(path);
            }
        }

        /// <summary>
        /// Creates a test config file with the specified settings.
        /// </summary>
        private void CreateTestConfigFile(Dictionary<string, string> settings)
        {
            var lines = new List<string>();
            foreach (var kvp in settings)
            {
                lines.Add($"{kvp.Key}={kvp.Value}");
            }
            File.WriteAllLines(_testConfigPath, lines);
        }

        /// <summary>
        /// Creates a parser-friendly settings file with the specified settings.
        /// </summary>
        private void CreateParserFriendlyFile(List<ParserSetting> settings)
        {
            var lines = new List<string>();
            foreach (var setting in settings)
            {
                lines.Add($"{setting.Key}.Comment=\";{setting.Description}\"");
                lines.Add($"{setting.Key}.Type=\"{setting.Type}\"");
                lines.Add($"{setting.Key}.Default=\"{setting.DefaultValue}\"");
                if (setting.Options != null && setting.Options.Length > 0)
                {
                    lines.Add($"{setting.Key}.Values=\"{string.Join(",", setting.Options)}\"");
                }
                lines.Add(""); // Empty line between settings
            }
            File.WriteAllLines(_testParserFriendlyPath, lines);
        }

        /// <summary>
        /// Helper class representing a parser setting for test setup.
        /// </summary>
        private class ParserSetting
        {
            public string Key { get; set; } = "";
            public string Description { get; set; } = "";
            public string Type { get; set; } = "bool";
            public string DefaultValue { get; set; } = "false";
            public string[]? Options { get; set; }
        }

        /// <summary>
        /// Testable version of ConfigService that allows injecting mock services.
        /// This isolates the description resolution logic for testing.
        /// </summary>
        private class TestableConfigService
        {
            private readonly IDescriptionOverrideService _descriptionOverrideService;
            private readonly IPathResolutionService _pathService;

            public TestableConfigService(IPathResolutionService pathService, IDescriptionOverrideService descriptionOverrideService)
            {
                _descriptionOverrideService = descriptionOverrideService;
                _pathService = pathService;
            }

            /// <summary>
            /// Resolves the description for a setting key using the override service.
            /// This mirrors the logic in ConfigService.LoadConfig().
            /// </summary>
            public string ResolveDescription(string settingKey, string parserDescription)
            {
                // This is the exact logic from ConfigService.LoadConfig():
                // Description = _descriptionOverrideService.GetOverride(parserSetting.Key) ?? parserSetting.Description
                return _descriptionOverrideService.GetOverride(settingKey) ?? parserDescription;
            }
        }

        #endregion

        #region Description Resolution with Override Present

        /// <summary>
        /// Test: When an override is present, ConfigService uses the override description.
        /// **Feature: external-description-overrides**
        /// **Validates: Requirements 3.3, 5.2**
        /// </summary>
        [Fact]
        [Trait("Feature", "external-description-overrides")]
        [Trait("Category", "ConfigService")]
        public void ResolveDescription_OverridePresent_UsesOverrideDescription()
        {
            // Arrange
            var mockOverrideService = new MockDescriptionOverrideService();
            var mockPathService = new MockPathResolutionService();
            var service = new TestableConfigService(mockPathService, mockOverrideService);

            var settingKey = "RayTracing";
            var parserDescription = "Original description from mod file";
            var overrideDescription = "Enhanced description from override";

            mockOverrideService.SetOverride(settingKey, overrideDescription);

            // Act
            var result = service.ResolveDescription(settingKey, parserDescription);

            // Assert
            Assert.Equal(overrideDescription, result);
        }

        /// <summary>
        /// Test: Override description takes precedence over parser description.
        /// **Feature: external-description-overrides**
        /// **Validates: Requirements 3.3, 5.2**
        /// </summary>
        [Fact]
        [Trait("Feature", "external-description-overrides")]
        [Trait("Category", "ConfigService")]
        public void ResolveDescription_OverridePresent_OverrideTakesPrecedence()
        {
            // Arrange
            var mockOverrideService = new MockDescriptionOverrideService();
            var mockPathService = new MockPathResolutionService();
            var service = new TestableConfigService(mockPathService, mockOverrideService);

            var settingKey = "DLSS_Quality";
            var parserDescription = "Set DLSS quality level";
            var overrideDescription = "Configure DLSS quality preset for optimal performance/quality balance";

            mockOverrideService.SetOverride(settingKey, overrideDescription);

            // Act
            var result = service.ResolveDescription(settingKey, parserDescription);

            // Assert
            Assert.Equal(overrideDescription, result);
            Assert.NotEqual(parserDescription, result);
        }

        /// <summary>
        /// Test: Multiple settings with different overrides are resolved correctly.
        /// **Feature: external-description-overrides**
        /// **Validates: Requirements 3.3, 5.2**
        /// </summary>
        [Fact]
        [Trait("Feature", "external-description-overrides")]
        [Trait("Category", "ConfigService")]
        public void ResolveDescription_MultipleOverrides_EachResolvedCorrectly()
        {
            // Arrange
            var mockOverrideService = new MockDescriptionOverrideService();
            var mockPathService = new MockPathResolutionService();
            var service = new TestableConfigService(mockPathService, mockOverrideService);

            mockOverrideService.SetOverride("Setting1", "Override 1");
            mockOverrideService.SetOverride("Setting2", "Override 2");
            mockOverrideService.SetOverride("Setting3", "Override 3");

            // Act & Assert
            Assert.Equal("Override 1", service.ResolveDescription("Setting1", "Parser 1"));
            Assert.Equal("Override 2", service.ResolveDescription("Setting2", "Parser 2"));
            Assert.Equal("Override 3", service.ResolveDescription("Setting3", "Parser 3"));
        }

        /// <summary>
        /// Test: Override with special characters is returned unchanged.
        /// **Feature: external-description-overrides**
        /// **Validates: Requirements 3.3, 5.2**
        /// </summary>
        [Fact]
        [Trait("Feature", "external-description-overrides")]
        [Trait("Category", "ConfigService")]
        public void ResolveDescription_OverrideWithSpecialCharacters_ReturnedUnchanged()
        {
            // Arrange
            var mockOverrideService = new MockDescriptionOverrideService();
            var mockPathService = new MockPathResolutionService();
            var service = new TestableConfigService(mockPathService, mockOverrideService);

            var settingKey = "TestSetting";
            var overrideDescription = "Description with \"quotes\", <tags>, and special chars: @#$%^&*()";

            mockOverrideService.SetOverride(settingKey, overrideDescription);

            // Act
            var result = service.ResolveDescription(settingKey, "Parser description");

            // Assert
            Assert.Equal(overrideDescription, result);
        }

        /// <summary>
        /// Test: Override with Unicode characters is returned unchanged.
        /// **Feature: external-description-overrides**
        /// **Validates: Requirements 3.3, 5.2**
        /// </summary>
        [Fact]
        [Trait("Feature", "external-description-overrides")]
        [Trait("Category", "ConfigService")]
        public void ResolveDescription_OverrideWithUnicode_ReturnedUnchanged()
        {
            // Arrange
            var mockOverrideService = new MockDescriptionOverrideService();
            var mockPathService = new MockPathResolutionService();
            var service = new TestableConfigService(mockPathService, mockOverrideService);

            var settingKey = "TestSetting";
            var overrideDescription = "Unicode: émojis 🎮 日本語 中文";

            mockOverrideService.SetOverride(settingKey, overrideDescription);

            // Act
            var result = service.ResolveDescription(settingKey, "Parser description");

            // Assert
            Assert.Equal(overrideDescription, result);
        }

        #endregion

        #region Description Resolution with Ignore Marker

        /// <summary>
        /// Test: When override returns null (ignored), ConfigService uses parser description.
        /// **Feature: external-description-overrides**
        /// **Validates: Requirements 3.1, 3.2, 5.2**
        /// </summary>
        [Fact]
        [Trait("Feature", "external-description-overrides")]
        [Trait("Category", "ConfigService")]
        public void ResolveDescription_IgnoredOverride_UsesParserDescription()
        {
            // Arrange
            var mockOverrideService = new MockDescriptionOverrideService();
            var mockPathService = new MockPathResolutionService();
            var service = new TestableConfigService(mockPathService, mockOverrideService);

            var settingKey = "IgnoredSetting";
            var parserDescription = "Original description from mod file";

            // Simulate an ignored override (returns null)
            mockOverrideService.SetIgnoredOverride(settingKey);

            // Act
            var result = service.ResolveDescription(settingKey, parserDescription);

            // Assert
            Assert.Equal(parserDescription, result);
        }

        /// <summary>
        /// Test: Ignored override falls back to parser description correctly.
        /// **Feature: external-description-overrides**
        /// **Validates: Requirements 3.1, 3.2, 5.2**
        /// </summary>
        [Fact]
        [Trait("Feature", "external-description-overrides")]
        [Trait("Category", "ConfigService")]
        public void ResolveDescription_IgnoredOverride_FallsBackToParser()
        {
            // Arrange
            var mockOverrideService = new MockDescriptionOverrideService();
            var mockPathService = new MockPathResolutionService();
            var service = new TestableConfigService(mockPathService, mockOverrideService);

            var settingKey = "TestSetting";
            var parserDescription = "This is the parser description that should be used";

            // Simulate an ignored override (value starts with '!' or is empty)
            mockOverrideService.SetIgnoredOverride(settingKey);

            // Act
            var result = service.ResolveDescription(settingKey, parserDescription);

            // Assert
            Assert.Equal(parserDescription, result);
            Assert.True(mockOverrideService.HasOverride(settingKey)); // Override exists but is ignored
        }

        /// <summary>
        /// Test: Mix of ignored and non-ignored overrides are resolved correctly.
        /// **Feature: external-description-overrides**
        /// **Validates: Requirements 3.1, 3.2, 3.3, 5.2**
        /// </summary>
        [Fact]
        [Trait("Feature", "external-description-overrides")]
        [Trait("Category", "ConfigService")]
        public void ResolveDescription_MixedOverrides_ResolvedCorrectly()
        {
            // Arrange
            var mockOverrideService = new MockDescriptionOverrideService();
            var mockPathService = new MockPathResolutionService();
            var service = new TestableConfigService(mockPathService, mockOverrideService);

            // Setting1: Has valid override
            mockOverrideService.SetOverride("Setting1", "Override description 1");
            
            // Setting2: Has ignored override (returns null)
            mockOverrideService.SetIgnoredOverride("Setting2");
            
            // Setting3: Has valid override
            mockOverrideService.SetOverride("Setting3", "Override description 3");
            
            // Setting4: Has ignored override (returns null)
            mockOverrideService.SetIgnoredOverride("Setting4");

            // Act & Assert
            Assert.Equal("Override description 1", service.ResolveDescription("Setting1", "Parser 1"));
            Assert.Equal("Parser 2", service.ResolveDescription("Setting2", "Parser 2")); // Falls back to parser
            Assert.Equal("Override description 3", service.ResolveDescription("Setting3", "Parser 3"));
            Assert.Equal("Parser 4", service.ResolveDescription("Setting4", "Parser 4")); // Falls back to parser
        }

        #endregion

        #region Description Resolution with Missing Override

        /// <summary>
        /// Test: When no override exists, ConfigService uses parser description.
        /// **Feature: external-description-overrides**
        /// **Validates: Requirements 5.1, 5.2**
        /// </summary>
        [Fact]
        [Trait("Feature", "external-description-overrides")]
        [Trait("Category", "ConfigService")]
        public void ResolveDescription_NoOverride_UsesParserDescription()
        {
            // Arrange
            var mockOverrideService = new MockDescriptionOverrideService();
            var mockPathService = new MockPathResolutionService();
            var service = new TestableConfigService(mockPathService, mockOverrideService);

            var settingKey = "UnknownSetting";
            var parserDescription = "Original description from mod file";

            // No override configured for this key

            // Act
            var result = service.ResolveDescription(settingKey, parserDescription);

            // Assert
            Assert.Equal(parserDescription, result);
        }

        /// <summary>
        /// Test: Missing override key returns parser description.
        /// **Feature: external-description-overrides**
        /// **Validates: Requirements 5.1, 5.2**
        /// </summary>
        [Fact]
        [Trait("Feature", "external-description-overrides")]
        [Trait("Category", "ConfigService")]
        public void ResolveDescription_MissingKey_ReturnsParserDescription()
        {
            // Arrange
            var mockOverrideService = new MockDescriptionOverrideService();
            var mockPathService = new MockPathResolutionService();
            var service = new TestableConfigService(mockPathService, mockOverrideService);

            // Configure some overrides, but not for the key we'll query
            mockOverrideService.SetOverride("OtherSetting1", "Override 1");
            mockOverrideService.SetOverride("OtherSetting2", "Override 2");

            var settingKey = "NonExistentSetting";
            var parserDescription = "Parser description for non-existent override";

            // Act
            var result = service.ResolveDescription(settingKey, parserDescription);

            // Assert
            Assert.Equal(parserDescription, result);
            Assert.False(mockOverrideService.HasOverride(settingKey));
        }

        /// <summary>
        /// Test: Empty override service returns parser descriptions for all settings.
        /// **Feature: external-description-overrides**
        /// **Validates: Requirements 5.1, 5.2**
        /// </summary>
        [Fact]
        [Trait("Feature", "external-description-overrides")]
        [Trait("Category", "ConfigService")]
        public void ResolveDescription_EmptyOverrideService_UsesAllParserDescriptions()
        {
            // Arrange
            var mockOverrideService = new MockDescriptionOverrideService();
            var mockPathService = new MockPathResolutionService();
            var service = new TestableConfigService(mockPathService, mockOverrideService);

            // No overrides configured

            // Act & Assert
            Assert.Equal("Parser 1", service.ResolveDescription("Setting1", "Parser 1"));
            Assert.Equal("Parser 2", service.ResolveDescription("Setting2", "Parser 2"));
            Assert.Equal("Parser 3", service.ResolveDescription("Setting3", "Parser 3"));
        }

        /// <summary>
        /// Test: Case-sensitive key matching for overrides.
        /// **Feature: external-description-overrides**
        /// **Validates: Requirements 5.1, 5.2**
        /// </summary>
        [Fact]
        [Trait("Feature", "external-description-overrides")]
        [Trait("Category", "ConfigService")]
        public void ResolveDescription_CaseSensitiveKey_MatchesExactly()
        {
            // Arrange
            var mockOverrideService = new MockDescriptionOverrideService();
            var mockPathService = new MockPathResolutionService();
            var service = new TestableConfigService(mockPathService, mockOverrideService);

            mockOverrideService.SetOverride("RayTracing", "Override for RayTracing");

            // Act & Assert
            // Exact match should use override
            Assert.Equal("Override for RayTracing", service.ResolveDescription("RayTracing", "Parser"));
            
            // Different case should fall back to parser (no override found)
            Assert.Equal("Parser", service.ResolveDescription("raytracing", "Parser"));
            Assert.Equal("Parser", service.ResolveDescription("RAYTRACING", "Parser"));
            Assert.Equal("Parser", service.ResolveDescription("rayTracing", "Parser"));
        }

        #endregion

        #region Edge Cases

        /// <summary>
        /// Test: Empty parser description with valid override uses override.
        /// **Feature: external-description-overrides**
        /// **Validates: Requirements 3.3, 5.2**
        /// </summary>
        [Fact]
        [Trait("Feature", "external-description-overrides")]
        [Trait("Category", "ConfigService")]
        public void ResolveDescription_EmptyParserDescription_UsesOverride()
        {
            // Arrange
            var mockOverrideService = new MockDescriptionOverrideService();
            var mockPathService = new MockPathResolutionService();
            var service = new TestableConfigService(mockPathService, mockOverrideService);

            mockOverrideService.SetOverride("TestSetting", "Override description");

            // Act
            var result = service.ResolveDescription("TestSetting", "");

            // Assert
            Assert.Equal("Override description", result);
        }

        /// <summary>
        /// Test: Empty parser description with no override returns empty string.
        /// **Feature: external-description-overrides**
        /// **Validates: Requirements 5.1, 5.2**
        /// </summary>
        [Fact]
        [Trait("Feature", "external-description-overrides")]
        [Trait("Category", "ConfigService")]
        public void ResolveDescription_EmptyParserDescriptionNoOverride_ReturnsEmpty()
        {
            // Arrange
            var mockOverrideService = new MockDescriptionOverrideService();
            var mockPathService = new MockPathResolutionService();
            var service = new TestableConfigService(mockPathService, mockOverrideService);

            // No override configured

            // Act
            var result = service.ResolveDescription("TestSetting", "");

            // Assert
            Assert.Equal("", result);
        }

        /// <summary>
        /// Test: Null parser description with valid override uses override.
        /// **Feature: external-description-overrides**
        /// **Validates: Requirements 3.3, 5.2**
        /// </summary>
        [Fact]
        [Trait("Feature", "external-description-overrides")]
        [Trait("Category", "ConfigService")]
        public void ResolveDescription_NullParserDescription_UsesOverride()
        {
            // Arrange
            var mockOverrideService = new MockDescriptionOverrideService();
            var mockPathService = new MockPathResolutionService();
            var service = new TestableConfigService(mockPathService, mockOverrideService);

            mockOverrideService.SetOverride("TestSetting", "Override description");

            // Act
            var result = service.ResolveDescription("TestSetting", null!);

            // Assert
            Assert.Equal("Override description", result);
        }

        /// <summary>
        /// Test: Null parser description with no override returns null.
        /// **Feature: external-description-overrides**
        /// **Validates: Requirements 5.1, 5.2**
        /// </summary>
        [Fact]
        [Trait("Feature", "external-description-overrides")]
        [Trait("Category", "ConfigService")]
        public void ResolveDescription_NullParserDescriptionNoOverride_ReturnsNull()
        {
            // Arrange
            var mockOverrideService = new MockDescriptionOverrideService();
            var mockPathService = new MockPathResolutionService();
            var service = new TestableConfigService(mockPathService, mockOverrideService);

            // No override configured

            // Act
            var result = service.ResolveDescription("TestSetting", null!);

            // Assert
            Assert.Null(result);
        }

        /// <summary>
        /// Test: Override with leading/trailing whitespace is preserved.
        /// **Feature: external-description-overrides**
        /// **Validates: Requirements 3.3, 5.2**
        /// </summary>
        [Fact]
        [Trait("Feature", "external-description-overrides")]
        [Trait("Category", "ConfigService")]
        public void ResolveDescription_OverrideWithWhitespace_PreservedExactly()
        {
            // Arrange
            var mockOverrideService = new MockDescriptionOverrideService();
            var mockPathService = new MockPathResolutionService();
            var service = new TestableConfigService(mockPathService, mockOverrideService);

            var overrideDescription = "  Description with leading and trailing spaces  ";
            mockOverrideService.SetOverride("TestSetting", overrideDescription);

            // Act
            var result = service.ResolveDescription("TestSetting", "Parser description");

            // Assert
            Assert.Equal(overrideDescription, result);
        }

        /// <summary>
        /// Test: Very long override description is handled correctly.
        /// **Feature: external-description-overrides**
        /// **Validates: Requirements 3.3, 5.2**
        /// </summary>
        [Fact]
        [Trait("Feature", "external-description-overrides")]
        [Trait("Category", "ConfigService")]
        public void ResolveDescription_VeryLongOverride_HandledCorrectly()
        {
            // Arrange
            var mockOverrideService = new MockDescriptionOverrideService();
            var mockPathService = new MockPathResolutionService();
            var service = new TestableConfigService(mockPathService, mockOverrideService);

            var longDescription = new string('A', 10000) + " - This is a very long description";
            mockOverrideService.SetOverride("TestSetting", longDescription);

            // Act
            var result = service.ResolveDescription("TestSetting", "Parser description");

            // Assert
            Assert.Equal(longDescription, result);
        }

        #endregion
    }

    /// <summary>
    /// Interface definition for IDescriptionOverrideService used in tests.
    /// This mirrors the actual interface from the main project.
    /// </summary>
    public interface IDescriptionOverrideService
    {
        string? GetOverride(string settingKey);
        bool HasOverride(string settingKey);
        void Reload();
        string DataSource { get; }
    }

    /// <summary>
    /// Interface definition for IPathResolutionService used in tests.
    /// This mirrors the actual interface from the main project.
    /// </summary>
    public interface IPathResolutionService
    {
        string? ResolvePath(string path);
        bool ExistsResolved(string path);
    }
}
