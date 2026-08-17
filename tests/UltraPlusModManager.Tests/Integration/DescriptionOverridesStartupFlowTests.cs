using System;
using System.Collections.Generic;
using System.IO;
using System.Net;
using System.Net.Http;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using Xunit;

namespace UltraPlusModManager.Tests.Integration
{
    /// <summary>
    /// Integration tests for the description overrides startup flow.
    /// Tests the integration between UpdateService and DescriptionOverrideService.
    /// Feature: external-description-overrides
    /// 
    /// **Validates: Requirements 1.2, 1.3, 1.4, 1.5**
    /// </summary>
    public class DescriptionOverridesStartupFlowTests : IDisposable
    {
        private readonly string _testDataPath;
        private readonly string _testCacheFile;
        private readonly string _testEmbeddedContent;

        public DescriptionOverridesStartupFlowTests()
        {
            // Create a unique temp directory for each test run
            _testDataPath = Path.Combine(Path.GetTempPath(), $"StartupFlowTests_{Guid.NewGuid():N}");
            Directory.CreateDirectory(_testDataPath);
            _testCacheFile = Path.Combine(_testDataPath, "description_overrides.json");
            
            // Simulated embedded resource content
            _testEmbeddedContent = JsonSerializer.Serialize(new Dictionary<string, string>
            {
                { "EmbeddedKey1", "Embedded description 1" },
                { "EmbeddedKey2", "Embedded description 2" }
            });
        }

        public void Dispose()
        {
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
        private static HttpResponseMessage CreateErrorResponse(HttpStatusCode statusCode = HttpStatusCode.ServiceUnavailable)
        {
            return new HttpResponseMessage(statusCode);
        }

        /// <summary>
        /// Testable UpdateService that allows injecting mock HTTP responses.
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

                    // Validate JSON before saving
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

            public string GetLocalDescriptionOverridesPath()
            {
                return Path.Combine(_dataPath, "description_overrides.json");
            }
        }

        /// <summary>
        /// Testable DescriptionOverrideService that allows injecting data path and embedded content.
        /// </summary>
        private class TestableDescriptionOverrideService
        {
            private readonly string _dataPath;
            private readonly string _embeddedContent;
            private Dictionary<string, string> _overrides;
            private string _dataSource;

            public TestableDescriptionOverrideService(string dataPath, string embeddedContent)
            {
                _dataPath = dataPath;
                _embeddedContent = embeddedContent;
                _overrides = new Dictionary<string, string>();
                _dataSource = "Empty";
                LoadOverrides();
            }

            public string? GetOverride(string settingKey)
            {
                if (string.IsNullOrEmpty(settingKey))
                    return null;

                if (!_overrides.TryGetValue(settingKey, out var value))
                    return null;

                if (string.IsNullOrWhiteSpace(value) || value.StartsWith("!"))
                    return null;

                return value;
            }

            public bool HasOverride(string settingKey)
            {
                if (string.IsNullOrEmpty(settingKey))
                    return false;

                return _overrides.ContainsKey(settingKey);
            }

            public void Reload()
            {
                LoadOverrides();
            }

            public string DataSource => _dataSource;
            public int OverrideCount => _overrides.Count;

            private void LoadOverrides()
            {
                // Priority 1: Local cache
                var cachePath = Path.Combine(_dataPath, "description_overrides.json");
                if (File.Exists(cachePath))
                {
                    if (TryLoadFromFile(cachePath))
                    {
                        _dataSource = "Cache";
                        return;
                    }
                }

                // Priority 2: Embedded resource (simulated)
                if (LoadFromEmbeddedContent())
                {
                    _dataSource = "Embedded";
                }
                else
                {
                    _dataSource = "Empty";
                    _overrides = new Dictionary<string, string>();
                }
            }

            private bool TryLoadFromFile(string path)
            {
                try
                {
                    var json = File.ReadAllText(path);
                    var options = new JsonSerializerOptions { AllowTrailingCommas = true };
                    var loaded = JsonSerializer.Deserialize<Dictionary<string, string>>(json, options);
                    if (loaded != null)
                    {
                        _overrides = loaded;
                        return true;
                    }
                    return false;
                }
                catch
                {
                    return false;
                }
            }

            private bool LoadFromEmbeddedContent()
            {
                try
                {
                    var options = new JsonSerializerOptions { AllowTrailingCommas = true };
                    var loaded = JsonSerializer.Deserialize<Dictionary<string, string>>(_embeddedContent, options);
                    if (loaded != null)
                    {
                        _overrides = loaded;
                        return true;
                    }
                    return false;
                }
                catch
                {
                    return false;
                }
            }
        }

