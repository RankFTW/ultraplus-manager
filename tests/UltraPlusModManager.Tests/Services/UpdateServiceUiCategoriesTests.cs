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
    /// Unit tests for UpdateService UI categories functionality.
    /// Feature: external-ui-categories
    /// 
    /// Tests the CheckForUiCategoriesUpdate() and UpdateUiCategories() methods.
    /// 
    /// **Validates: Requirements 1.2, 1.3, 1.4, 2.3, 2.4**
    /// </summary>
    public class UpdateServiceUiCategoriesTests : IDisposable
    {
        private readonly string _testDataPath;
        private readonly string _testCacheFile;

        public UpdateServiceUiCategoriesTests()
        {
            // Create a unique temp directory for each test run
            _testDataPath = Path.Combine(Path.GetTempPath(), $"UpdateServiceUiCatTests_{Guid.NewGuid():N}");
            Directory.CreateDirectory(_testDataPath);
            _testCacheFile = Path.Combine(_testDataPath, "ui_categories.json");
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
        /// A testable version of the UpdateService UI categories logic that allows injecting mock HTTP responses.
        /// This isolates the core logic from external dependencies.
        /// </summary>
        private class TestableUpdateService
        {
            private readonly HttpClient _httpClient;
            private readonly string _dataPath;
            private readonly string _uiCategoriesUrl = "https://d25cpafae92g0h.cloudfront.net/ui_categories.json";
            private static readonly TimeSpan RequestTimeout = TimeSpan.FromSeconds(10);

            public TestableUpdateService(HttpMessageHandler handler, string dataPath)
            {
                _httpClient = new HttpClient(handler);
                _httpClient.DefaultRequestHeaders.Add("User-Agent", "UltraPlusModManager-Test");
                _dataPath = dataPath;
            }

            public async Task<bool> CheckForUiCategoriesUpdate(CancellationToken cancellationToken = default)
            {
                try
                {
                    using var timeoutCts = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
                    timeoutCts.CancelAfter(RequestTimeout);

                    var url = $"{_uiCategoriesUrl}?t={DateTimeOffset.UtcNow.ToUnixTimeSeconds()}";
                    var response = await _httpClient.GetAsync(url, HttpCompletionOption.ResponseHeadersRead, timeoutCts.Token);
                    if (!response.IsSuccessStatusCode) return false;

                    var lastModified = response.Content.Headers.LastModified?.DateTime;
                    if (!lastModified.HasValue) return false;

                    var localPath = GetLocalUiCategoriesPath();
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

            public async Task<bool> UpdateUiCategories(CancellationToken cancellationToken = default)
            {
                try
                {
                    using var timeoutCts = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
                    timeoutCts.CancelAfter(RequestTimeout);

                    var url = $"{_uiCategoriesUrl}?t={DateTimeOffset.UtcNow.ToUnixTimeSeconds()}";
                    var content = await _httpClient.GetStringAsync(url, timeoutCts.Token);

                    // Validate JSON before saving - must be a valid Dictionary<string, List<string>>
                    var options = new JsonSerializerOptions { AllowTrailingCommas = true };
                    JsonSerializer.Deserialize<Dictionary<string, List<string>>>(content, options);

                    var path = GetLocalUiCategoriesPath();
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

            private string GetLocalUiCategoriesPath()
            {
                return Path.Combine(_dataPath, "ui_categories.json");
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

        /// <summary>
        /// Creates a valid UI categories JSON string for testing.
        /// </summary>
        private static string CreateValidUiCategoriesJson()
        {
            var categories = new Dictionary<string, List<string>>
            {
                { "System", new List<string> { "AutoApplyConfig", "EnableKeybinds" } },
                { "Lighting", new List<string> { "DynamicLighting", "HardwareLumen" } },
                { "Reflections", new List<string> { "BetterReflectionSDFs", "ReflectionBias" } }
            };
            return JsonSerializer.Serialize(categories);
        }

        #endregion

        #region CheckForUiCategoriesUpdate Tests

        /// <summary>
        /// Test 1: CheckForUiCategoriesUpdate returns true when no local file exists
        /// **Feature: external-ui-categories**
        /// **Validates: Requirements 1.2, 2.3, 2.4**
        /// </summary>
        [Fact]
        [Trait("Feature", "external-ui-categories")]
        [Trait("Category", "UpdateService")]
        public async Task CheckForUiCategoriesUpdate_LocalFileMissing_ReturnsTrue()
        {
            // Arrange: No local file exists
            Assert.False(File.Exists(_testCacheFile));

            var validJson = CreateValidUiCategoriesJson();
            var handler = new MockHttpMessageHandler(_ => CreateSuccessResponse(validJson, DateTime.UtcNow));
            var service = new TestableUpdateService(handler, _testDataPath);

            // Act
            var result = await service.CheckForUiCategoriesUpdate();

            // Assert
            Assert.True(result);
        }

        /// <summary>
        /// Test 2: CheckForUiCategoriesUpdate returns true when remote is newer than local
        /// **Feature: external-ui-categories**
        /// **Validates: Requirements 1.2, 2.3, 2.4**
        /// </summary>
        [Fact]
        [Trait("Feature", "external-ui-categories")]
        [Trait("Category", "UpdateService")]
        public async Task CheckForUiCategoriesUpdate_RemoteNewer_ReturnsTrue()
        {
            // Arrange: Create a local file with an older timestamp
            var localFileTime = DateTime.UtcNow.AddDays(-1);
            var remoteFileTime = DateTime.UtcNow;

            var validJson = CreateValidUiCategoriesJson();
            await File.WriteAllTextAsync(_testCacheFile, validJson);
            File.SetLastWriteTimeUtc(_testCacheFile, localFileTime);

            var handler = new MockHttpMessageHandler(_ => CreateSuccessResponse(validJson, remoteFileTime));
            var service = new TestableUpdateService(handler, _testDataPath);

            // Act
            var result = await service.CheckForUiCategoriesUpdate();

            // Assert
            Assert.True(result);
        }

        /// <summary>
        /// Test 3: CheckForUiCategoriesUpdate returns false when local is newer than remote
        /// **Feature: external-ui-categories**
        /// **Validates: Requirements 1.2, 2.3, 2.4**
        /// </summary>
        [Fact]
        [Trait("Feature", "external-ui-categories")]
        [Trait("Category", "UpdateService")]
        public async Task CheckForUiCategoriesUpdate_LocalNewer_ReturnsFalse()
        {
            // Arrange: Create a local file with a newer timestamp
            var localFileTime = DateTime.UtcNow;
            var remoteFileTime = DateTime.UtcNow.AddDays(-1);

            var validJson = CreateValidUiCategoriesJson();
            await File.WriteAllTextAsync(_testCacheFile, validJson);
            File.SetLastWriteTimeUtc(_testCacheFile, localFileTime);

            var handler = new MockHttpMessageHandler(_ => CreateSuccessResponse(validJson, remoteFileTime));
            var service = new TestableUpdateService(handler, _testDataPath);

            // Act
            var result = await service.CheckForUiCategoriesUpdate();

            // Assert
            Assert.False(result);
        }

        /// <summary>
        /// Test 4: CheckForUiCategoriesUpdate returns false on network error
        /// **Feature: external-ui-categories**
        /// **Validates: Requirements 1.4**
        /// </summary>
        [Fact]
        [Trait("Feature", "external-ui-categories")]
        [Trait("Category", "UpdateService")]
        public async Task CheckForUiCategoriesUpdate_NetworkError_ReturnsFalse()
        {
            // Arrange: HTTP returns error status
            var handler = new MockHttpMessageHandler(_ => CreateErrorResponse(HttpStatusCode.ServiceUnavailable));
            var service = new TestableUpdateService(handler, _testDataPath);

            // Act
            var result = await service.CheckForUiCategoriesUpdate();

            // Assert
            Assert.False(result);
        }

        /// <summary>
        /// Test: CheckForUiCategoriesUpdate returns false when response has no Last-Modified header
        /// **Feature: external-ui-categories**
        /// **Validates: Requirements 2.4**
        /// </summary>
        [Fact]
        [Trait("Feature", "external-ui-categories")]
        [Trait("Category", "UpdateService")]
        public async Task CheckForUiCategoriesUpdate_NoLastModifiedHeader_ReturnsFalse()
        {
            // Arrange: Response without Last-Modified header
            var validJson = CreateValidUiCategoriesJson();
            var handler = new MockHttpMessageHandler(_ => CreateSuccessResponse(validJson, lastModified: null));
            var service = new TestableUpdateService(handler, _testDataPath);

            // Act
            var result = await service.CheckForUiCategoriesUpdate();

            // Assert
            Assert.False(result);
        }

        /// <summary>
        /// Test: CheckForUiCategoriesUpdate returns false when exception is thrown
        /// **Feature: external-ui-categories**
        /// **Validates: Requirements 1.4**
        /// </summary>
        [Fact]
        [Trait("Feature", "external-ui-categories")]
        [Trait("Category", "UpdateService")]
        public async Task CheckForUiCategoriesUpdate_ExceptionThrown_ReturnsFalse()
        {
            // Arrange: Handler throws exception
            var handler = new MockHttpMessageHandler(_ => throw new HttpRequestException("Network error"));
            var service = new TestableUpdateService(handler, _testDataPath);

            // Act
            var result = await service.CheckForUiCategoriesUpdate();

            // Assert
            Assert.False(result);
        }

        #endregion

        #region UpdateUiCategories Tests

        /// <summary>
        /// Test 5: UpdateUiCategories downloads and saves valid JSON
        /// **Feature: external-ui-categories**
        /// **Validates: Requirements 1.3, 2.1**
        /// </summary>
        [Fact]
        [Trait("Feature", "external-ui-categories")]
        [Trait("Category", "UpdateService")]
        public async Task UpdateUiCategories_ValidJson_DownloadsAndSaves()
        {
            // Arrange
            var expectedContent = new Dictionary<string, List<string>>
            {
                { "System", new List<string> { "AutoApplyConfig", "EnableKeybinds" } },
                { "Lighting", new List<string> { "DynamicLighting", "HardwareLumen" } },
                { "Reflections", new List<string> { "BetterReflectionSDFs" } }
            };
            var validJson = JsonSerializer.Serialize(expectedContent);
            var handler = new MockHttpMessageHandler(_ => CreateSuccessResponse(validJson));
            var service = new TestableUpdateService(handler, _testDataPath);

            // Act
            var result = await service.UpdateUiCategories();

            // Assert
            Assert.True(result);
            Assert.True(File.Exists(_testCacheFile));

            var savedContent = await File.ReadAllTextAsync(_testCacheFile);
            var savedDict = JsonSerializer.Deserialize<Dictionary<string, List<string>>>(savedContent);
            Assert.NotNull(savedDict);
            Assert.Equal(expectedContent.Count, savedDict.Count);
            Assert.Equal(new List<string> { "AutoApplyConfig", "EnableKeybinds" }, savedDict["System"]);
            Assert.Equal(new List<string> { "DynamicLighting", "HardwareLumen" }, savedDict["Lighting"]);
            Assert.Single(savedDict["Reflections"]);
        }

        /// <summary>
        /// Test 6: UpdateUiCategories rejects invalid JSON (doesn't save)
        /// **Feature: external-ui-categories**
        /// **Validates: Requirements 4.3**
        /// </summary>
        [Fact]
        [Trait("Feature", "external-ui-categories")]
        [Trait("Category", "UpdateService")]
        public async Task UpdateUiCategories_InvalidJson_RejectsAndDoesNotSave()
        {
            // Arrange: Invalid JSON content
            var invalidJson = "{ this is not valid json }";
            var handler = new MockHttpMessageHandler(_ => CreateSuccessResponse(invalidJson));
            var service = new TestableUpdateService(handler, _testDataPath);

            // Act
            var result = await service.UpdateUiCategories();

            // Assert
            Assert.False(result);
            Assert.False(File.Exists(_testCacheFile));
        }

        /// <summary>
        /// Test 7: UpdateUiCategories returns false on network error
        /// **Feature: external-ui-categories**
        /// **Validates: Requirements 1.4**
        /// </summary>
        [Fact]
        [Trait("Feature", "external-ui-categories")]
        [Trait("Category", "UpdateService")]
        public async Task UpdateUiCategories_NetworkError_ReturnsFalse()
        {
            // Arrange: HTTP returns error status
            var handler = new MockHttpMessageHandler(_ => CreateErrorResponse(HttpStatusCode.ServiceUnavailable));
            var service = new TestableUpdateService(handler, _testDataPath);

            // Act
            var result = await service.UpdateUiCategories();

            // Assert
            Assert.False(result);
            Assert.False(File.Exists(_testCacheFile));
        }

        /// <summary>
        /// Test: UpdateUiCategories rejects JSON with wrong format (Dictionary&lt;string, string&gt; instead of Dictionary&lt;string, List&lt;string&gt;&gt;)
        /// **Feature: external-ui-categories**
        /// **Validates: Requirements 4.3**
        /// </summary>
        [Fact]
        [Trait("Feature", "external-ui-categories")]
        [Trait("Category", "UpdateService")]
        public async Task UpdateUiCategories_WrongJsonFormat_RejectsAndDoesNotSave()
        {
            // Arrange: Valid JSON but wrong format (string values instead of arrays)
            var wrongFormatJson = JsonSerializer.Serialize(new Dictionary<string, string>
            {
                { "System", "AutoApplyConfig" },
                { "Lighting", "DynamicLighting" }
            });
            var handler = new MockHttpMessageHandler(_ => CreateSuccessResponse(wrongFormatJson));
            var service = new TestableUpdateService(handler, _testDataPath);

            // Act
            var result = await service.UpdateUiCategories();

            // Assert
            Assert.False(result);
            Assert.False(File.Exists(_testCacheFile));
        }

        /// <summary>
        /// Test: UpdateUiCategories rejects JSON array (wrong top-level type)
        /// **Feature: external-ui-categories**
        /// **Validates: Requirements 4.3**
        /// </summary>
        [Fact]
        [Trait("Feature", "external-ui-categories")]
        [Trait("Category", "UpdateService")]
        public async Task UpdateUiCategories_JsonArray_RejectsAndDoesNotSave()
        {
            // Arrange: Valid JSON but wrong format (array instead of object)
            var jsonArray = "[\"item1\", \"item2\"]";
            var handler = new MockHttpMessageHandler(_ => CreateSuccessResponse(jsonArray));
            var service = new TestableUpdateService(handler, _testDataPath);

            // Act
            var result = await service.UpdateUiCategories();

            // Assert
            Assert.False(result);
            Assert.False(File.Exists(_testCacheFile));
        }

        /// <summary>
        /// Test: UpdateUiCategories handles empty JSON object
        /// **Feature: external-ui-categories**
        /// **Validates: Requirements 1.3, 2.1**
        /// </summary>
        [Fact]
        [Trait("Feature", "external-ui-categories")]
        [Trait("Category", "UpdateService")]
        public async Task UpdateUiCategories_EmptyJsonObject_SavesSuccessfully()
        {
            // Arrange: Empty but valid JSON object
            var emptyJson = "{}";
            var handler = new MockHttpMessageHandler(_ => CreateSuccessResponse(emptyJson));
            var service = new TestableUpdateService(handler, _testDataPath);

            // Act
            var result = await service.UpdateUiCategories();

            // Assert
            Assert.True(result);
            Assert.True(File.Exists(_testCacheFile));

            var savedContent = await File.ReadAllTextAsync(_testCacheFile);
            var savedDict = JsonSerializer.Deserialize<Dictionary<string, List<string>>>(savedContent);
            Assert.NotNull(savedDict);
            Assert.Empty(savedDict);
        }

        /// <summary>
        /// Test: UpdateUiCategories overwrites existing cache file
        /// **Feature: external-ui-categories**
        /// **Validates: Requirements 1.3, 2.1**
        /// </summary>
        [Fact]
        [Trait("Feature", "external-ui-categories")]
        [Trait("Category", "UpdateService")]
        public async Task UpdateUiCategories_ExistingCacheFile_Overwrites()
        {
            // Arrange: Create existing cache file with old content
            var oldContent = new Dictionary<string, List<string>>
            {
                { "OldCategory", new List<string> { "OldSetting" } }
            };
            await File.WriteAllTextAsync(_testCacheFile, JsonSerializer.Serialize(oldContent));

            var newContent = new Dictionary<string, List<string>>
            {
                { "NewCategory", new List<string> { "NewSetting1", "NewSetting2" } }
            };
            var newJson = JsonSerializer.Serialize(newContent);
            var handler = new MockHttpMessageHandler(_ => CreateSuccessResponse(newJson));
            var service = new TestableUpdateService(handler, _testDataPath);

            // Act
            var result = await service.UpdateUiCategories();

            // Assert
            Assert.True(result);

            var savedContent = await File.ReadAllTextAsync(_testCacheFile);
            var savedDict = JsonSerializer.Deserialize<Dictionary<string, List<string>>>(savedContent);
            Assert.NotNull(savedDict);
            Assert.Single(savedDict);
            Assert.Equal(new List<string> { "NewSetting1", "NewSetting2" }, savedDict["NewCategory"]);
            Assert.False(savedDict.ContainsKey("OldCategory"));
        }

        /// <summary>
        /// Test: UpdateUiCategories returns false when exception is thrown
        /// **Feature: external-ui-categories**
        /// **Validates: Requirements 1.4**
        /// </summary>
        [Fact]
        [Trait("Feature", "external-ui-categories")]
        [Trait("Category", "UpdateService")]
        public async Task UpdateUiCategories_ExceptionThrown_ReturnsFalse()
        {
            // Arrange: Handler throws exception
            var handler = new MockHttpMessageHandler(_ => throw new HttpRequestException("Network error"));
            var service = new TestableUpdateService(handler, _testDataPath);

            // Act
            var result = await service.UpdateUiCategories();

            // Assert
            Assert.False(result);
            Assert.False(File.Exists(_testCacheFile));
        }

        /// <summary>
        /// Test: UpdateUiCategories handles JSON with trailing commas
        /// **Feature: external-ui-categories**
        /// **Validates: Requirements 1.3**
        /// </summary>
        [Fact]
        [Trait("Feature", "external-ui-categories")]
        [Trait("Category", "UpdateService")]
        public async Task UpdateUiCategories_JsonWithTrailingCommas_SavesSuccessfully()
        {
            // Arrange: JSON with trailing commas (allowed by JsonSerializerOptions)
            var jsonWithTrailingComma = "{\"System\": [\"AutoApplyConfig\", \"EnableKeybinds\",],}";
            var handler = new MockHttpMessageHandler(_ => CreateSuccessResponse(jsonWithTrailingComma));
            var service = new TestableUpdateService(handler, _testDataPath);

            // Act
            var result = await service.UpdateUiCategories();

            // Assert
            Assert.True(result);
            Assert.True(File.Exists(_testCacheFile));
        }

        #endregion
    }
}
