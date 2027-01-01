using System.Net;
using UltraPlusModManager.Services;
using Xunit;

namespace UltraPlusModManager.Tests.Services;

public class DiscordArchiveTests
{
    private const string Signed = "https://cdn.discordapp.com/attachments/123/456/Ultra%2B%20Test.7z?ex=1&is=2&hm=secret";

    [Theory]
    [InlineData(Signed)]
    [InlineData("\uFEFF[InternetShortcut]\r\nURL=" + Signed + "\r\nIconIndex=0")]
    [InlineData("[Other]\nURL=https://example.org\n[internetshortcut]\nurl= " + Signed + " ")]
    public void KeepsSignatureAndDecodesOnlyFileName(string text)
    {
        var uri = DiscordArchive.Parse(text);
        Assert.NotNull(uri);
        Assert.Equal(Signed, uri.AbsoluteUri);
        Assert.Equal("Ultra+ Test.7z", DiscordArchive.FileName(uri));
    }

    [Fact]
    public void AcceptsMediaLinkWithQuery()
    {
        var uri = DiscordArchive.Parse("https://media.discordapp.net/attachments/123/456/Test.ZIP?format=webp");
        Assert.NotNull(uri);
        Assert.Equal("Test.ZIP", DiscordArchive.FileName(uri));
    }

    [Theory]
    [InlineData("http://cdn.discordapp.com/attachments/1/2/Test.zip")]
    [InlineData("https://cdn.discordapp.com.example.org/attachments/1/2/Test.zip")]
    [InlineData("https://test@cdn.discordapp.com/attachments/1/2/Test.zip")]
    [InlineData("https://cdn.discordapp.com:1234/attachments/1/2/Test.zip")]
    [InlineData("https://cdn.discordapp.com/other/1/2/Test.zip")]
    [InlineData("https://cdn.discordapp.com/attachments/1/2/Test.zip.exe")]
    [InlineData("https://cdn.discordapp.com/attachments/1/2/..%2FTest.zip")]
    [InlineData("https://cdn.discordapp.com/attachments/1/2/..%5CTest.zip")]
    [InlineData("https://cdn.discordapp.com/attachments/1/2/AUX.zip")]
    [InlineData("[Other]\nURL=" + Signed)]
    [InlineData(Signed + "\n" + Signed)]
    public void RejectsInvalidAttachment(string text) => Assert.Null(DiscordArchive.Parse(text));

    private sealed class Handler(HttpStatusCode status) : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            Assert.Equal(Signed, request.RequestUri!.AbsoluteUri);
            return Task.FromResult(new HttpResponseMessage(status) { Content = new StringContent("archive") });
        }
    }

    [Fact]
    public async Task DownloadsToNewFileOnly()
    {
        using var client = new HttpClient(new Handler(HttpStatusCode.OK));
        var path = Path.Combine(Path.GetTempPath(), Path.GetRandomFileName());
        try
        {
            await DiscordArchive.DownloadAsync(client, new Uri(Signed), path, default);
            await Assert.ThrowsAsync<IOException>(() => DiscordArchive.DownloadAsync(client, new Uri(Signed), path, default));
            Assert.Equal("archive", await File.ReadAllTextAsync(path));
        }
        finally { File.Delete(path); }
    }

    [Theory]
    [InlineData(HttpStatusCode.Forbidden)]
    [InlineData(HttpStatusCode.Redirect)]
    public async Task FailedDownloadCleansUpAndHidesSignature(HttpStatusCode status)
    {
        using var client = new HttpClient(new Handler(status));
        var path = Path.Combine(Path.GetTempPath(), Path.GetRandomFileName());
        var ex = await Assert.ThrowsAsync<InvalidDataException>(() =>
            DiscordArchive.DownloadAsync(client, new Uri(Signed), path, default));
        Assert.False(File.Exists(path));
        Assert.DoesNotContain("secret", ex.ToString());
    }
}