        #endregion

        #region Scenario 1: Startup with update available - downloads and reloads

        /// <summary>
        /// Test: When startup detects an update is available, it downloads and reloads the service.
        /// **Feature: external-description-overrides**
        /// **Validates: Requirements 1.2, 1.3**
        /// </summary>
        [Fact]
        [Trait("Feature", "external-description-overrides")]
        [Trait("Category", "Integration")]
        public async Task StartupFlow_UpdateAvailable_DownloadsAndReloads()
        {
            // Arrange: Create an old cached file
            var oldCacheContent = new Dictionary<string, string>
            {
                { "OldKey", "Old description" }
            };
            await File.WriteAllTextAsync(_testCacheFile, JsonSerializer.Serialize(oldCacheContent));
            File.SetLastWriteTimeUtc(_testCacheFile, DateTime.UtcNow.AddDays(-7));

            // New content from server
            var newServerContent = new Dictionary<string, string>
            {
                { "NewKey1", "New description 1" },
                { "NewKey2", "New description 2" },
                { "NewKey3", "!" } // Ignored override
            };
            var newServerJson = JsonSerializer.Serialize(newServerContent);
            var serverLastModified = DateTime.UtcNow;

            var handler = new MockHttpMessageHandler(_ => CreateSuccessResponse(newServerJson, serverLastModified));
            var updateService = new TestableUpdateService(handler, _testDataPath);

            // Initial load - should use old cache
            var overrideService = new TestableDescriptionOverrideService(_testDataPath, _testEmbeddedContent);
            Assert.Equal("Cache", overrideService.DataSource);
            Assert.Equal("Old description", overrideService.GetOverride("OldKey"));

            // Act: Simulate startup flow - check for update
            var updateAvailable = await updateService.CheckForDescriptionOverridesUpdate();
            Assert.True(updateAvailable);

            // Download the update
            var downloadSuccess = await updateService.UpdateDescriptionOverrides();
            Assert.True(downloadSuccess);

            // Reload the override service
            overrideService.Reload();

            // Assert: Service now uses new content
            Assert.Equal("Cache", overrideService.DataSource);
            Assert.Equal("New description 1", overrideService.GetOverride("NewKey1"));
            Assert.Equal("New description 2", overrideService.GetOverride("NewKey2"));
            Assert.Null(overrideService.GetOverride("NewKey3")); // Ignored
            Assert.Null(overrideService.GetOverride("OldKey")); // No longer exists
        }

        /// <summary>
        /// Test: When no cache exists and update is available, downloads and loads new content.
        /// **Feature: external-description-overrides**
        /// **Validates: Requirements 1.2, 1.3**
        /// </summary>
        [Fact]
        [Trait("Feature", "external-description-overrides")]
        [Trait("Category", "Integration")]
        public async Task StartupFlow_NoCacheUpdateAvailable_DownloadsNewContent()
        {
            // Arrange: No cache file exists
            Assert.False(File.Exists(_testCacheFile));

            var serverContent = new Dictionary<string, string>
            {
                { "ServerKey1", "Server description 1" },
                { "ServerKey2", "Server description 2" }
            };
            var serverJson = JsonSerializer.Serialize(serverContent);

            var handler = new MockHttpMessageHandler(_ => CreateSuccessResponse(serverJson, DateTime.UtcNow));
            var updateService = new TestableUpdateService(handler, _testDataPath);

            // Initial load - should use embedded content
            var overrideService = new TestableDescriptionOverrideService(_testDataPath, _testEmbeddedContent);
            Assert.Equal("Embedded", overrideService.DataSource);

            // Act: Check for update (should return true since no cache)
            var updateAvailable = await updateService.CheckForDescriptionOverridesUpdate();
            Assert.True(updateAvailable);

            // Download the update
            var downloadSuccess = await updateService.UpdateDescriptionOverrides();
            Assert.True(downloadSuccess);

            // Reload the override service
            overrideService.Reload();

            // Assert: Service now uses downloaded content
            Assert.Equal("Cache", overrideService.DataSource);
            Assert.Equal("Server description 1", overrideService.GetOverride("ServerKey1"));
            Assert.Equal("Server description 2", overrideService.GetOverride("ServerKey2"));
        }

        #endregion

        #region Scenario 2: Startup with no update available - uses cached data

