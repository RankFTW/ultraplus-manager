using System.Net;
using System.Net.Http;
using System.Net.Http.Headers;
using UltraPlusModManager.Services;
using Xunit;

namespace UltraPlusModManager.Tests.Services;

public sealed class SteamArtworkServiceTests : IDisposable
{
    private readonly string _root = Path.Combine(Path.GetTempPath(), "SteamArtworkTests", Guid.NewGuid().ToString("N"));
    private static readonly string[] Priority = { "library_600x900.jpg", "library_capsule.jpg", "library_hero.jpg", "header.jpg" };
    private static readonly byte[] Image = { 0xff, 0xd8, 0xff, 0xd9 };
    private string Destination => Path.Combine(_root, "game.jpg");

    [Theory]
    [InlineData(0)]
    [InlineData(1)]
    [InlineData(2)]
    [InlineData(3)]
    public async Task DownloadsFirstAvailableImageInPriorityOrder(int availableIndex)
    {
        using var handler = new Handler(name => name == Priority[availableIndex]
            ? Jpeg(Image) : new HttpResponseMessage(HttpStatusCode.NotFound));
        using var client = new HttpClient(handler);
        var service = new SteamArtworkService(client);

        Assert.True(await service.DownloadMissingAsync("5184670", Destination));
        Assert.Equal(Priority.Take(availableIndex + 1), handler.Requests);
        Assert.Equal(Image, await File.ReadAllBytesAsync(Destination));
        Assert.False(await service.DownloadMissingAsync("5184670", Destination));
        Assert.Equal(availableIndex + 1, handler.Requests.Count);
        Assert.Single(Directory.GetFiles(_root));
    }

    [Theory]
    [InlineData("missing")]
    [InlineData("html")]
    [InlineData("invalid")]
    [InlineData("oversized")]
    public async Task RejectsUnusableImagesWithoutCaching(string failure)
    {
        using var handler = new Handler(_ => failure switch
        {
            "missing" => new HttpResponseMessage(HttpStatusCode.NotFound),
            "html" => new HttpResponseMessage(HttpStatusCode.OK) { Content = new StringContent("not an image") },
            "oversized" => Jpeg(new byte[5 * 1024 * 1024 + 1]),
            _ => Jpeg(new byte[] { 1, 2, 3, 4 })
        });
        using var client = new HttpClient(handler);
        Assert.False(await new SteamArtworkService(client).DownloadMissingAsync("1332010", Destination));
        Assert.Equal(Priority.Append("appdetails"), handler.Requests);
        Assert.False(File.Exists(Destination));
    }

    [Fact]
    public async Task ResolvesHashQualifiedDemoHeaderAfterStandardImagesAreMissing()
    {
        using var handler = new Handler(name => name switch
        {
            "appdetails" => new HttpResponseMessage(HttpStatusCode.OK)
            {
                Content = new StringContent("{\"5184670\":{\"success\":true,\"data\":{\"header_image\":\"https://shared.akamai.steamstatic.com/store_item_assets/steam/apps/5184670/hash/demo.jpg\"}}}")
            },
            "demo.jpg" => Jpeg(Image),
            _ => new HttpResponseMessage(HttpStatusCode.NotFound)
        });
        using var client = new HttpClient(handler);
        Assert.True(await new SteamArtworkService(client).DownloadMissingAsync("5184670", Destination));
        Assert.Equal(Priority.Concat(new[] { "appdetails", "demo.jpg" }), handler.Requests);
    }

    [Fact]
    public async Task InvalidImageFallsBackToNextCandidate()
    {
        using var handler = new Handler(name => Jpeg(name == Priority[0] ? new byte[] { 0 } : Image));
        using var client = new HttpClient(handler);
        Assert.True(await new SteamArtworkService(client).DownloadMissingAsync("1897860", Destination));
        Assert.Equal(Priority.Take(2), handler.Requests);
    }

    [Fact]
    public async Task InvalidIdDoesNotRequestArtwork()
    {
        using var handler = new Handler(_ => Jpeg(Image));
        using var client = new HttpClient(handler);
        Assert.False(await new SteamArtworkService(client).DownloadMissingAsync("../bad", Destination));
        Assert.Empty(handler.Requests);
    }

    [Fact]
    public async Task CancellationDoesNotWriteCache()
    {
        using var handler = new Handler(_ => Jpeg(Image));
        using var client = new HttpClient(handler);
        using var cancellation = new CancellationTokenSource();
        cancellation.Cancel();
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() =>
            new SteamArtworkService(client).DownloadMissingAsync("1332010", Destination, cancellation.Token));
        Assert.False(File.Exists(Destination));
    }

    private static HttpResponseMessage Jpeg(byte[] bytes)
    {
        var response = new HttpResponseMessage(HttpStatusCode.OK) { Content = new ByteArrayContent(bytes) };
        response.Content.Headers.ContentType = new MediaTypeHeaderValue("image/jpeg");
        return response;
    }

    private sealed class Handler(Func<string, HttpResponseMessage> respond) : HttpMessageHandler
    {
        public List<string> Requests { get; } = new();
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            var name = Path.GetFileName(request.RequestUri!.AbsolutePath);
            Requests.Add(name);
            return Task.FromResult(respond(name));
        }
    }

    public void Dispose()
    {
        if (Directory.Exists(_root)) Directory.Delete(_root, true);
    }
}