using System.Diagnostics;
using System.IO.Compression;
using UltraPlusModManager.Services;
using Xunit;

namespace UltraPlusModManager.Tests.Services;

public sealed class LaunchScriptServiceTests : IDisposable
{
    private readonly string _root = Path.Combine(Path.GetTempPath(), "Launch Script Tests", Guid.NewGuid().ToString("N"));

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData(" ")]
    public void CreateStartInfo_UnconfiguredScriptKeepsNormalLaunch(string? script)
    {
        Assert.Null(LaunchScriptService.CreateStartInfo(null, script, ""));
    }

    [Theory]
    [InlineData("../EACbegone.bat")]
    [InlineData(@"..\EACbegone.bat")]
    [InlineData("folder/EACbegone.bat")]
    [InlineData("/EACbegone.bat")]
    [InlineData(@"C:\EACbegone.bat")]
    [InlineData(@"\\server\EACbegone.bat")]
    [InlineData("EACbegone.bat -dx12")]
    [InlineData("\"EACbegone.bat\"")]
    [InlineData("EACbegone.bat:other.cmd")]
    [InlineData("*.bat")]
    [InlineData("bad\nname.bat")]
    [InlineData("script.ps1")]
    [InlineData("game.exe")]
    [InlineData("script.bat ")]
    public void CreateStartInfo_RejectsInvalidConfiguration(string script)
    {
        Assert.Throws<InvalidDataException>(() => LaunchScriptService.CreateStartInfo(null, script, ""));
    }

    [Theory]
    [InlineData("EACbegone.bat", "")]
    [InlineData("Launch Game.cmd", "-dx11")]
    [InlineData("Launch (Offline).BAT", "-dx12")]
    public void CreateStartInfo_UsesExecutableDirectoryAndPreservesArguments(string script, string arguments)
    {
        var executable = CreateGame();
        var scriptPath = Path.Combine(Path.GetDirectoryName(executable)!, script);
        File.WriteAllText(scriptPath, "@exit /b 0");

        var startInfo = LaunchScriptService.CreateStartInfo(executable, script, arguments);

        Assert.NotNull(startInfo);
        Assert.Equal(scriptPath, startInfo.FileName);
        Assert.Equal(Path.GetDirectoryName(executable), startInfo.WorkingDirectory);
        Assert.Equal(arguments, startInfo.Arguments);
        Assert.True(startInfo.UseShellExecute);
    }

    [Fact]
    public void CreateStartInfo_MissingScriptReportsExpectedPathWithoutFallingBackToRoot()
    {
        var executable = CreateGame();
        File.WriteAllText(Path.Combine(_root, "EACbegone.bat"), "@exit /b 0");

        var error = Assert.Throws<FileNotFoundException>(() =>
            LaunchScriptService.CreateStartInfo(executable, "EACbegone.bat", ""));

        Assert.Equal(Path.Combine(Path.GetDirectoryName(executable)!, "EACbegone.bat"), error.FileName);
        Assert.Contains("Install a U+ package", error.Message);
    }

    [Fact]
    public void CreateStartInfo_RequiresResolvedExecutable()
    {
        Assert.Throws<InvalidOperationException>(() => LaunchScriptService.CreateStartInfo(
            Path.Combine(_root, "Missing.exe"), "EACbegone.bat", ""));
    }

    [Theory]
    [InlineData(false, false)]
    [InlineData(false, true)]
    [InlineData(true, false)]
    [InlineData(true, true)]
    public void StandardPackage_InstallsConfiguredScriptWithOrWithoutBundledUE4SS(bool rootOnly, bool userManagedUE4SS)
    {
        var executable = CreateGame();
        var archiveScriptPath = rootOnly
            ? "ActualProject/Binaries/WinGDK/EACbegone.bat"
            : "ArchiveProject/Binaries/Win64/EACbegone.bat";
        using var stream = new MemoryStream();
        using (var archive = new ZipArchive(stream, ZipArchiveMode.Create, leaveOpen: true))
        {
            using var writer = new StreamWriter(archive.CreateEntry(archiveScriptPath).Open());
            writer.Write("@exit /b 0");
        }

        stream.Position = 0;
        using (var archive = new ZipArchive(stream, ZipArchiveMode.Read))
        {
            foreach (var entry in archive.Entries)
            {
                Assert.True(!userManagedUE4SS || UltraPlusArchiveFileFilter.ShouldInstallWithUserManagedUE4SS(
                    entry.FullName, "EACbegone.bat"));
                var destination = ModArchivePathMapper.ResolveDestinationPath(
                    entry.FullName, _root, Path.Combine(_root, "ActualProject"), executable, rootOnly);
                entry.ExtractToFile(destination);
            }
        }

        var startInfo = LaunchScriptService.CreateStartInfo(executable, "EACbegone.bat", "");
        Assert.NotNull(startInfo);
        Assert.Equal("@exit /b 0", File.ReadAllText(startInfo.FileName));
    }

    [Fact]
    public void WindowsBatchLaunch_ExecutesWithExpectedWorkingDirectoryAndArguments()
    {
        if (!OperatingSystem.IsWindows()) return;

        var executable = CreateGame();
        var scriptPath = Path.Combine(Path.GetDirectoryName(executable)!, "Launch (Offline).cmd");
        File.WriteAllText(scriptPath, "@echo off\r\n>launch-result.txt echo %CD%\r\n>>launch-result.txt echo %~1\r\nexit /b 0\r\n");
        var startInfo = LaunchScriptService.CreateStartInfo(executable, Path.GetFileName(scriptPath), "-dx12");
        Assert.NotNull(startInfo);
        startInfo.WindowStyle = ProcessWindowStyle.Hidden;

        using var process = Process.Start(startInfo);
        Assert.NotNull(process);
        Assert.True(process.WaitForExit(10000), "The test launch script did not finish.");
        Assert.Equal(0, process.ExitCode);
        Assert.Equal(new[] { Path.GetDirectoryName(executable)!, "-dx12" },
            File.ReadAllLines(Path.Combine(Path.GetDirectoryName(executable)!, "launch-result.txt")));
    }

    private string CreateGame()
    {
        var directory = Path.Combine(_root, "ActualProject", "Binaries", "WinGDK");
        Directory.CreateDirectory(directory);
        var executable = Path.Combine(directory, "Game-Shipping.exe");
        File.WriteAllText(executable, "fixture");
        return executable;
    }

    public void Dispose()
    {
        if (Directory.Exists(_root)) Directory.Delete(_root, true);
    }
}