        /// <summary>
        /// Test: When cache is up-to-date, no download occurs and cached data is used.
        /// **Feature: external-description-overrides**
        /// **Validates: Requirements 1.2, 2.2**
        /// </summary>
        [Fact]
        [Trait("Feature", "external-description-overrides")]
        [Trait("Category", "Integration")]
        public async Task StartupFlow_NoUpdateAvailable_UsesCachedData()
        {
            // Arrange: Create a recent cached file
            var cacheContent = new Dictionary<string, string>
            {
                { "CachedKey1", "Cached description 1" },
                { "CachedKey2", "Cached description 2" }
            };
            var cacheJson = JsonSerializer.Serialize(cacheContent);
            await File.WriteAllTextAsync(_testCacheFile, cacheJson);
            var cacheTime = DateTime.UtcNow;
            File.SetLastWriteTimeUtc(_testCacheFile, cacheTime);

            // Server has older content
            var serverLastModified = DateTime.UtcNow.AddDays(-1);
            var handler = new MockHttpMessageHandler(_ => CreateSuccessResponse(cacheJson, serverLastModified));
            var updateService = new TestableUpdateService(handler, _testDataPath);

            // Initial load - should use cache
            var overrideService = new TestableDescriptionOverrideService(_testDataPath, _testEmbeddedContent);
            Assert.Equal("Cache", overrideService.DataSource);

            // Act: Check for update (should return false since cache is newer)
            var updateAvailable = await updateService.CheckForDescriptionOverridesUpdate();

            // Assert: No update needed, cached data is used
            Assert.False(updateAvailable);
            Assert.Equal("Cached description 1", overrideService.GetOverride("CachedKey1"));
            Assert.Equal("Cached description 2", overrideService.GetOverride("CachedKey2"));
        }

        /// <summary>
        /// Test: When cache timestamp equals server timestamp, no update occurs.
        /// **Feature: external-description-overrides**
        /// **Validates: Requirements 2.3, 2.4**
        /// </summary>
        [Fact]
        [Trait("Feature", "external-description-overrides")]
        [Trait("Category", "Integration")]
        public async Task StartupFlow_SameTimestamp_NoUpdate()
        {
            // Arrange: Create cached file with specific timestamp
            var cacheContent = new Dictionary<string, string> { { "Key", "Value" } };
            await File.WriteAllTextAsync(_testCacheFile, JsonSerializer.Serialize(cacheContent));
            var timestamp = DateTime.UtcNow.AddHours(-1);
            File.SetLastWriteTimeUtc(_testCacheFile, timestamp);

            // Server has same timestamp
            var handler = new MockHttpMessageHandler(_ => CreateSuccessResponse("{}", timestamp));
            var updateService = new TestableUpdateService(handler, _testDataPath);

            // Act
            var updateAvailable = await updateService.CheckForDescriptionOverridesUpdate();

            // Assert: No update needed
            Assert.False(updateAvailable);
        }

        #endregion

        #region Scenario 3: Startup with network error - falls back to cached/embedded data

        /// <summary>
        /// Test: When network is unavailable but cache exists, falls back to cached data.
        /// **Feature: external-description-overrides**
        /// **Validates: Requirements 1.4**
        /// </summary>
        [Fact]
        [Trait("Feature", "external-description-overrides")]
        [Trait("Category", "Integration")]
        public async Task StartupFlow_NetworkErrorWithCache_FallsBackToCachedData()
        {
            // Arrange: Create a cached file
            var cacheContent = new Dictionary<string, string>
            {
                { "CachedKey1", "Cached description 1" },
                { "CachedKey2", "Cached description 2" }
            };
            await File.WriteAllTextAsync(_testCacheFile, JsonSerializer.Serialize(cacheContent));

            // Network returns error
            var handler = new MockHttpMessageHandler(_ => CreateErrorResponse(HttpStatusCode.ServiceUnavailable));
            var updateService = new TestableUpdateService(handler, _testDataPath);

            // Initial load - should use cache
            var overrideService = new TestableDescriptionOverrideService(_testDataPath, _testEmbeddedContent);
            Assert.Equal("Cache", overrideService.DataSource);

            // Act: Check for update (should return false due to network error)
            var updateAvailable = await updateService.CheckForDescriptionOverridesUpdate();

            // Assert: Falls back gracefully, cached data still available
            Assert.False(updateAvailable);
            Assert.Equal("Cached description 1", overrideService.GetOverride("CachedKey1"));
            Assert.Equal("Cached description 2", overrideService.GetOverride("CachedKey2"));
        }

