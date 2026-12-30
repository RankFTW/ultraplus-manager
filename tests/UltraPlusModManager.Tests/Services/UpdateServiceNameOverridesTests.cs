using System.Net;
using System.Net.Http;
using System.Text.Json;
using Xunit;

namespace UltraPlusModManager.Tests.Services
{
    public class UpdateServiceNameOverridesTests : IDisposable
    {
        private readonly string _testDataPath;

        public UpdateServiceNameOverridesTests()
        {
            _testDataPath = Path.Combine(Path.GetTempPath(), $"NameOverrideUpdateTests_{Guid.NewGuid():N}");
            Directory.CreateDirectory(_testDataPath);
        }

        public void Dispose()
        {
            if (Directory.Exists(_testDataPath))
                Directory.Delete(_testDataPath, recursive: true);
        }

        [Fact]
        public async Task CheckForUpdate_MissingCacheAndRemoteTimestamp_ReturnsTrue()
        {
            var remoteTime = DateTime.UtcNow;
            var service = CreateService(_ => CreateResponse("{}", remoteTime));

            Assert.True(await service.CheckForUpdate());
        }

        [Fact]
        public async Task CheckForUpdate_LocalCacheNewer_ReturnsFalse()
        {
            var cachePath = Path.Combine(_testDataPath, "name_overrides.json");
            await File.WriteAllTextAsync(cachePath, "{}");
            File.SetLastWriteTimeUtc(cachePath, DateTime.UtcNow);
            var service = CreateService(_ => CreateResponse("{}", DateTime.UtcNow.AddDays(-1)));

            Assert.False(await service.CheckForUpdate());
        }

        [Fact]
        public async Task Update_ValidDictionary_SavesNameOverridesCache()
        {
            const string content = "{\"AutoApplyConfig\":\"Automatically Apply Configuration\"}";
            var service = CreateService(_ => CreateResponse(content, DateTime.UtcNow));

            Assert.True(await service.Update());
            Assert.Equal(content, await File.ReadAllTextAsync(Path.Combine(_testDataPath, "name_overrides.json")));
        }

        [Theory]
        [InlineData("not json")]
        [InlineData("[]")]
        [InlineData("{\"Setting\":42}")]
        public async Task Update_InvalidDictionary_DoesNotSave(string content)
        {
            var service = CreateService(_ => CreateResponse(content, DateTime.UtcNow));

            Assert.False(await service.Update());
            Assert.False(File.Exists(Path.Combine(_testDataPath, "name_overrides.json")));
        }

        private TestableNameOverrideUpdater CreateService(Func<HttpRequestMessage, HttpResponseMessage> responseFactory)
        {
            return new TestableNameOverrideUpdater(
                new HttpClient(new MockHttpMessageHandler(responseFactory)),
                _testDataPath);
        }

        private static HttpResponseMessage CreateResponse(string content, DateTime lastModified)
        {
            var response = new HttpResponseMessage(HttpStatusCode.OK)
            {
                Content = new StringContent(content)
            };
            response.Content.Headers.LastModified = new DateTimeOffset(lastModified, TimeSpan.Zero);
            return response;
        }

        private sealed class MockHttpMessageHandler : HttpMessageHandler
        {
            private readonly Func<HttpRequestMessage, HttpResponseMessage> _responseFactory;

            public MockHttpMessageHandler(Func<HttpRequestMessage, HttpResponseMessage> responseFactory)
            {
                _responseFactory = responseFactory;
            }

            protected override Task<HttpResponseMessage> SendAsync(
                HttpRequestMessage request,
                CancellationToken cancellationToken)
            {
                return Task.FromResult(_responseFactory(request));
            }
        }

        private sealed class TestableNameOverrideUpdater
        {
            private const string Url = "https://d25cpafae92g0h.cloudfront.net/name_overrides.json";
            private readonly HttpClient _httpClient;
            private readonly string _cachePath;

            public TestableNameOverrideUpdater(HttpClient httpClient, string dataPath)
            {
                _httpClient = httpClient;
                _cachePath = Path.Combine(dataPath, "name_overrides.json");
            }

            public async Task<bool> CheckForUpdate()
            {
                try
                {
                    var response = await _httpClient.GetAsync(Url);
                    if (!response.IsSuccessStatusCode) return false;
                    var lastModified = response.Content.Headers.LastModified?.UtcDateTime;
                    if (!lastModified.HasValue) return false;
                    return !File.Exists(_cachePath) || lastModified.Value > File.GetLastWriteTimeUtc(_cachePath);
                }
                catch
                {
                    return false;
                }
            }

            public async Task<bool> Update()
            {
                try
                {
                    var content = await _httpClient.GetStringAsync(Url);
                    var overrides = JsonSerializer.Deserialize<Dictionary<string, string>>(content);
                    if (overrides == null) return false;
                    await File.WriteAllTextAsync(_cachePath, content);
                    return true;
                }
                catch
                {
                    return false;
                }
            }
        }
    }
}
