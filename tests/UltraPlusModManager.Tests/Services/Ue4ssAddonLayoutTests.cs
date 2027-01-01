using UltraPlusModManager.Services;
using Xunit;

namespace UltraPlusModManager.Tests.Services;

public sealed class Ue4ssAddonLayoutTests : IDisposable
{
    private readonly string _root = Directory.CreateTempSubdirectory("ue4ss-layout-").FullName;
    private static ModArchiveFile FileEntry(string path) => new(path, 12);

    [Theory]
    [InlineData("ue4ss/Mods/", "dlls/main.dll")]
    [InlineData(@"Package\UE4SS\Mods\", @"Scripts\main.lua")]
    [InlineData("Mods/", "dlls/main.dll")]
    [InlineData("Package/Mods/", "scripts/main.lua")]
    public void MapsEveryModFileAndSkipsRootLicense(string prefix, string entryPoint)
    {
        var folder = prefix + "UltraPlusLumenEnhance/";
        var contents = new[] { entryPoint, "dlls/dxcompiler.dll", "dlls/dxil.dll", "dlls/THIRD_PARTY_NOTICES_DXC.txt",
            "universal_ign.ini", "data/isfast_blue_noise.bin", "enabled.txt" };
        var files = contents.Select(path => FileEntry(folder + path)).Append(FileEntry("LICENSE.txt")).ToList();
        var layout = Assert.IsType<Ue4ssAddonLayout>(Ue4ssAddonLayout.Detect(files));
        Assert.Equal("UltraPlusLumenEnhance", layout.Name);
        for (var i = 0; i < contents.Length; i++)
            Assert.Equal(Path.Combine(_root, "Mods", layout.Name, contents[i].Replace('\\', '/').Replace('/', Path.DirectorySeparatorChar)),
                layout.Destination(_root, files[i]));
        Assert.Null(layout.Destination(_root, files[^1]));
        Assert.Throws<InvalidDataException>(() => layout.Destination(_root, FileEntry("unknown")));
    }

    [Theory]
    [InlineData("ue4ss/Mods/UltraPlusExtensions/dlls/main.dll")]
    [InlineData("ue4ss/Mods/Other/enabled.txt")]
    [InlineData("ue4ss/Mods/Addon/dlls/MAIN.DLL")]
    [InlineData("ue4ss/Mods/Addon/../Other/evil.dll")]
    [InlineData("ue4ss/Mods/Addon/evil.dll:stream")]
    [InlineData("ue4ss/Mods/Addon/CON.txt")]
    [InlineData("ue4ss/Mods/Addon/unsafe./file.dll")]
    [InlineData("ue4ss/Mods/Addon//file.dll")]
    [InlineData("ue4ss/Mods/Addon/data /file")]
    [InlineData("ue4ss/UE4SS.dll")]
    [InlineData("dwmapi.dll")]
    [InlineData("README.exe")]
    [InlineData("project/Content/Paks/UltraPlus.pak")]
    [InlineData("C:/escape.dll")]
    [InlineData("/absolute.dll")]
    public void RejectsMixedOrUnsafeEntries(string other)
        => Assert.Null(Ue4ssAddonLayout.Detect(new[] { FileEntry("ue4ss/Mods/Addon/dlls/main.dll"), FileEntry(other) }));

    [Theory]
    [InlineData("ue4ss/Mods/UltraPlusExtensions/scripts/main.lua")]
    [InlineData("ue4ss/Mods/Addon/enabled.txt")]
    [InlineData("ue4ss/Mods/../dlls/main.dll")]
    [InlineData("Game/Binaries/Win64/ue4ss/Mods/Addon/scripts/main.lua")]
    public void RejectsBaseModsAndMissingEntryPoints(string path)
        => Assert.Null(Ue4ssAddonLayout.Detect(new[] { FileEntry(path) }));

    [Fact]
    public void RejectsLinkedDestination()
    {
        var file = FileEntry("Mods/Addon/dlls/main.dll");
        var layout = Assert.IsType<Ue4ssAddonLayout>(Ue4ssAddonLayout.Detect(new[] { file }));
        var link = Path.Combine(_root, "Mods");
        var target = Directory.CreateDirectory(Path.Combine(_root, "other")).FullName;
        try { Directory.CreateSymbolicLink(link, target); }
        catch (UnauthorizedAccessException) when (OperatingSystem.IsWindows()) { return; }
        catch (IOException ex) when (OperatingSystem.IsWindows() && (ex.HResult & 0xffff) == 1314) { return; }

        Assert.Throws<InvalidDataException>(() => layout.Destination(_root, file));
    }

    public void Dispose() => Directory.Delete(_root, recursive: true);
}
