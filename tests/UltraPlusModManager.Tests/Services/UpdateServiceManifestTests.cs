using System.Collections.Concurrent;
using System.Net;
using System.Net.Http;
using System.Net.Http.Headers;
using System.Text;
using UltraPlusModManager.Services;
using Xunit;

namespace UltraPlusModManager.Tests.Services
{
    public class UpdateServiceManifestTests : IDisposable
    {
        private readonly string _testDataPath;

        public UpdateServiceManifestTests()
        {
            _testDataPath = Path.Combine(Path.GetTempPath(), $"ManifestUpdateTests_{Guid.NewGuid():N}");
            Directory.CreateDirectory(_testDataPath);
        }

        public void Dispose()
        {
            if (Directory.Exists(_testDataPath))
                Directory.Delete(_testDataPath, recursive: true);
        }

        [Fact]
        public async Task UpdateManifests_DownloadsOnce_ThenUsesIfNoneMatch304WithZeroWrites()
        {
            const string modsEtag = "\"mods-etag-v1\"";
            const string addonsEtag = "\"addons-etag-v1\"";
            const string modsJson = "{\"files\":[{\"filename\":\"Avowed Ultra Plus v1.7.0.zip\",\"url\":\"https://d25cpafae92g0h.cloudfront.net/mods/Avowed.zip\",\"size\":100,\"updated\":\"2026-12-04T11:50:00\"}]}";
            const string addonsJson = "{\"files\":[{\"filename\":\"Avowed Addon v1.0.0.zip\",\"url\":\"https://d25cpafae92g0h.cloudfront.net/addons/Avowed.zip\",\"size\":50,\"updated\":\"2026-12-04T11:50:00\"}]}";

            var requestCount = 0;
            var sawIfNoneMatch = new ConcurrentBag<string>();
            var handler = new StubHttpMessageHandler(req =>
            {
                Interlocked.Increment(ref requestCount);
                var isMods = req.RequestUri!.AbsolutePath.EndsWith("mods_manifest.json", StringComparison.OrdinalIgnoreCase);
                var expectedEtag = isMods ? modsEtag : addonsEtag;
                var sentEtag = req.Headers.IfNoneMatch.FirstOrDefault()?.ToString();
                if (!string.IsNullOrEmpty(sentEtag))
                    sawIfNoneMatch.Add(sentEtag);

                if (sentEtag == expectedEtag)
                {
                    var notModified = new HttpResponseMessage(HttpStatusCode.NotModified);
                    notModified.Headers.ETag = EntityTagHeaderValue.Parse(expectedEtag);
                    return Task.FromResult(notModified);
                }

                var ok = new HttpResponseMessage(HttpStatusCode.OK)
                {
                    Content = new StringContent(isMods ? modsJson : addonsJson, Encoding.UTF8, "application/json")
                };
                ok.Headers.ETag = EntityTagHeaderValue.Parse(expectedEtag);
                ok.Content.Headers.LastModified = new DateTimeOffset(2026, 12, 4, 16, 50, 0, TimeSpan.Zero);
                return Task.FromResult(ok);
            });

            using var client = new HttpClient(handler);
            var service = new UpdateService(client, _testDataPath);
            var updatedEvents = new List<string>();
            service.ManifestUpdated += name => updatedEvents.Add(name);

            // First call: single GET per manifest downloads both files and fires ManifestUpdated for each.
            Assert.True(await service.UpdateManifests());
            Assert.Equal(2, requestCount);
            Assert.Equal(new[] { "mods_manifest.json", "addons_manifest.json" }, updatedEvents);

            // Second call: sends If-None-Match, gets 304 Not Modified, fires no ManifestUpdated events.
            updatedEvents.Clear();
            Assert.True(await service.UpdateManifests());
            Assert.Equal(4, requestCount);
            Assert.Empty(updatedEvents);
            Assert.Contains(modsEtag, sawIfNoneMatch);
            Assert.Contains(addonsEtag, sawIfNoneMatch);
        }

        [Fact]
        public async Task UpdateManifests_FiresEventsOnlyAfterBothManifestsFinishWriting()
        {
            const string modsJson = "{\"files\":[{\"filename\":\"Avowed Ultra Plus v2.0.0.zip\",\"url\":\"https://d25cpafae92g0h.cloudfront.net/mods/Avowed.zip\",\"size\":100,\"updated\":\"2026-12-04T12:00:00\"}]}";
            const string addonsJson = "{\"files\":[{\"filename\":\"Avowed Addon v1.0.0.zip\",\"url\":\"https://d25cpafae92g0h.cloudfront.net/addons/Avowed.zip\",\"size\":50,\"updated\":\"2026-12-04T12:00:00\"}]}";

            var handler = new StubHttpMessageHandler(async req =>
            {
                var isMods = req.RequestUri!.AbsolutePath.EndsWith("mods_manifest.json", StringComparison.OrdinalIgnoreCase);
                if (isMods)
                {
                    // Simulate addons finishing well before the larger mods manifest.
                    await Task.Delay(100);
                }

                var ok = new HttpResponseMessage(HttpStatusCode.OK)
                {
                    Content = new StringContent(isMods ? modsJson : addonsJson, Encoding.UTF8, "application/json")
                };
                ok.Headers.ETag = EntityTagHeaderValue.Parse(isMods ? "\"mods-v2\"" : "\"addons-v2\"");
                return ok;
            });

            using var client = new HttpClient(handler);
            var service = new UpdateService(client, _testDataPath);
            var modsFileExistedWhenFirstEventFired = false;
            var addonsFileExistedWhenFirstEventFired = false;
            var eventCount = 0;

            service.ManifestUpdated += _ =>
            {
                if (Interlocked.Increment(ref eventCount) == 1)
                {
                    modsFileExistedWhenFirstEventFired = File.Exists(Path.Combine(_testDataPath, "mods_manifest.json"));
                    addonsFileExistedWhenFirstEventFired = File.Exists(Path.Combine(_testDataPath, "addons_manifest.json"));
                }
            };

            Assert.True(await service.UpdateManifests());
            Assert.Equal(2, eventCount);
            Assert.True(modsFileExistedWhenFirstEventFired);
            Assert.True(addonsFileExistedWhenFirstEventFired);
        }

