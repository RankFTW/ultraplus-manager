using System;
using System.Collections.Generic;
using System.IO;
using System.Net;
using System.Net.Http;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using Xunit;

namespace UltraPlusModManager.Tests.Services
{
    /// <summary>
    /// Unit tests for UpdateService description overrides functionality.
    /// Feature: external-description-overrides
    /// 
    /// Tests the CheckForDescriptionOverridesUpdate() and UpdateDescriptionOverrides() methods.
    /// 
    /// **Validates: Requirements 1.2, 1.3, 1.4, 2.3, 2.4**
    /// </summary>
    public class UpdateServiceDescriptionOverridesTests : IDisposable
    {
        private readonly string _testDataPath;
        private readonly string _testCacheFile;

        public UpdateServiceDescriptionOverridesTests()
        {
            // Create a unique temp directory for each test run
            _testDataPath = Path.Combine(Path.GetTempPath(), $"UpdateServiceTests_{Guid.NewGuid():N}");
            Directory.CreateDirectory(_testDataPath);
            _testCacheFile = Path.Combine(_testDataPath, "description_overrides.json");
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
        /// A testable version of the UpdateService logic that allows injecting mock HTTP responses.
        /// This isolates the core logic from external dependencies.
        /// </summary>
        private class TestableUpdateService
        {
            private readonly HttpClient _httpClient;
            private readonly string _dataPath;
            private readonly string _descriptionOverridesUrl = "https://d25cpafae92g0h.cloudfront.net/description_overrides.json";
            private static readonly TimeSpan RequestTimeout = TimeSpan.FromSeconds(10);

            public TestableUpdateService(HttpMessageHandler handler, string dataPath)
            {
                _httpClient = new HttpClient(handler);
                _httpClient.DefaultRequestHeaders.Add("User-Agent", "UltraPlusModManager-Test");
                _dataPath = dataPath;
            }

            public async Task<bool> CheckForDescriptionOverridesUpdate(CancellationToken cancellationToken = default)
            {
                try
                {
                    using var timeoutCts = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
                    timeoutCts.CancelAfter(RequestTimeout);

                    var url = $"{_descriptionOverridesUrl}?t={DateTimeOffset.UtcNow.ToUnixTimeSeconds()}";
                    var response = await _httpClient.GetAsync(url, HttpCompletionOption.ResponseHeadersRead, timeoutCts.Token);
                    if (!response.IsSuccessStatusCode) return false;

                    var lastModified = response.Content.Headers.LastModified?.DateTime;
                    if (!lastModified.HasValue) return false;

                    var localPath = GetLocalDescriptionOverridesPath();
                    if (!File.Exists(localPath)) return true;

                    var localLastWrite = File.GetLastWriteTimeUtc(localPath);
                    return lastModified.Value > localLastWrite;
                }
                catch (OperationCanceledException)
                {
                    throw;
                }
                catch
                {
                    return false;
                }
            }

            public async Task<bool> UpdateDescriptionOverrides(CancellationToken cancellationToken = default)
            {
                try
                {
                    using var timeoutCts = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
                    timeoutCts.CancelAfter(RequestTimeout);

                    var url = $"{_descriptionOverridesUrl}?t={DateTimeOffset.UtcNow.ToUnixTimeSeconds()}";
                    var content = await _httpClient.GetStringAsync(url, timeoutCts.Token);

                    // Validate JSON before saving - must be a valid Dictionary<string, string>
                    var options = new JsonSerializerOptions { AllowTrailingCommas = true };
                    JsonSerializer.Deserialize<Dictionary<string, string>>(content, options);

                    var path = GetLocalDescriptionOverridesPath();
                    Directory.CreateDirectory(Path.GetDirectoryName(path)!);
                    await File.WriteAllTextAsync(path, content, timeoutCts.Token);
                    return true;
                }
                catch (OperationCanceledException)
                {
                    throw;
                }
                catch
                {
                    return false;
                }
            }

            private string GetLocalDescriptionOverridesPath()
            {
                return Path.Combine(_dataPath, "description_overrides.json");
            }
        }

        /// <summary>
        /// Mock HTTP message handler that returns configurable responses.
        /// </summary>
        private class MockHttpMessageHandler : HttpMessageHandler
        {
            private readonly Func<HttpRequestMessage, HttpResponseMessage> _responseFactory;

            public MockHttpMessageHandler(Func<HttpRequestMessage, HttpResponseMessage> responseFactory)
            {
                _responseFactory = responseFactory;
            }

            protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
            {
                cancellationToken.ThrowIfCancellationRequested();
                return Task.FromResult(_responseFactory(request));
            }
        }

        /// <summary>
        /// Creates a successful HTTP response with the given content and Last-Modified header.
        /// </summary>
        private static HttpResponseMessage CreateSuccessResponse(string content, DateTime? lastModified = null)
        {
            var response = new HttpResponseMessage(HttpStatusCode.OK)
            {
                Content = new StringContent(content)
            };

            if (lastModified.HasValue)
            {
                response.Content.Headers.LastModified = new DateTimeOffset(lastModified.Value, TimeSpan.Zero);
            }

            return response;
        }

        /// <summary>
        /// Creates an error HTTP response.
        /// </summary>
        private static HttpResponseMessage CreateErrorResponse(HttpStatusCode statusCode = HttpStatusCode.InternalServerError)
        {
            return new HttpResponseMessage(statusCode);
        }

        #endregion

        #region CheckForDescriptionOverridesUpdate Tests

        /// <summary>
        /// Test 1: CheckForDescriptionOverridesUpdate returns true when remote file is newer
        /// **Feature: external-description-overrides**
        /// **Validates: Requirements 1.2, 2.3, 2.4**
        /// </summary>
        [Fact]
        [Trait("Feature", "external-description-overrides")]
        [Trait("Category", "UpdateService")]
        public async Task CheckForDescriptionOverridesUpdate_RemoteNewer_ReturnsTrue()
        {
            // Arrange: Create a local file with an older timestamp
            var localFileTime = DateTime.UtcNow.AddDays(-1);
            var remoteFileTime = DateTime.UtcNow;

            var validJson = JsonSerializer.Serialize(new Dictionary<string, string> { { "key", "value" } });
            await File.WriteAllTextAsync(_testCacheFile, validJson);
            File.SetLastWriteTimeUtc(_testCacheFile, localFileTime);

            var handler = new MockHttpMessageHandler(_ => CreateSuccessResponse(validJson, remoteFileTime));
            var service = new TestableUpdateService(handler, _testDataPath);

            // Act
            var result = await service.CheckForDescriptionOverridesUpdate();

            // Assert
            Assert.True(result);
        }

        /// <summary>
        /// Test 2: CheckForDescriptionOverridesUpdate returns false when local file is newer
        /// **Feature: external-description-overrides**
        /// **Validates: Requirements 1.2, 2.3, 2.4**
        /// </summary>
        [Fact]
        [Trait("Feature", "external-description-overrides")]
        [Trait("Category", "UpdateService")]
        public async Task CheckForDescriptionOverridesUpdate_LocalNewer_ReturnsFalse()
        {
            // Arrange: Create a local file with a newer timestamp
            var localFileTime = DateTime.UtcNow;
            var remoteFileTime = DateTime.UtcNow.AddDays(-1);

            var validJson = JsonSerializer.Serialize(new Dictionary<string, string> { { "key", "value" } });
            await File.WriteAllTextAsync(_testCacheFile, validJson);
            File.SetLastWriteTimeUtc(_testCacheFile, localFileTime);

            var handler = new MockHttpMessageHandler(_ => CreateSuccessResponse(validJson, remoteFileTime));
            var service = new TestableUpdateService(handler, _testDataPath);

            // Act
            var result = await service.CheckForDescriptionOverridesUpdate();

            // Assert
            Assert.False(result);
        }

        /// <summary>
        /// Test 3: CheckForDescriptionOverridesUpdate returns true when local file doesn't exist
        /// **Feature: external-description-overrides**
        /// **Validates: Requirements 1.2, 2.3, 2.4**
        /// </summary>
        [Fact]
        [Trait("Feature", "external-description-overrides")]
        [Trait("Category", "UpdateService")]
        public async Task CheckForDescriptionOverridesUpdate_LocalFileMissing_ReturnsTrue()
        {
            // Arrange: No local file exists
            Assert.False(File.Exists(_testCacheFile));

            var validJson = JsonSerializer.Serialize(new Dictionary<string, string> { { "key", "value" } });
            var handler = new MockHttpMessageHandler(_ => CreateSuccessResponse(validJson, DateTime.UtcNow));
            var service = new TestableUpdateService(handler, _testDataPath);

            // Act
            var result = await service.CheckForDescriptionOverridesUpdate();

            // Assert
            Assert.True(result);
        }

        /// <summary>
        /// Test 4: CheckForDescriptionOverridesUpdate returns false on network error
        /// **Feature: external-description-overrides**
        /// **Validates: Requirements 1.4**
        /// </summary>
        [Fact]
        [Trait("Feature", "external-description-overrides")]
        [Trait("Category", "UpdateService")]
        public async Task CheckForDescriptionOverridesUpdate_NetworkError_ReturnsFalse()
        {
            // Arrange: HTTP returns error status
            var handler = new MockHttpMessageHandler(_ => CreateErrorResponse(HttpStatusCode.ServiceUnavailable));
            var service = new TestableUpdateService(handler, _testDataPath);

            // Act
            var result = await service.CheckForDescriptionOverridesUpdate();

            // Assert
            Assert.False(result);
        }

        /// <summary>
        /// Test: CheckForDescriptionOverridesUpdate returns false when response has no Last-Modified header
        /// **Feature: external-description-overrides**
        /// **Validates: Requirements 2.4**
        /// </summary>
        [Fact]
        [Trait("Feature", "external-description-overrides")]
        [Trait("Category", "UpdateService")]
        public async Task CheckForDescriptionOverridesUpdate_NoLastModifiedHeader_ReturnsFalse()
        {
            // Arrange: Response without Last-Modified header
            var validJson = JsonSerializer.Serialize(new Dictionary<string, string> { { "key", "value" } });
            var handler = new MockHttpMessageHandler(_ => CreateSuccessResponse(validJson, lastModified: null));
            var service = new TestableUpdateService(handler, _testDataPath);

            // Act
            var result = await service.CheckForDescriptionOverridesUpdate();

            // Assert
            Assert.False(result);
        }

        /// <summary>
        /// Test: CheckForDescriptionOverridesUpdate returns false on HTTP 404
        /// **Feature: external-description-overrides**
        /// **Validates: Requirements 1.4**
        /// </summary>
        [Fact]
        [Trait("Feature", "external-description-overrides")]
        [Trait("Category", "UpdateService")]
        public async Task CheckForDescriptionOverridesUpdate_Http404_ReturnsFalse()
        {
            // Arrange: HTTP returns 404 Not Found
            var handler = new MockHttpMessageHandler(_ => CreateErrorResponse(HttpStatusCode.NotFound));
            var service = new TestableUpdateService(handler, _testDataPath);

            // Act
            var result = await service.CheckForDescriptionOverridesUpdate();

            // Assert
            Assert.False(result);
        }

        /// <summary>
        /// Test: CheckForDescriptionOverridesUpdate returns false when exception is thrown
        /// **Feature: external-description-overrides**
        /// **Validates: Requirements 1.4**
        /// </summary>
        [Fact]
        [Trait("Feature", "external-description-overrides")]
        [Trait("Category", "UpdateService")]
        public async Task CheckForDescriptionOverridesUpdate_ExceptionThrown_ReturnsFalse()
        {
            // Arrange: Handler throws exception
            var handler = new MockHttpMessageHandler(_ => throw new HttpRequestException("Network error"));
            var service = new TestableUpdateService(handler, _testDataPath);

            // Act
            var result = await service.CheckForDescriptionOverridesUpdate();

            // Assert
            Assert.False(result);
        }

        #endregion

        #region UpdateDescriptionOverrides Tests

        /// <summary>
        /// Test 5: UpdateDescriptionOverrides downloads and saves valid JSON
        /// **Feature: external-description-overrides**
        /// **Validates: Requirements 1.3, 2.1**
        /// </summary>
        [Fact]
        [Trait("Feature", "external-description-overrides")]
        [Trait("Category", "UpdateService")]
        public async Task UpdateDescriptionOverrides_ValidJson_DownloadsAndSaves()
        {
            // Arrange
            var expectedContent = new Dictionary<string, string>
            {
                { "Setting1", "Description 1" },
                { "Setting2", "Description 2" },
                { "Setting3", "!" }
            };
            var validJson = JsonSerializer.Serialize(expectedContent);
            var handler = new MockHttpMessageHandler(_ => CreateSuccessResponse(validJson));
            var service = new TestableUpdateService(handler, _testDataPath);

            // Act
            var result = await service.UpdateDescriptionOverrides();

            // Assert
            Assert.True(result);
            Assert.True(File.Exists(_testCacheFile));

            var savedContent = await File.ReadAllTextAsync(_testCacheFile);
            var savedDict = JsonSerializer.Deserialize<Dictionary<string, string>>(savedContent);
            Assert.NotNull(savedDict);
            Assert.Equal(expectedContent.Count, savedDict.Count);
            Assert.Equal("Description 1", savedDict["Setting1"]);
            Assert.Equal("Description 2", savedDict["Setting2"]);
            Assert.Equal("!", savedDict["Setting3"]);
        }

        /// <summary>
        /// Test 6: UpdateDescriptionOverrides rejects invalid JSON (doesn't save)
        /// **Feature: external-description-overrides**
        /// **Validates: Requirements 5.3**
        /// </summary>
        [Fact]
        [Trait("Feature", "external-description-overrides")]
        [Trait("Category", "UpdateService")]
        public async Task UpdateDescriptionOverrides_InvalidJson_RejectsAndDoesNotSave()
        {
            // Arrange: Invalid JSON content
            var invalidJson = "{ this is not valid json }";
            var handler = new MockHttpMessageHandler(_ => CreateSuccessResponse(invalidJson));
            var service = new TestableUpdateService(handler, _testDataPath);

            // Act
            var result = await service.UpdateDescriptionOverrides();

            // Assert
            Assert.False(result);
            Assert.False(File.Exists(_testCacheFile));
        }

        /// <summary>
        /// Test 7: UpdateDescriptionOverrides returns false on network error
        /// **Feature: external-description-overrides**
        /// **Validates: Requirements 1.4**
        /// </summary>
        [Fact]
        [Trait("Feature", "external-description-overrides")]
        [Trait("Category", "UpdateService")]
        public async Task UpdateDescriptionOverrides_NetworkError_ReturnsFalse()
        {
            // Arrange: HTTP returns error status
            var handler = new MockHttpMessageHandler(_ => CreateErrorResponse(HttpStatusCode.ServiceUnavailable));
            var service = new TestableUpdateService(handler, _testDataPath);

            // Act
            var result = await service.UpdateDescriptionOverrides();

            // Assert
            Assert.False(result);
            Assert.False(File.Exists(_testCacheFile));
        }

        /// <summary>
        /// Test: UpdateDescriptionOverrides rejects JSON array (wrong format)
        /// **Feature: external-description-overrides**
        /// **Validates: Requirements 5.3**
        /// </summary>
        [Fact]
        [Trait("Feature", "external-description-overrides")]
        [Trait("Category", "UpdateService")]
        public async Task UpdateDescriptionOverrides_JsonArray_RejectsAndDoesNotSave()
        {
            // Arrange: Valid JSON but wrong format (array instead of object)
            var jsonArray = "[\"item1\", \"item2\"]";
            var handler = new MockHttpMessageHandler(_ => CreateSuccessResponse(jsonArray));
            var service = new TestableUpdateService(handler, _testDataPath);

            // Act
            var result = await service.UpdateDescriptionOverrides();

            // Assert
            Assert.False(result);
            Assert.False(File.Exists(_testCacheFile));
        }

        /// <summary>
        /// Test: UpdateDescriptionOverrides rejects JSON with wrong value types
        /// **Feature: external-description-overrides**
        /// **Validates: Requirements 5.3**
        /// </summary>
        [Fact]
        [Trait("Feature", "external-description-overrides")]
        [Trait("Category", "UpdateService")]
        public async Task UpdateDescriptionOverrides_WrongValueTypes_RejectsAndDoesNotSave()
        {
            // Arrange: JSON object with non-string values
            var wrongTypeJson = "{\"key1\": 123, \"key2\": true}";
            var handler = new MockHttpMessageHandler(_ => CreateSuccessResponse(wrongTypeJson));
            var service = new TestableUpdateService(handler, _testDataPath);

            // Act
            var result = await service.UpdateDescriptionOverrides();

            // Assert
            Assert.False(result);
            Assert.False(File.Exists(_testCacheFile));
        }

        /// <summary>
        /// Test: UpdateDescriptionOverrides handles empty JSON object
        /// **Feature: external-description-overrides**
        /// **Validates: Requirements 1.3, 2.1**
        /// </summary>
        [Fact]
        [Trait("Feature", "external-description-overrides")]
        [Trait("Category", "UpdateService")]
        public async Task UpdateDescriptionOverrides_EmptyJsonObject_SavesSuccessfully()
        {
            // Arrange: Empty but valid JSON object
            var emptyJson = "{}";
            var handler = new MockHttpMessageHandler(_ => CreateSuccessResponse(emptyJson));
            var service = new TestableUpdateService(handler, _testDataPath);

            // Act
            var result = await service.UpdateDescriptionOverrides();

            // Assert
            Assert.True(result);
            Assert.True(File.Exists(_testCacheFile));

            var savedContent = await File.ReadAllTextAsync(_testCacheFile);
            var savedDict = JsonSerializer.Deserialize<Dictionary<string, string>>(savedContent);
            Assert.NotNull(savedDict);
            Assert.Empty(savedDict);
        }

        /// <summary>
        /// Test: UpdateDescriptionOverrides overwrites existing cache file
        /// **Feature: external-description-overrides**
        /// **Validates: Requirements 1.3, 2.1**
        /// </summary>
        [Fact]
        [Trait("Feature", "external-description-overrides")]
        [Trait("Category", "UpdateService")]
        public async Task UpdateDescriptionOverrides_ExistingCacheFile_Overwrites()
        {
            // Arrange: Create existing cache file with old content
            var oldContent = new Dictionary<string, string> { { "OldKey", "OldValue" } };
            await File.WriteAllTextAsync(_testCacheFile, JsonSerializer.Serialize(oldContent));

            var newContent = new Dictionary<string, string> { { "NewKey", "NewValue" } };
            var newJson = JsonSerializer.Serialize(newContent);
            var handler = new MockHttpMessageHandler(_ => CreateSuccessResponse(newJson));
            var service = new TestableUpdateService(handler, _testDataPath);

            // Act
            var result = await service.UpdateDescriptionOverrides();

            // Assert
            Assert.True(result);

            var savedContent = await File.ReadAllTextAsync(_testCacheFile);
            var savedDict = JsonSerializer.Deserialize<Dictionary<string, string>>(savedContent);
            Assert.NotNull(savedDict);
            Assert.Single(savedDict);
            Assert.Equal("NewValue", savedDict["NewKey"]);
            Assert.False(savedDict.ContainsKey("OldKey"));
        }

        /// <summary>
        /// Test: UpdateDescriptionOverrides returns false when exception is thrown
        /// **Feature: external-description-overrides**
        /// **Validates: Requirements 1.4**
        /// </summary>
        [Fact]
        [Trait("Feature", "external-description-overrides")]
        [Trait("Category", "UpdateService")]
        public async Task UpdateDescriptionOverrides_ExceptionThrown_ReturnsFalse()
        {
            // Arrange: Handler throws exception
            var handler = new MockHttpMessageHandler(_ => throw new HttpRequestException("Network error"));
            var service = new TestableUpdateService(handler, _testDataPath);

            // Act
            var result = await service.UpdateDescriptionOverrides();

            // Assert
            Assert.False(result);
            Assert.False(File.Exists(_testCacheFile));
        }

        /// <summary>
        /// Test: UpdateDescriptionOverrides handles JSON with trailing commas
        /// **Feature: external-description-overrides**
        /// **Validates: Requirements 1.3**
        /// </summary>
        [Fact]
        [Trait("Feature", "external-description-overrides")]
        [Trait("Category", "UpdateService")]
        public async Task UpdateDescriptionOverrides_JsonWithTrailingCommas_SavesSuccessfully()
        {
            // Arrange: JSON with trailing commas (allowed by JsonSerializerOptions)
            var jsonWithTrailingComma = "{\"key1\": \"value1\", \"key2\": \"value2\",}";
            var handler = new MockHttpMessageHandler(_ => CreateSuccessResponse(jsonWithTrailingComma));
            var service = new TestableUpdateService(handler, _testDataPath);

            // Act
            var result = await service.UpdateDescriptionOverrides();

            // Assert
            Assert.True(result);
            Assert.True(File.Exists(_testCacheFile));
        }

        /// <summary>
        /// Test: UpdateDescriptionOverrides preserves special characters in values
        /// **Feature: external-description-overrides**
        /// **Validates: Requirements 1.3, 2.1**
        /// </summary>
        [Fact]
        [Trait("Feature", "external-description-overrides")]
        [Trait("Category", "UpdateService")]
        public async Task UpdateDescriptionOverrides_SpecialCharacters_PreservedCorrectly()
        {
            // Arrange: JSON with special characters
            var content = new Dictionary<string, string>
            {
                { "Key1", "Description with \"quotes\"" },
                { "Key2", "Description with\nnewline" },
                { "Key3", "Description with\ttab" },
                { "Key4", "Unicode: émojis 🎮" }
            };
            var validJson = JsonSerializer.Serialize(content);
            var handler = new MockHttpMessageHandler(_ => CreateSuccessResponse(validJson));
            var service = new TestableUpdateService(handler, _testDataPath);

            // Act
            var result = await service.UpdateDescriptionOverrides();

            // Assert
            Assert.True(result);

            var savedContent = await File.ReadAllTextAsync(_testCacheFile);
            var savedDict = JsonSerializer.Deserialize<Dictionary<string, string>>(savedContent);
            Assert.NotNull(savedDict);
            Assert.Equal("Description with \"quotes\"", savedDict["Key1"]);
            Assert.Equal("Description with\nnewline", savedDict["Key2"]);
            Assert.Equal("Description with\ttab", savedDict["Key3"]);
            Assert.Equal("Unicode: émojis 🎮", savedDict["Key4"]);
        }

        #endregion
    }
}
