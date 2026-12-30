using UltraPlusModManager.Services;
using Xunit;

namespace UltraPlusModManager.Tests.Services;

public sealed class SteamLaunchServiceTests : IDisposable
{
    private readonly string _root = Path.Combine(Path.GetTempPath(), "SteamLaunchTests", Guid.NewGuid().ToString("N"));

    [Theory]
    [InlineData("", "steam://rungameid/12345")]
    [InlineData("-dx12", "steam://rungameid/12345//-dx12")]
    public void CreateStartInfo_ResolvesManifestForNestedUnrealProject(string arguments, string expectedUri)
    {
        var executable = CreateGame();
        WriteManifest("12345", "Sunken Realms");
        WriteManifest("54321", "Another Game");

        var startInfo = SteamLaunchService.CreateStartInfo(executable, "", arguments);

        Assert.Equal(expectedUri, startInfo.FileName);
        Assert.True(startInfo.UseShellExecute);
        Assert.Equal("12345", SteamManifestIndex.FindAppIdForPath(Path.GetDirectoryName(Path.GetDirectoryName(Path.GetDirectoryName(executable)))!));
    }

    [Fact]
    public void CreateStartInfo_PreservesKnownAppIdWithoutRequiringExecutable()
    {
        var startInfo = SteamLaunchService.CreateStartInfo("", "9876", "");
        Assert.Equal("steam://rungameid/9876", startInfo.FileName);
    }

    [Theory]
    [InlineData("")]
    [InlineData("invalid")]
    [InlineData("0")]
    [InlineData("123//-bad")]
    public void CreateStartInfo_FallsBackToExecutableAndPreservesArguments(string appId)
    {
        var executable = CreateGame();
        var startInfo = SteamLaunchService.CreateStartInfo(executable, appId, "-dx11");

        Assert.Equal(executable, startInfo.FileName);
        Assert.Equal(Path.GetDirectoryName(executable), startInfo.WorkingDirectory);
        Assert.Equal("-dx11", startInfo.Arguments);
        Assert.True(startInfo.UseShellExecute);
    }

    [Theory]
    [InlineData("invalid", "Sunken Realms")]
    [InlineData("12345", "Other Game")]
    public void CreateStartInfo_RejectsInvalidOrUnrelatedManifest(string appId, string folder)
    {
        var executable = CreateGame();
        WriteManifest(appId, folder);
        Assert.Equal(executable, SteamLaunchService.CreateStartInfo(executable, "", "").FileName);
    }

    [Fact]
    public void CreateStartInfo_ReportsMissingExecutableInsteadOfEmptyUri()
    {
        Assert.Throws<InvalidOperationException>(() => SteamLaunchService.CreateStartInfo(
            Path.Combine(_root, "Missing.exe"), "", ""));
    }

    private string CreateGame()
    {
        var directory = Path.Combine(_root, "steamapps", "common", "Sunken Realms", "SunkenRealms55", "Binaries", "Win64");
        Directory.CreateDirectory(directory);
        var executable = Path.Combine(directory, "SunkenRealms55-Win64-Shipping.exe");
        File.WriteAllText(executable, "fixture");
        return executable;
    }

    private void WriteManifest(string appId, string folder) => File.WriteAllText(
        Path.Combine(_root, "steamapps", $"appmanifest_{appId}.acf"),
        $"\"AppState\" {{ \"appid\" \"{appId}\" \"installdir\" \"{folder}\" }}");

    public void Dispose()
    {
        if (Directory.Exists(_root)) Directory.Delete(_root, true);
    }
}