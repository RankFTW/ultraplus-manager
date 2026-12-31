using UltraPlusModManager.Services;
using Xunit;

namespace UltraPlusModManager.Tests.Services;

public sealed class ManualGameFolderResolverTests : IDisposable
{
    private readonly string _root = Path.Combine(Path.GetTempPath(), "ManualFolderTests", Guid.NewGuid().ToString("N"));

    [Theory]
    [InlineData("WinGDK", "")]
    [InlineData("WinGDK", "Content")]
    [InlineData("Win64", "")]
    [InlineData("WinGRTS", "Content")]
    public void FindsBinaryFromInstallOrContentFolderWithoutOpeningExecutable(string platform, string selectedFolder)
    {
        var binaryFolder = Path.Combine(_root, "Content", "Denshattack_Proto", "Binaries", platform);
        Directory.CreateDirectory(binaryFolder);
        Directory.CreateDirectory(Path.Combine(_root, "Content", "Denshattack_Proto", "Content", "Paks"));
        File.WriteAllText(Path.Combine(_root, "Content", "GameLaunchHelper.exe"), "helper");
        var executable = Path.Combine(binaryFolder, $"Denshattack_Proto-{platform}-Shipping.exe");
        File.WriteAllText(executable, "fixture");
        // Deny other opens, without changing filesystem ACLs.
        using var locked = new FileStream(executable, FileMode.Open, FileAccess.ReadWrite, FileShare.None);

        var found = ManualGameFolderResolver.ResolveExecutable(Path.Combine(_root, selectedFolder));

        Assert.Equal(executable, found);
        Assert.Equal(executable, UnsupportedGameLayout.Detect(found).ExecutablePath);
    }

    [Fact]
    public void RejectsFolderContainingOnlyEngineToolsOrHelpers()
    {
        var engineFolder = Path.Combine(_root, "Engine", "Binaries", "Win64");
        Directory.CreateDirectory(engineFolder);
        File.WriteAllText(Path.Combine(engineFolder, "CrashReportClient.exe"), "fixture");
        File.WriteAllText(Path.Combine(_root, "GameLaunchHelper.exe"), "fixture");
        Assert.Throws<InvalidOperationException>(() => ManualGameFolderResolver.ResolveExecutable(_root));
    }

    [Fact]
    public void SteamRootLauncherResolvesToShippingExecutable()
    {
        var install = Path.Combine(_root, "steamapps", "common", "S.T.A.L.K.E.R. 2 Heart of Chornobyl");
        var binaryFolder = Path.Combine(install, "Stalker2", "Binaries", "Win64");
        Directory.CreateDirectory(binaryFolder);
        var launcher = Path.Combine(install, "Stalker2.exe");
        File.WriteAllText(launcher, "launcher");
        var shipping = Path.Combine(binaryFolder, "Stalker2-Win64-Shipping.exe");
        File.WriteAllText(shipping, "game");
        var otherPlatform = Path.Combine(install, "Stalker2", "Binaries", "WinGDK");
        Directory.CreateDirectory(otherPlatform);
        File.WriteAllText(Path.Combine(otherPlatform, "Stalker2-WinGDK-Shipping.exe"), "game");

        Assert.Null(GameExecutableResolver.FindUnrealProjectPath(launcher));
        Assert.Equal(shipping, ManualGameFolderResolver.ResolveExecutable(Path.GetDirectoryName(launcher)!, "Steam"));
    }

    [Fact]
    public void RejectsMissingFolder()
    {
        Assert.Throws<InvalidOperationException>(() => ManualGameFolderResolver.ResolveExecutable(_root));
    }

    [Fact]
    public void AcceptsCopiedFolderAndQuotedExecutablePaths()
    {
        var folder = Directory.CreateDirectory(Path.Combine(_root, "Game & DLC")).FullName;
        var exe = Path.Combine(folder, "Game.EXE");
        File.WriteAllText(exe, "");
        Assert.Equal(folder, ManualGameFolderResolver.ValidateSelection(folder));
        Assert.Equal(exe, ManualGameFolderResolver.ValidateSelection($"\"{exe}\"\r\n"));
    }

    [Fact]
    public void RejectsMultipleItemsNonExecutablesAndMissingPaths()
    {
        Directory.CreateDirectory(_root);
        var doc = Path.Combine(_root, "readme.txt");
        File.WriteAllText(doc, "");
        foreach (var path in new[] { "", "Game.exe", Path.GetPathRoot(_root)!, doc, doc + ".exe", $"\"{_root}\"\r\n\"{_root}\"" })
            Assert.Throws<InvalidOperationException>(() => ManualGameFolderResolver.ValidateSelection(path));
    }

    public void Dispose()
    {
        if (Directory.Exists(_root)) Directory.Delete(_root, true);
    }
}