        [Fact]
        public async Task UpdateManifests_CoalescesConcurrentCallsIntoSingleNetworkPass()
        {
            const string emptyManifest = "{\"files\":[]}";
            var requestCount = 0;

            var handler = new StubHttpMessageHandler(async req =>
            {
                Interlocked.Increment(ref requestCount);
                await Task.Delay(80);
                var ok = new HttpResponseMessage(HttpStatusCode.OK)
                {
                    Content = new StringContent(emptyManifest, Encoding.UTF8, "application/json")
                };
                ok.Headers.ETag = EntityTagHeaderValue.Parse("\"v1\"");
                return ok;
            });

            using var client = new HttpClient(handler);
            var service = new UpdateService(client, _testDataPath);

            var tasks = Enumerable.Range(0, 5).Select(_ => service.UpdateManifests()).ToArray();
            var results = await Task.WhenAll(tasks);

            Assert.All(results, r => Assert.True(r));
            Assert.Equal(2, requestCount); // 1 mods_manifest + 1 addons_manifest across all 5 callers
        }

        [Fact]
        public async Task UpdateManifestsIfStaleAsync_RespectsCooldownInterval()
        {
            const string emptyManifest = "{\"files\":[]}";
            var now = new DateTimeOffset(2026, 12, 4, 17, 0, 0, TimeSpan.Zero);
            var requestCount = 0;

            var handler = new StubHttpMessageHandler(req =>
            {
                Interlocked.Increment(ref requestCount);
                if (req.Headers.IfNoneMatch.Any())
                    return Task.FromResult(new HttpResponseMessage(HttpStatusCode.NotModified));

                var ok = new HttpResponseMessage(HttpStatusCode.OK)
                {
                    Content = new StringContent(emptyManifest, Encoding.UTF8, "application/json")
                };
                ok.Headers.ETag = EntityTagHeaderValue.Parse("\"v1\"");
                return Task.FromResult(ok);
            });

            using var client = new HttpClient(handler);
            var service = new UpdateService(client, _testDataPath, () => now);

            // Initial fetch runs
            Assert.True(await service.UpdateManifestsIfStaleAsync(TimeSpan.FromMinutes(5)));
            Assert.Equal(2, requestCount);

            // 2 minutes later: within cooldown -> zero network calls
            now = now.AddMinutes(2);
            Assert.True(await service.UpdateManifestsIfStaleAsync(TimeSpan.FromMinutes(5)));
            Assert.Equal(2, requestCount);

            // 6 minutes after initial fetch: stale -> issues conditional 304 check
            now = now.AddMinutes(4);
            Assert.True(await service.UpdateManifestsIfStaleAsync(TimeSpan.FromMinutes(5)));
            Assert.Equal(4, requestCount);
        }

        [Fact]
        public async Task ModVersionService_CachesManifestAndReloadsWhenFileUpdatedConcurrently()
        {
            var manifestPath = Path.Combine(_testDataPath, "mods_manifest.json");
            const string v1Json = "{\"files\":[{\"filename\":\"Avowed Ultra Plus v1.6.0.zip\",\"url\":\"https://d25cpafae92g0h.cloudfront.net/mods/Avowed16.zip\",\"size\":100,\"updated\":\"2026-12-01T10:00:00\"}]}";
            const string v2Json = "{\"files\":[{\"filename\":\"Avowed Ultra Plus v1.7.0.zip\",\"url\":\"https://d25cpafae92g0h.cloudfront.net/mods/Avowed17.zip\",\"size\":120,\"updated\":\"2026-12-04T11:50:00\"}]}";

            await AtomicFile.WriteAllTextAsync(manifestPath, v1Json);

            using var versionService = new ModVersionService(dataPath: _testDataPath);
            var first = await versionService.GetLast5VersionsAsync("Avowed");
            Assert.Single(first);
            Assert.Equal("1.6.0", first[0].Version);

            // Hold a read handle open briefly while atomically replacing the manifest to verify
            // AtomicFile's transient move retry recovers cleanly instead of failing with access denied.
            var readerOpened = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
            var readerTask = Task.Run(async () =>
            {
                await using var readerStream = new FileStream(
                    manifestPath, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
                readerOpened.SetResult();
                await Task.Delay(30);
            });

            await readerOpened.Task;
            await AtomicFile.WriteAllTextAsync(manifestPath, v2Json);
            await readerTask;

            versionService.InvalidateCache("mods_manifest.json");
            var second = await versionService.GetLast5VersionsAsync("Avowed");
            Assert.Single(second);
            Assert.Equal("1.7.0", second[0].Version);
        }

        private sealed class StubHttpMessageHandler : HttpMessageHandler
        {
            private readonly Func<HttpRequestMessage, Task<HttpResponseMessage>> _handler;

            public StubHttpMessageHandler(Func<HttpRequestMessage, Task<HttpResponseMessage>> handler)
            {
                _handler = handler;
            }

            protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
            {
                return _handler(request);
            }
        }
    }
}
