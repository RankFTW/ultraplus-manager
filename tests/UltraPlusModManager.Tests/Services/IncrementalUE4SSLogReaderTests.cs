using UltraPlusModManager.Services;
using Xunit;

namespace UltraPlusModManager.Tests.Services;

public sealed class IncrementalUE4SSLogReaderTests : IDisposable
{
    private readonly string _directory = Path.Combine(Path.GetTempPath(), Guid.NewGuid().ToString());
    private readonly IncrementalUE4SSLogReader _reader = new();
    private string LogPath => Path.Combine(_directory, "UE4SS.log");

    public IncrementalUE4SSLogReaderTests() => Directory.CreateDirectory(_directory);

    [Fact]
    public void Check_DetectsMarkerAcrossAppends()
    {
        File.WriteAllText(LogPath, "Loading [UltraExt");
        Assert.False(_reader.Check(LogPath, null));
        Assert.False(_reader.Check(LogPath, null));
        File.AppendAllText(LogPath, "ensions] ready");
        Assert.True(_reader.Check(LogPath, null));
        Assert.True(_reader.Check(LogPath, null));
    }

    [Fact]
    public void Check_DetectsMarkerAcrossBufferBoundary()
    {
        File.WriteAllText(LogPath, new string('x', 8190) + "[[UltraExtensions]");
        Assert.True(_reader.Check(LogPath, null));
    }

    [Fact]
    public void Check_LargeLogResumesAtNextPollWithoutRescanning()
    {
        File.WriteAllText(LogPath, new string('x', 256 * 1024 - 8) + "[UltraExtensions]");
        Assert.False(_reader.Check(LogPath, null));
        Assert.True(_reader.Check(LogPath, null));
    }

    [Fact]
    public void Check_TruncatedLogResetsDetection()
    {
        File.WriteAllText(LogPath, "[UltraExtensions] ready");
        Assert.True(_reader.Check(LogPath, null));
        File.WriteAllText(LogPath, "Loading");
        Assert.False(_reader.Check(LogPath, null));
        File.AppendAllText(LogPath, "[UltraExtensions]");
        Assert.True(_reader.Check(LogPath, null));
    }

    [Fact]
    public void Check_SameLengthRewriteResetsDetection()
    {
        File.WriteAllText(LogPath, "[UltraExtensions]");
        Assert.True(_reader.Check(LogPath, null));
        var previousWrite = File.GetLastWriteTimeUtc(LogPath);
        File.WriteAllText(LogPath, new string('x', "[UltraExtensions]".Length));
        File.SetLastWriteTimeUtc(LogPath, previousWrite.AddSeconds(2));
        Assert.False(_reader.Check(LogPath, null));
    }

    [Fact]
    public void Check_ChangedPathDoesNotReusePartialMarker()
    {
        File.WriteAllText(LogPath, "[UltraExt");
        Assert.False(_reader.Check(LogPath, null));
        var otherPath = Path.Combine(_directory, "other.log");
        File.WriteAllText(otherPath, "ensions]");
        Assert.False(_reader.Check(otherPath, null));
        File.AppendAllText(otherPath, "[UltraExtensions]");
        Assert.True(_reader.Check(otherPath, null));
    }

    [Fact]
    public void Check_RejectsLogFromPreviousProcess()
    {
        File.WriteAllText(LogPath, "[UltraExtensions]");
        Assert.True(_reader.Check(LogPath, null));
        Assert.False(_reader.Check(LogPath, File.GetLastWriteTimeUtc(LogPath).AddSeconds(10)));
    }

    [Fact]
    public void Reset_ClearsPartialMarkerForNewSession()
    {
        File.WriteAllText(LogPath, "[UltraExt");
        Assert.False(_reader.Check(LogPath, null));
        _reader.Reset();
        File.WriteAllText(LogPath, "ensions] some more text");
        Assert.False(_reader.Check(LogPath, null));
    }

    [Fact]
    public void Check_MissingLogClearsDetection()
    {
        File.WriteAllText(LogPath, "[UltraExtensions]");
        Assert.True(_reader.Check(LogPath, null));
        File.Delete(LogPath);
        Assert.False(_reader.Check(LogPath, null));
    }

    public void Dispose() => Directory.Delete(_directory, true);
}