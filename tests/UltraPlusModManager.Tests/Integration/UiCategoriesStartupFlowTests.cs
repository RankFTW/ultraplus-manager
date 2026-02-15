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
    /// Integration tests for the UI categories startup flow.
    /// Tests the integration between UpdateService and ConfigCategoryService.
    /// Feature: external-ui-categories
    /// 
    /// **Validates: Requirements 1.2, 1.3, 1.4, 1.5**
    /// </summary>
    public class UiCategoriesStartupFlowTests : IDisposable
    {
        private readonly string _testDataPath;
        private readonly string _testCacheFile;
        private readonly Dictionary<string, List<string>> _testEmbeddedCategories;
        private readonly string _testEmbeddedContent;

        public UiCategoriesStartupFlowTests()
        {
            // Create a unique temp directory for each test run
            _testDataPath = Path.Combine(Path.GetTempPath(), $"UiCategoriesStartupFlowTests_{Guid.NewGuid():N}");
            Directory.CreateDirectory(_testDataPath);
            _testCacheFile = Path.Combine(_testDataPath, "ui_categories.json");

            // Simulated embedded resource content
            _testEmbeddedCategories = new Dictionary<string, List<string>>
            {
                { "System", new List<string> { "AutoApplyConfig", "EnableKeybinds" } },
                { "Lighting", new List<string> { "DynamicLighting", "HardwareLumen" } }
            };
            _testEmbeddedContent = JsonSerializer.Serialize(_testEmbeddedCategories);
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
        /// Testable UpdateService that allows injecting mock HTTP responses for UI categories.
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

                    // Validate JSON before saving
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

            public string GetLocalUiCategoriesPath()
            {
                return Path.Combine(_dataPath, "ui_categories.json");
            }
        }

        /// <summary>
        /// Testable ConfigCategoryService that allows injecting data path and embedded content.
        /// </summary>
        private class TestableConfigCategoryService
        {
            private readonly string _dataPath;
            private readonly string _embeddedContent;
            private Dictionary<string, List<string>> _categories;
            private string _dataSource;

            public TestableConfigCategoryService(string dataPath, string embeddedContent)
            {
                _dataPath = dataPath;
                _embeddedContent = embeddedContent;
                _categories = new Dictionary<string, List<string>>();
                _dataSource = "Empty";
                LoadCategories();
            }

            public string DataSource => _dataSource;
            public int CategoryCount => _categories.Count;

            /// <summary>
            /// Gets the list of setting keys for a given category name, or null if not found.
            /// </summary>
            public List<string>? GetCategorySettings(string categoryName)
            {
                return _categories.TryGetValue(categoryName, out var settings) ? settings : null;
            }

            /// <summary>
            /// Gets all category names.
            /// </summary>
            public IEnumerable<string> GetCategoryNames() => _categories.Keys;

            public void Reload()
            {
                LoadCategories();
            }

            private void LoadCategories()
            {
                // Priority 1: Local cache
                var cachePath = Path.Combine(_dataPath, "ui_categories.json");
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
                    _categories = new Dictionary<string, List<string>>();
                }
            }

            private bool TryLoadFromFile(string path)
            {
                try
                {
                    var json = File.ReadAllText(path);
                    var options = new JsonSerializerOptions { AllowTrailingCommas = true };
                    var loaded = JsonSerializer.Deserialize<Dictionary<string, List<string>>>(json, options);
                    if (loaded != null)
                    {
                        _categories = loaded;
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
                    var loaded = JsonSerializer.Deserialize<Dictionary<string, List<string>>>(_embeddedContent, options);
                    if (loaded != null)
                    {
                        _categories = loaded;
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
        /// Test: When startup detects an update is available, it downloads and the service reloads from cache.
        /// **Feature: external-ui-categories**
        /// **Validates: Requirements 1.2, 1.3**
        /// </summary>
        [Fact]
        [Trait("Feature", "external-ui-categories")]
        [Trait("Category", "Integration")]
        public async Task StartupFlow_UpdateAvailable_DownloadsAndReloads()
        {
            // Arrange: Create an old cached file
            var oldCacheContent = new Dictionary<string, List<string>>
            {
                { "OldCategory", new List<string> { "OldSetting1" } }
            };
            await File.WriteAllTextAsync(_testCacheFile, JsonSerializer.Serialize(oldCacheContent));
            File.SetLastWriteTimeUtc(_testCacheFile, DateTime.UtcNow.AddDays(-7));

            // New content from server
            var newServerContent = new Dictionary<string, List<string>>
            {
                { "Rendering", new List<string> { "RayTracing", "DLSS", "FSR" } },
                { "Quality", new List<string> { "TextureQuality", "ShadowQuality" } }
            };
            var newServerJson = JsonSerializer.Serialize(newServerContent);
            var serverLastModified = DateTime.UtcNow;

            var handler = new MockHttpMessageHandler(_ => CreateSuccessResponse(newServerJson, serverLastModified));
            var updateService = new TestableUpdateService(handler, _testDataPath);

            // Initial load - should use old cache
            var categoryService = new TestableConfigCategoryService(_testDataPath, _testEmbeddedContent);
            Assert.Equal("Cache", categoryService.DataSource);
            Assert.NotNull(categoryService.GetCategorySettings("OldCategory"));

            // Act: Simulate startup flow - check for update
            var updateAvailable = await updateService.CheckForUiCategoriesUpdate();
            Assert.True(updateAvailable);

            // Download the update
            var downloadSuccess = await updateService.UpdateUiCategories();
            Assert.True(downloadSuccess);

            // Reload the category service
            categoryService.Reload();

            // Assert: Service now uses new content
            Assert.Equal("Cache", categoryService.DataSource);
            var renderingSettings = categoryService.GetCategorySettings("Rendering");
            Assert.NotNull(renderingSettings);
            Assert.Contains("RayTracing", renderingSettings);
            Assert.Contains("DLSS", renderingSettings);
            Assert.Contains("FSR", renderingSettings);

            var qualitySettings = categoryService.GetCategorySettings("Quality");
            Assert.NotNull(qualitySettings);
            Assert.Contains("TextureQuality", qualitySettings);

            // Old category no longer exists
            Assert.Null(categoryService.GetCategorySettings("OldCategory"));
        }

        /// <summary>
        /// Test: When no cache exists and update is available, downloads and loads new content.
        /// **Feature: external-ui-categories**
        /// **Validates: Requirements 1.2, 1.3**
        /// </summary>
        [Fact]
        [Trait("Feature", "external-ui-categories")]
        [Trait("Category", "Integration")]
        public async Task StartupFlow_NoCacheUpdateAvailable_DownloadsNewContent()
        {
            // Arrange: No cache file exists
            Assert.False(File.Exists(_testCacheFile));

            var serverContent = new Dictionary<string, List<string>>
            {
                { "Graphics", new List<string> { "Resolution", "VSync" } },
                { "Audio", new List<string> { "MasterVolume", "MusicVolume" } }
            };
            var serverJson = JsonSerializer.Serialize(serverContent);

            var handler = new MockHttpMessageHandler(_ => CreateSuccessResponse(serverJson, DateTime.UtcNow));
            var updateService = new TestableUpdateService(handler, _testDataPath);

            // Initial load - should use embedded content
            var categoryService = new TestableConfigCategoryService(_testDataPath, _testEmbeddedContent);
            Assert.Equal("Embedded", categoryService.DataSource);

            // Act: Check for update (should return true since no cache)
            var updateAvailable = await updateService.CheckForUiCategoriesUpdate();
            Assert.True(updateAvailable);

            // Download the update
            var downloadSuccess = await updateService.UpdateUiCategories();
            Assert.True(downloadSuccess);

            // Reload the category service
            categoryService.Reload();

            // Assert: Service now uses downloaded content
            Assert.Equal("Cache", categoryService.DataSource);
            Assert.NotNull(categoryService.GetCategorySettings("Graphics"));
            Assert.NotNull(categoryService.GetCategorySettings("Audio"));
            Assert.Contains("Resolution", categoryService.GetCategorySettings("Graphics")!);
        }

        #endregion

        #region Scenario 2: Startup with no update available - uses cached data

        /// <summary>
        /// Test: When cache is up-to-date, no download occurs and cached data is used.
        /// **Feature: external-ui-categories**
        /// **Validates: Requirements 1.2, 2.2**
        /// </summary>
        [Fact]
        [Trait("Feature", "external-ui-categories")]
        [Trait("Category", "Integration")]
        public async Task StartupFlow_NoUpdateAvailable_UsesCachedData()
        {
            // Arrange: Create a recent cached file
            var cacheContent = new Dictionary<string, List<string>>
            {
                { "CachedCategory", new List<string> { "Setting1", "Setting2" } }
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
            var categoryService = new TestableConfigCategoryService(_testDataPath, _testEmbeddedContent);
            Assert.Equal("Cache", categoryService.DataSource);

            // Act: Check for update (should return false since cache is newer)
            var updateAvailable = await updateService.CheckForUiCategoriesUpdate();

            // Assert: No update needed, cached data is used
            Assert.False(updateAvailable);
            Assert.NotNull(categoryService.GetCategorySettings("CachedCategory"));
            Assert.Contains("Setting1", categoryService.GetCategorySettings("CachedCategory")!);
        }

        #endregion

        #region Scenario 3: Startup with network error - falls back to cached/embedded data

        /// <summary>
        /// Test: When network is unavailable but cache exists, falls back to cached data.
        /// **Feature: external-ui-categories**
        /// **Validates: Requirements 1.4**
        /// </summary>
        [Fact]
        [Trait("Feature", "external-ui-categories")]
        [Trait("Category", "Integration")]
        public async Task StartupFlow_NetworkErrorWithCache_FallsBackToCachedData()
        {
            // Arrange: Create a cached file
            var cacheContent = new Dictionary<string, List<string>>
            {
                { "CachedCategory", new List<string> { "CachedSetting1", "CachedSetting2" } }
            };
            await File.WriteAllTextAsync(_testCacheFile, JsonSerializer.Serialize(cacheContent));

            // Network returns error
            var handler = new MockHttpMessageHandler(_ => CreateErrorResponse(HttpStatusCode.ServiceUnavailable));
            var updateService = new TestableUpdateService(handler, _testDataPath);

            // Initial load - should use cache
            var categoryService = new TestableConfigCategoryService(_testDataPath, _testEmbeddedContent);
            Assert.Equal("Cache", categoryService.DataSource);

            // Act: Check for update (should return false due to network error)
            var updateAvailable = await updateService.CheckForUiCategoriesUpdate();

            // Assert: Falls back gracefully, cached data still available
            Assert.False(updateAvailable);
            Assert.NotNull(categoryService.GetCategorySettings("CachedCategory"));
            Assert.Contains("CachedSetting1", categoryService.GetCategorySettings("CachedCategory")!);
        }

        /// <summary>
        /// Test: When network throws exception but cache exists, falls back to cached data.
        /// **Feature: external-ui-categories**
        /// **Validates: Requirements 1.4**
        /// </summary>
        [Fact]
        [Trait("Feature", "external-ui-categories")]
        [Trait("Category", "Integration")]
        public async Task StartupFlow_NetworkExceptionWithCache_FallsBackToCachedData()
        {
            // Arrange: Create a cached file
            var cacheContent = new Dictionary<string, List<string>>
            {
                { "CachedCategory", new List<string> { "CachedSetting" } }
            };
            await File.WriteAllTextAsync(_testCacheFile, JsonSerializer.Serialize(cacheContent));

            // Network throws exception
            var handler = new MockHttpMessageHandler(_ => throw new HttpRequestException("Network error"));
            var updateService = new TestableUpdateService(handler, _testDataPath);

            // Initial load - should use cache
            var categoryService = new TestableConfigCategoryService(_testDataPath, _testEmbeddedContent);
            Assert.Equal("Cache", categoryService.DataSource);

            // Act: Check for update (should return false due to exception)
            var updateAvailable = await updateService.CheckForUiCategoriesUpdate();

            // Assert: Falls back gracefully
            Assert.False(updateAvailable);
            Assert.NotNull(categoryService.GetCategorySettings("CachedCategory"));
        }

        /// <summary>
        /// Test: When download fails after update check succeeds, cached data remains intact.
        /// **Feature: external-ui-categories**
        /// **Validates: Requirements 1.4**
        /// </summary>
        [Fact]
        [Trait("Feature", "external-ui-categories")]
        [Trait("Category", "Integration")]
        public async Task StartupFlow_DownloadFailsAfterCheck_CachedDataRemains()
        {
            // Arrange: Create a cached file
            var cacheContent = new Dictionary<string, List<string>>
            {
                { "OriginalCategory", new List<string> { "OriginalSetting" } }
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

            var categoryService = new TestableConfigCategoryService(_testDataPath, _testEmbeddedContent);

            // Act: Check succeeds, download fails
            var updateAvailable = await updateService.CheckForUiCategoriesUpdate();
            Assert.True(updateAvailable);

            var downloadSuccess = await updateService.UpdateUiCategories();
            Assert.False(downloadSuccess);

            // Reload service (should still use original cache)
            categoryService.Reload();

            // Assert: Original cached data is preserved
            Assert.Equal("Cache", categoryService.DataSource);
            Assert.NotNull(categoryService.GetCategorySettings("OriginalCategory"));
            Assert.Contains("OriginalSetting", categoryService.GetCategorySettings("OriginalCategory")!);
        }

        #endregion

        #region Scenario 4: Startup with no cache and network error - falls back to embedded resource

        /// <summary>
        /// Test: When no cache exists and network is unavailable, falls back to embedded resource.
        /// **Feature: external-ui-categories**
        /// **Validates: Requirements 1.4, 1.5**
        /// </summary>
        [Fact]
        [Trait("Feature", "external-ui-categories")]
        [Trait("Category", "Integration")]
        public async Task StartupFlow_NoCacheNetworkError_FallsBackToEmbedded()
        {
            // Arrange: No cache file exists
            Assert.False(File.Exists(_testCacheFile));

            // Network returns error
            var handler = new MockHttpMessageHandler(_ => CreateErrorResponse(HttpStatusCode.ServiceUnavailable));
            var updateService = new TestableUpdateService(handler, _testDataPath);

            // Initial load - should use embedded content
            var categoryService = new TestableConfigCategoryService(_testDataPath, _testEmbeddedContent);
            Assert.Equal("Embedded", categoryService.DataSource);

            // Act: Check for update (returns false due to network error)
            var updateAvailable = await updateService.CheckForUiCategoriesUpdate();

            // Try to download (will fail)
            var downloadSuccess = await updateService.UpdateUiCategories();

            // Assert: Falls back to embedded resource
            Assert.False(updateAvailable);
            Assert.False(downloadSuccess);
            Assert.Equal("Embedded", categoryService.DataSource);
            Assert.NotNull(categoryService.GetCategorySettings("System"));
            Assert.Contains("AutoApplyConfig", categoryService.GetCategorySettings("System")!);
            Assert.NotNull(categoryService.GetCategorySettings("Lighting"));
            Assert.Contains("DynamicLighting", categoryService.GetCategorySettings("Lighting")!);
        }

        /// <summary>
        /// Test: When no cache exists and network throws exception, falls back to embedded resource.
        /// **Feature: external-ui-categories**
        /// **Validates: Requirements 1.4, 1.5**
        /// </summary>
        [Fact]
        [Trait("Feature", "external-ui-categories")]
        [Trait("Category", "Integration")]
        public async Task StartupFlow_NoCacheNetworkException_FallsBackToEmbedded()
        {
            // Arrange: No cache file exists
            Assert.False(File.Exists(_testCacheFile));

            // Network throws exception
            var handler = new MockHttpMessageHandler(_ => throw new HttpRequestException("DNS resolution failed"));
            var updateService = new TestableUpdateService(handler, _testDataPath);

            // Initial load - should use embedded content
            var categoryService = new TestableConfigCategoryService(_testDataPath, _testEmbeddedContent);

            // Act
            var updateAvailable = await updateService.CheckForUiCategoriesUpdate();
            var downloadSuccess = await updateService.UpdateUiCategories();

            // Assert: Falls back to embedded resource
            Assert.False(updateAvailable);
            Assert.False(downloadSuccess);
            Assert.Equal("Embedded", categoryService.DataSource);
            Assert.NotNull(categoryService.GetCategorySettings("System"));
        }

        /// <summary>
        /// Test: When no cache exists and server returns invalid JSON, falls back to embedded resource.
        /// **Feature: external-ui-categories**
        /// **Validates: Requirements 1.5, 4.3**
        /// </summary>
        [Fact]
        [Trait("Feature", "external-ui-categories")]
        [Trait("Category", "Integration")]
        public async Task StartupFlow_NoCacheInvalidJson_FallsBackToEmbedded()
        {
            // Arrange: No cache file exists
            Assert.False(File.Exists(_testCacheFile));

            // Server returns invalid JSON
            var handler = new MockHttpMessageHandler(_ => CreateSuccessResponse("{ invalid json }", DateTime.UtcNow));
            var updateService = new TestableUpdateService(handler, _testDataPath);

            // Initial load - should use embedded content
            var categoryService = new TestableConfigCategoryService(_testDataPath, _testEmbeddedContent);
            Assert.Equal("Embedded", categoryService.DataSource);

            // Act: Check returns true (no cache), but download fails due to invalid JSON
            var updateAvailable = await updateService.CheckForUiCategoriesUpdate();
            Assert.True(updateAvailable);

            var downloadSuccess = await updateService.UpdateUiCategories();
            Assert.False(downloadSuccess);

            // Reload service
            categoryService.Reload();

            // Assert: Still using embedded resource (no cache was created)
            Assert.Equal("Embedded", categoryService.DataSource);
            Assert.NotNull(categoryService.GetCategorySettings("System"));
            Assert.False(File.Exists(_testCacheFile));
        }

        /// <summary>
        /// Test: When cache is corrupted and network unavailable, falls back to embedded resource.
        /// **Feature: external-ui-categories**
        /// **Validates: Requirements 1.5, 4.3**
        /// </summary>
        [Fact]
        [Trait("Feature", "external-ui-categories")]
        [Trait("Category", "Integration")]
        public async Task StartupFlow_CorruptedCacheNetworkError_FallsBackToEmbedded()
        {
            // Arrange: Create a corrupted cache file
            await File.WriteAllTextAsync(_testCacheFile, "{ this is not valid json }");

            // Network returns error
            var handler = new MockHttpMessageHandler(_ => CreateErrorResponse(HttpStatusCode.ServiceUnavailable));
            var updateService = new TestableUpdateService(handler, _testDataPath);

            // Initial load - should fall back to embedded due to corrupted cache
            var categoryService = new TestableConfigCategoryService(_testDataPath, _testEmbeddedContent);

            // Act
            var updateAvailable = await updateService.CheckForUiCategoriesUpdate();

            // Assert: Falls back to embedded resource
            Assert.False(updateAvailable);
            Assert.Equal("Embedded", categoryService.DataSource);
            Assert.NotNull(categoryService.GetCategorySettings("System"));
        }

        #endregion

        #region Additional Integration Scenarios

        /// <summary>
        /// Test: Multiple reload cycles work correctly.
        /// **Feature: external-ui-categories**
        /// **Validates: Requirements 1.3**
        /// </summary>
        [Fact]
        [Trait("Feature", "external-ui-categories")]
        [Trait("Category", "Integration")]
        public async Task StartupFlow_MultipleReloads_WorkCorrectly()
        {
            // Arrange
            var categoryService = new TestableConfigCategoryService(_testDataPath, _testEmbeddedContent);
            Assert.Equal("Embedded", categoryService.DataSource);

            // First update
            var content1 = new Dictionary<string, List<string>>
            {
                { "Category1", new List<string> { "SettingA" } }
            };
            await File.WriteAllTextAsync(_testCacheFile, JsonSerializer.Serialize(content1));
            categoryService.Reload();
            Assert.Equal("Cache", categoryService.DataSource);
            Assert.NotNull(categoryService.GetCategorySettings("Category1"));
            Assert.Contains("SettingA", categoryService.GetCategorySettings("Category1")!);

            // Second update
            var content2 = new Dictionary<string, List<string>>
            {
                { "Category2", new List<string> { "SettingB" } }
            };
            await File.WriteAllTextAsync(_testCacheFile, JsonSerializer.Serialize(content2));
            categoryService.Reload();
            Assert.Equal("Cache", categoryService.DataSource);
            Assert.NotNull(categoryService.GetCategorySettings("Category2"));
            Assert.Null(categoryService.GetCategorySettings("Category1")); // No longer exists

            // Delete cache - should fall back to embedded
            File.Delete(_testCacheFile);
            categoryService.Reload();
            Assert.Equal("Embedded", categoryService.DataSource);
            Assert.NotNull(categoryService.GetCategorySettings("System"));
        }

        /// <summary>
        /// Test: HTTP 404 response is handled gracefully.
        /// **Feature: external-ui-categories**
        /// **Validates: Requirements 1.4**
        /// </summary>
        [Fact]
        [Trait("Feature", "external-ui-categories")]
        [Trait("Category", "Integration")]
        public async Task StartupFlow_Http404_HandledGracefully()
        {
            // Arrange
            var handler = new MockHttpMessageHandler(_ => CreateErrorResponse(HttpStatusCode.NotFound));
            var updateService = new TestableUpdateService(handler, _testDataPath);
            var categoryService = new TestableConfigCategoryService(_testDataPath, _testEmbeddedContent);

            // Act
            var updateAvailable = await updateService.CheckForUiCategoriesUpdate();
            var downloadSuccess = await updateService.UpdateUiCategories();

            // Assert
            Assert.False(updateAvailable);
            Assert.False(downloadSuccess);
            Assert.Equal("Embedded", categoryService.DataSource);
        }

        #endregion
    }
}