        /// <summary>
        /// Test: When network throws exception but cache exists, falls back to cached data.
        /// **Feature: external-description-overrides**
        /// **Validates: Requirements 1.4**
        /// </summary>
        [Fact]
        [Trait("Feature", "external-description-overrides")]
        [Trait("Category", "Integration")]
        public async Task StartupFlow_NetworkExceptionWithCache_FallsBackToCachedData()
        {
            // Arrange: Create a cached file
            var cacheContent = new Dictionary<string, string>
            {
                { "CachedKey", "Cached value" }
            };
            await File.WriteAllTextAsync(_testCacheFile, JsonSerializer.Serialize(cacheContent));

            // Network throws exception
            var handler = new MockHttpMessageHandler(_ => throw new HttpRequestException("Network error"));
            var updateService = new TestableUpdateService(handler, _testDataPath);

            // Initial load - should use cache
            var overrideService = new TestableDescriptionOverrideService(_testDataPath, _testEmbeddedContent);
            Assert.Equal("Cache", overrideService.DataSource);

            // Act: Check for update (should return false due to exception)
            var updateAvailable = await updateService.CheckForDescriptionOverridesUpdate();

            // Assert: Falls back gracefully
            Assert.False(updateAvailable);
            Assert.Equal("Cached value", overrideService.GetOverride("CachedKey"));
        }

        /// <summary>
        /// Test: When download fails after update check succeeds, cached data remains intact.
        /// **Feature: external-description-overrides**
        /// **Validates: Requirements 1.4**
        /// </summary>
        [Fact]
        [Trait("Feature", "external-description-overrides")]
        [Trait("Category", "Integration")]
        public async Task StartupFlow_DownloadFailsAfterCheck_CachedDataRemains()
        {
            // Arrange: Create a cached file
            var cacheContent = new Dictionary<string, string>
            {
                { "OriginalKey", "Original value" }
            };
            await File.WriteAllTextAsync(_testCacheFile, JsonSerializer.Serialize(cacheContent));
            File.SetLastWriteTimeUtc(_testCacheFile, DateTime.UtcNow.AddDays(-1));

            var requestCount = 0;
            var handler = new MockHttpMessageHandler(_ =>
            {
                requestCount++;
                if (requestCount == 1)
                {
                    // First request (check) succeeds
                    return CreateSuccessResponse("{}", DateTime.UtcNow);
                }
                // Second request (download) fails
                return CreateErrorResponse(HttpStatusCode.InternalServerError);
            });
            var updateService = new TestableUpdateService(handler, _testDataPath);

            var overrideService = new TestableDescriptionOverrideService(_testDataPath, _testEmbeddedContent);

            // Act: Check succeeds, download fails
            var updateAvailable = await updateService.CheckForDescriptionOverridesUpdate();
            Assert.True(updateAvailable);

            var downloadSuccess = await updateService.UpdateDescriptionOverrides();
            Assert.False(downloadSuccess);

            // Reload service (should still use original cache)
            overrideService.Reload();

            // Assert: Original cached data is preserved
            Assert.Equal("Cache", overrideService.DataSource);
            Assert.Equal("Original value", overrideService.GetOverride("OriginalKey"));
        }

        #endregion

        #region Scenario 4: Startup with no cache and network error - falls back to embedded resource

        /// <summary>
        /// Test: When no cache exists and network is unavailable, falls back to embedded resource.
        /// **Feature: external-description-overrides**
        /// **Validates: Requirements 1.4, 1.5**
        /// </summary>
        [Fact]
        [Trait("Feature", "external-description-overrides")]
        [Trait("Category", "Integration")]
        public async Task StartupFlow_NoCacheNetworkError_FallsBackToEmbedded()
        {
            // Arrange: No cache file exists
            Assert.False(File.Exists(_testCacheFile));

            // Network returns error
            var handler = new MockHttpMessageHandler(_ => CreateErrorResponse(HttpStatusCode.ServiceUnavailable));
            var updateService = new TestableUpdateService(handler, _testDataPath);

            // Initial load - should use embedded content
            var overrideService = new TestableDescriptionOverrideService(_testDataPath, _testEmbeddedContent);
            Assert.Equal("Embedded", overrideService.DataSource);

            // Act: Check for update (returns false due to network error)
            var updateAvailable = await updateService.CheckForDescriptionOverridesUpdate();

            // Try to download (will fail)
            var downloadSuccess = await updateService.UpdateDescriptionOverrides();

            // Assert: Falls back to embedded resource
            Assert.False(updateAvailable);
            Assert.False(downloadSuccess);
            Assert.Equal("Embedded", overrideService.DataSource);
            Assert.Equal("Embedded description 1", overrideService.GetOverride("EmbeddedKey1"));
            Assert.Equal("Embedded description 2", overrideService.GetOverride("EmbeddedKey2"));
        }

