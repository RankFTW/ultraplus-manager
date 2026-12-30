using UltraPlusModManager.Services;
using Xunit;

namespace UltraPlusModManager.Tests.Services
{
    public class AddonFilePlacementTests
    {
        [Theory]
        [InlineData("plugin.asi")]
        [InlineData("optional/plugins/PLUGIN.ASI")]
        public void IsSupportedAddonFile_AcceptsAsiFiles(string archivePath)
        {
            Assert.True(AddonFilePlacement.IsSupportedAddonFile(archivePath));
            Assert.True(AddonFilePlacement.IsAsiFile(archivePath));
        }

        [Fact]
        public void ResolveDestinationPath_PlacesAsiNextToExecutable()
        {
            var pakDirectory = Path.Combine("Game", "Content", "Paks", "~mods");
            var executableDirectory = Path.Combine("Game", "Binaries", "WinGDK");

            var destination = AddonFilePlacement.ResolveDestinationPath(
                "platform/folder/MyAddon.asi",
                pakDirectory,
                executableDirectory);

            Assert.Equal(Path.Combine(executableDirectory, "MyAddon.asi"), destination);
        }

        [Theory]
        [InlineData("Addon.pak")]
        [InlineData("Addon.ucas")]
        [InlineData("Addon.sig")]
        [InlineData("Addon.utoc")]
        public void ResolveDestinationPath_ContinuesPlacingPakFilesInModsDirectory(string archivePath)
        {
            var pakDirectory = Path.Combine("Game", "Content", "Paks", "~mods");
            var executableDirectory = Path.Combine("Game", "Binaries", "Win64");

            var destination = AddonFilePlacement.ResolveDestinationPath(
                archivePath,
                pakDirectory,
                executableDirectory);

            Assert.Equal(Path.Combine(pakDirectory, archivePath), destination);
        }

        [Fact]
        public void ResolveDestinationPath_IgnoresUnsupportedFiles()
        {
            var destination = AddonFilePlacement.ResolveDestinationPath(
                "README.txt",
                "PakDirectory",
                "ExecutableDirectory");

            Assert.Null(destination);
        }
    }
}