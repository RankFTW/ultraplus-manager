using System;
using System.Collections.Generic;
using System.IO;
using System.Net;
using System.Net.Http;
using System.Security.Cryptography;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using UltraPlusManager.Linux.Models;
using UltraPlusManager.Linux.Services;
using Xunit;

namespace UltraPlusManager.Linux.Tests.Properties;

public sealed class ThumbnailServiceTests : IDisposable
{
    private readonly string _root = Path.Combine(Path.GetTempPath(), "LinuxThumbnailServiceTests", Guid.NewGuid().ToString("N"));

    [Fact]
    public async Task SyncMissingThumbnailsAsync_ParsesLowercaseCloudFrontManifestAndDownloadsSupportedGames()
    {
        var dataDir = Path.Combine(_root, "Data");
        var packagedDir = Path.Combine(_root, "Assets", "Thumbnails");
        Directory.CreateDirectory(dataDir);
        Directory.CreateDirectory(packagedDir);

        var jpegBytes = new byte[] { 0xFF, 0xD8, 0xFF, 0xE0, 0x00, 0x10, 0x4A, 0x46, 0x49, 0x46 };
        var sha256 = Convert.ToHexString(SHA256.HashData(jpegBytes)).ToLowerInvariant();

        // Exact lowercase JSON format served by CloudFront thumbnails/manifest.json
        var manifestJson = $$"""
        {
          "thumbnails": [
            {
              "filename": "TheWitcher3.jpg",
              "url": "https://ultra-plus-mods.s3.amazonaws.com/thumbnails/TheWitcher3.jpg",
              "size": {{jpegBytes.Length}},
              "sha256": "{{sha256}}",
              "updated": "2026-01-01T00:00:00"
            }
          ]
        }
        """;

        using var http = new HttpClient(new StubHandler(req =>
        {
            var url = req.RequestUri!.ToString();
            if (url.Contains("manifest.json", StringComparison.OrdinalIgnoreCase))
            {
                return new HttpResponseMessage(HttpStatusCode.OK)
                {
                    Content = new StringContent(manifestJson, Encoding.UTF8, "application/json")
                };
            }
            if (url.EndsWith("/TheWitcher3.jpg", StringComparison.OrdinalIgnoreCase))
            {
                return new HttpResponseMessage(HttpStatusCode.OK)
                {
                    Content = new ByteArrayContent(jpegBytes)
                };
            }
            return new HttpResponseMessage(HttpStatusCode.NotFound);
        }));

        using var service = new ThumbnailService(new TestPaths(dataDir), http, packagedDir);
        var updatedFired = 0;
        service.ThumbnailsUpdated += () => updatedFired++;

        var games = new[]
        {
            new Game { Name = "TheWitcher3", DisplayName = "The Witcher 3", IsInstalled = true, Platform = "Steam" }
        };

        Assert.Null(service.GetThumbnailPath("TheWitcher3"));

        var synced = await service.SyncMissingThumbnailsAsync(games);
        Assert.True(synced);
        Assert.True(updatedFired >= 1);

        var resolved = service.GetThumbnailPath("TheWitcher3");
        Assert.NotNull(resolved);
        Assert.True(File.Exists(resolved));
        Assert.Equal(jpegBytes, File.ReadAllBytes(resolved!));

        // Second sync with matching SHA-256 should skip re-downloading
        Assert.False(await service.SyncMissingThumbnailsAsync(games));
    }

    [Fact]
    public async Task SyncMissingThumbnailsAsync_MatchesManifestCaseInsensitively_AndFallsBackToSteamArtwork()
    {
        var dataDir = Path.Combine(_root, "Data");
        var packagedDir = Path.Combine(_root, "Assets", "Thumbnails");
        Directory.CreateDirectory(dataDir);
        Directory.CreateDirectory(packagedDir);

        var s3Bytes = new byte[] { 0xFF, 0xD8, 0xFF, 0xE0, 0x01, 0x02 };
        var s3Hash = Convert.ToHexString(SHA256.HashData(s3Bytes)).ToLowerInvariant();
        var steamBytes = new byte[] { 0xFF, 0xD8, 0xFF, 0xE0, 0x09, 0x08, 0xFF, 0xD9 };

        var manifestJson = $$"""
        {
          "thumbnails": [
            {
              "filename": "RuneScape.jpg",
              "url": "https://d25cpafae92g0h.cloudfront.net/thumbnails/RuneScape.jpg",
              "size": {{s3Bytes.Length}},
              "sha256": "{{s3Hash}}"
            }
          ]
        }
        """;

        using var http = new HttpClient(new StubHandler(req =>
        {
            var url = req.RequestUri!.ToString();
            if (url.Contains("manifest.json", StringComparison.OrdinalIgnoreCase))
            {
                return new HttpResponseMessage(HttpStatusCode.OK)
                {
                    Content = new StringContent(manifestJson, Encoding.UTF8, "application/json")
                };
            }
            if (url.EndsWith("/RuneScape.jpg", StringComparison.OrdinalIgnoreCase))
            {
                return new HttpResponseMessage(HttpStatusCode.OK)
                {
                    Content = new ByteArrayContent(s3Bytes)
                };
            }
            if (url.Contains("steamstatic.com", StringComparison.OrdinalIgnoreCase) && url.Contains("999999"))
            {
                var content = new ByteArrayContent(steamBytes);
                content.Headers.ContentType = new System.Net.Http.Headers.MediaTypeHeaderValue("image/jpeg");
                return new HttpResponseMessage(HttpStatusCode.OK)
                {
                    Content = content
                };
            }
            return new HttpResponseMessage(HttpStatusCode.NotFound);
        }));

        using var service = new ThumbnailService(new TestPaths(dataDir), http, packagedDir);

        var games = new[]
        {
            // Different casing than manifest ("Runescape" vs "RuneScape.jpg")
            new Game { Name = "Runescape", DisplayName = "RuneScape", IsInstalled = true, Platform = "Steam" },
            // Not present in manifest at all, but has a SteamAppId for fallback artwork
            new Game { Name = "BrandNewGame", DisplayName = "Brand New Game", IsInstalled = true, Platform = "Steam", SteamAppId = "999999" }
        };

        Assert.True(await service.SyncMissingThumbnailsAsync(games));

        var rsPath = service.GetThumbnailPath("Runescape");
        Assert.NotNull(rsPath);
        Assert.Equal(s3Bytes, File.ReadAllBytes(rsPath!));

        var fallbackPath = service.GetThumbnailPath("BrandNewGame");
        Assert.NotNull(fallbackPath);
        Assert.Equal(steamBytes, File.ReadAllBytes(fallbackPath!));
    }

    private sealed class StubHandler(Func<HttpRequestMessage, HttpResponseMessage> responder) : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken) =>
            Task.FromResult(responder(request));
    }

    private sealed class TestPaths(string root) : IPathService
    {
        public string GetDataPath() => root;
        public string GetGameDatabasePath() => Path.Combine(root, "gamedata.json");
        public string CombinePath(params string[] paths) => Path.Combine(paths);
        public bool DirectoryExists(string path) => Directory.Exists(path);
        public bool FileExists(string path) => File.Exists(path);
        public string ExpandPath(string path) => path;
    }

    public void Dispose()
    {
        if (Directory.Exists(_root))
            Directory.Delete(_root, recursive: true);
    }
}