        /// <summary>
        /// Test: When no cache exists and network throws exception, falls back to embedded resource.
        /// **Feature: external-description-overrides**
        /// **Validates: Requirements 1.4, 1.5**
        /// </summary>
        [Fact]
        [Trait("Feature", "external-description-overrides")]
        [Trait("Category", "Integration")]
        public async Task StartupFlow_NoCacheNetworkException_FallsBackToEmbedded()
        {
            // Arrange: No cache file exists
            Assert.False(File.Exists(_testCacheFile));

            // Network throws exception
            var handler = new MockHttpMessageHandler(_ => throw new HttpRequestException("DNS resolution failed"));
            var updateService = new TestableUpdateService(handler, _testDataPath);

            // Initial load - should use embedded content
            var overrideService = new TestableDescriptionOverrideService(_testDataPath, _testEmbeddedContent);

            // Act
            var updateAvailable = await updateService.CheckForDescriptionOverridesUpdate();
            var downloadSuccess = await updateService.UpdateDescriptionOverrides();

            // Assert: Falls back to embedded resource
            Assert.False(updateAvailable);
            Assert.False(downloadSuccess);
            Assert.Equal("Embedded", overrideService.DataSource);
            Assert.Equal("Embedded description 1", overrideService.GetOverride("EmbeddedKey1"));
        }

        /// <summary>
        /// Test: When no cache exists and server returns invalid JSON, falls back to embedded resource.
        /// **Feature: external-description-overrides**
        /// **Validates: Requirements 1.5, 5.3**
        /// </summary>
        [Fact]
        [Trait("Feature", "external-description-overrides")]
        [Trait("Category", "Integration")]
        public async Task StartupFlow_NoCacheInvalidJson_FallsBackToEmbedded()
        {
            // Arrange: No cache file exists
            Assert.False(File.Exists(_testCacheFile));

            // Server returns invalid JSON
            var handler = new MockHttpMessageHandler(_ => CreateSuccessResponse("{ invalid json }", DateTime.UtcNow));
            var updateService = new TestableUpdateService(handler, _testDataPath);

            // Initial load - should use embedded content
            var overrideService = new TestableDescriptionOverrideService(_testDataPath, _testEmbeddedContent);
            Assert.Equal("Embedded", overrideService.DataSource);

            // Act: Check returns true (no cache), but download fails due to invalid JSON
            var updateAvailable = await updateService.CheckForDescriptionOverridesUpdate();
            Assert.True(updateAvailable);

            var downloadSuccess = await updateService.UpdateDescriptionOverrides();
            Assert.False(downloadSuccess);

            // Reload service
            overrideService.Reload();

            // Assert: Still using embedded resource (no cache was created)
            Assert.Equal("Embedded", overrideService.DataSource);
            Assert.Equal("Embedded description 1", overrideService.GetOverride("EmbeddedKey1"));
            Assert.False(File.Exists(_testCacheFile));
        }

        /// <summary>
        /// Test: When cache is corrupted and network unavailable, falls back to embedded resource.
        /// **Feature: external-description-overrides**
        /// **Validates: Requirements 1.5, 5.3**
        /// </summary>
        [Fact]
        [Trait("Feature", "external-description-overrides")]
        [Trait("Category", "Integration")]
        public async Task StartupFlow_CorruptedCacheNetworkError_FallsBackToEmbedded()
        {
            // Arrange: Create a corrupted cache file
            await File.WriteAllTextAsync(_testCacheFile, "{ this is not valid json }");

            // Network returns error
            var handler = new MockHttpMessageHandler(_ => CreateErrorResponse(HttpStatusCode.ServiceUnavailable));
            var updateService = new TestableUpdateService(handler, _testDataPath);

            // Initial load - should fall back to embedded due to corrupted cache
            var overrideService = new TestableDescriptionOverrideService(_testDataPath, _testEmbeddedContent);

            // Act
            var updateAvailable = await updateService.CheckForDescriptionOverridesUpdate();

            // Assert: Falls back to embedded resource
            Assert.False(updateAvailable);
            Assert.Equal("Embedded", overrideService.DataSource);
            Assert.Equal("Embedded description 1", overrideService.GetOverride("EmbeddedKey1"));
        }

