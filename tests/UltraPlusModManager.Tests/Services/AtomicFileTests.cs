using System.Security.Cryptography;
using System.Text;
using UltraPlusModManager.Services;
using Xunit;

namespace UltraPlusModManager.Tests.Services;

public class AtomicFileTests : IDisposable
{
    private readonly string _tempDir;

    public AtomicFileTests()
    {
        _tempDir = Path.Combine(Path.GetTempPath(), $"AtomicFileTests_{Guid.NewGuid():N}");
        Directory.CreateDirectory(_tempDir);
    }

    public void Dispose()
    {
        if (Directory.Exists(_tempDir))
        {
            foreach (var file in Directory.GetFiles(_tempDir, "*", SearchOption.AllDirectories))
            {
                AtomicFile.ClearReadOnly(file);
            }
            Directory.Delete(_tempDir, recursive: true);
        }
    }

    [Fact]
    public void WriteAllText_ReplacesExistingFileWithoutLeavingTempFiles()
    {
        var path = Path.Combine(_tempDir, "settings.json");
        AtomicFile.WriteAllText(path, "{\"v\":1}");
        AtomicFile.WriteAllText(path, "{\"v\":2}");

        Assert.Equal("{\"v\":2}", File.ReadAllText(path));
        Assert.Single(Directory.GetFiles(_tempDir));
    }

    [Fact]
    public void WriteAllText_OverwritesReadOnlyDestination()
    {
        var path = Path.Combine(_tempDir, "readonly.ini");
        File.WriteAllText(path, "old");
        File.SetAttributes(path, File.GetAttributes(path) | FileAttributes.ReadOnly);

        AtomicFile.WriteAllText(path, "new");

        Assert.Equal("new", File.ReadAllText(path));
    }

    [Fact]
    public async Task WriteAllBytesAsync_AndVerifySha256Async_ValidatesDigest()
    {
        var path = Path.Combine(_tempDir, "payload.bin");
        var payload = Encoding.UTF8.GetBytes("ultraplus-verified-payload");
        var expectedHex = Convert.ToHexString(SHA256.HashData(payload));

        await AtomicFile.WriteAllBytesAsync(path, payload);

        Assert.True(await AtomicFile.VerifySha256Async(path, expectedHex.ToLowerInvariant()));
        Assert.False(await AtomicFile.VerifySha256Async(path, new string('0', 64)));
    }

    [Theory]
    [InlineData("https://d25cpafae92g0h.cloudfront.net/mods/test.zip", true)]
    [InlineData("https://ultra-plus-mods.s3.amazonaws.com/thumbnails/Avowed.jpg", true)]
    [InlineData("https://sub.github.com/release/file.zip", true)]
    [InlineData("http://d25cpafae92g0h.cloudfront.net/mods/test.zip", false)]
    [InlineData("http://ultra-plus-mods.s3.amazonaws.com/thumbnails/Avowed.jpg", false)]
    [InlineData("file:///C:/Windows/System32/cmd.exe", false)]
    [InlineData("https://evil-cloudfront.net/mods/test.zip", false)]
    [InlineData("https://d25cpafae92g0h.cloudfront.net.evil.example/mods/test.zip", false)]
    [InlineData("", false)]
    public void IsTrustedHttpsUrl_EnforcesHttpsAndAllowedHosts(string url, bool expected)
    {
        var actual = AtomicFile.IsTrustedHttpsUrl(url, SharedHttpClient.TrustedCloudFrontHost, SharedHttpClient.TrustedS3Host, "github.com");
        Assert.Equal(expected, actual);
    }
}