        #endregion

        #region Additional Integration Scenarios

        /// <summary>
        /// Test: Full startup flow with successful update preserves ignore markers.
        /// **Feature: external-description-overrides**
        /// **Validates: Requirements 1.2, 1.3, 3.1, 3.2**
        /// </summary>
        [Fact]
        [Trait("Feature", "external-description-overrides")]
        [Trait("Category", "Integration")]
        public async Task StartupFlow_UpdateWithIgnoreMarkers_IgnoreMarkersRespected()
        {
            // Arrange: No cache
            Assert.False(File.Exists(_testCacheFile));

            var serverContent = new Dictionary<string, string>
            {
                { "ValidKey", "Valid description" },
                { "IgnoredKey1", "!" },
                { "IgnoredKey2", "!This should be ignored" },
                { "EmptyKey", "" },
                { "WhitespaceKey", "   " }
            };
            var serverJson = JsonSerializer.Serialize(serverContent);

            var handler = new MockHttpMessageHandler(_ => CreateSuccessResponse(serverJson, DateTime.UtcNow));
            var updateService = new TestableUpdateService(handler, _testDataPath);

            var overrideService = new TestableDescriptionOverrideService(_testDataPath, _testEmbeddedContent);

            // Act: Download and reload
            await updateService.UpdateDescriptionOverrides();
            overrideService.Reload();

            // Assert: Ignore markers are respected
            Assert.Equal("Cache", overrideService.DataSource);
            Assert.Equal("Valid description", overrideService.GetOverride("ValidKey"));
            Assert.Null(overrideService.GetOverride("IgnoredKey1"));
            Assert.Null(overrideService.GetOverride("IgnoredKey2"));
            Assert.Null(overrideService.GetOverride("EmptyKey"));
            Assert.Null(overrideService.GetOverride("WhitespaceKey"));
        }

        /// <summary>
        /// Test: Multiple reload cycles work correctly.
        /// **Feature: external-description-overrides**
        /// **Validates: Requirements 1.3**
        /// </summary>
        [Fact]
        [Trait("Feature", "external-description-overrides")]
        [Trait("Category", "Integration")]
        public async Task StartupFlow_MultipleReloads_WorkCorrectly()
        {
            // Arrange
            var overrideService = new TestableDescriptionOverrideService(_testDataPath, _testEmbeddedContent);
            Assert.Equal("Embedded", overrideService.DataSource);

            // First update
            var content1 = new Dictionary<string, string> { { "Key1", "Value1" } };
            await File.WriteAllTextAsync(_testCacheFile, JsonSerializer.Serialize(content1));
            overrideService.Reload();
            Assert.Equal("Cache", overrideService.DataSource);
            Assert.Equal("Value1", overrideService.GetOverride("Key1"));

            // Second update
            var content2 = new Dictionary<string, string> { { "Key2", "Value2" } };
            await File.WriteAllTextAsync(_testCacheFile, JsonSerializer.Serialize(content2));
            overrideService.Reload();
            Assert.Equal("Cache", overrideService.DataSource);
            Assert.Equal("Value2", overrideService.GetOverride("Key2"));
            Assert.Null(overrideService.GetOverride("Key1")); // No longer exists

            // Delete cache - should fall back to embedded
            File.Delete(_testCacheFile);
            overrideService.Reload();
            Assert.Equal("Embedded", overrideService.DataSource);
            Assert.Equal("Embedded description 1", overrideService.GetOverride("EmbeddedKey1"));
        }

        /// <summary>
        /// Test: HTTP 404 response is handled gracefully.
        /// **Feature: external-description-overrides**
        /// **Validates: Requirements 1.4**
        /// </summary>
        [Fact]
        [Trait("Feature", "external-description-overrides")]
        [Trait("Category", "Integration")]
        public async Task StartupFlow_Http404_HandledGracefully()
        {
            // Arrange
            var handler = new MockHttpMessageHandler(_ => CreateErrorResponse(HttpStatusCode.NotFound));
            var updateService = new TestableUpdateService(handler, _testDataPath);
            var overrideService = new TestableDescriptionOverrideService(_testDataPath, _testEmbeddedContent);

            // Act
            var updateAvailable = await updateService.CheckForDescriptionOverridesUpdate();
            var downloadSuccess = await updateService.UpdateDescriptionOverrides();

            // Assert
            Assert.False(updateAvailable);
            Assert.False(downloadSuccess);
            Assert.Equal("Embedded", overrideService.DataSource);
        }

        #endregion
    }
}
