using UltraPlusModManager.Services;
using Xunit;

namespace UltraPlusModManager.Tests.Services
{
    public class ModArchivePathMapperTests
    {
        private readonly string _installRoot = Path.GetFullPath(Path.Combine("Store", "InstalledGame"));
        private readonly string _projectRoot = Path.GetFullPath(Path.Combine("Store", "InstalledGame", "ActualProject"));
        private readonly string _executablePath = Path.GetFullPath(Path.Combine(
            "Store",
            "InstalledGame",
            "ActualProject",
            "Binaries",
            "WinGDK",
            "ActualProject-WinGDK-Shipping.exe"));

        [Theory]
        [InlineData("ArchiveProject/Binaries/Win64/ue4ss/UE4SS.dll", "ue4ss/UE4SS.dll")]
        [InlineData("Windows/ArchiveProject/Binaries/WinGRTS/ue4ss/Mods/UltraPlus/main.lua", "ue4ss/Mods/UltraPlus/main.lua")]
        [InlineData("ArchiveProject/Binaries/Win64/dwmapi.dll", "dwmapi.dll")]
        [InlineData("ArchiveProject/Binaries/Win64/EACbegone.bat", "EACbegone.bat")]
        [InlineData(@"Windows\ArchiveProject\Binaries\WinGRTS\Launch.cmd", "Launch.cmd")]
        public void ResolveDestinationPath_MapsBinariesToActualExecutableDirectory(
            string archivePath,
            string expectedRelativePath)
        {
            var destinationPath = ModArchivePathMapper.ResolveDestinationPath(
                archivePath,
                _installRoot,
                _projectRoot,
                _executablePath,
                installRootOnly: false);

            Assert.Equal(
                Path.Combine(Path.GetDirectoryName(_executablePath)!, expectedRelativePath.Replace('/', Path.DirectorySeparatorChar)),
                destinationPath,
                StringComparer.OrdinalIgnoreCase);
        }

        [Theory]
        [InlineData("ArchiveProject/Content/Paks/~mods/UltraPlus.pak", "Content/Paks/~mods/UltraPlus.pak")]
        [InlineData("Windows/ArchiveProject/Content/Paks/UltraPlus.utoc", "Content/Paks/UltraPlus.utoc")]
        public void ResolveDestinationPath_MapsPaksToActualUnrealProject(
            string archivePath,
            string expectedRelativePath)
        {
            var destinationPath = ModArchivePathMapper.ResolveDestinationPath(
                archivePath,
                _installRoot,
                _projectRoot,
                _executablePath,
                installRootOnly: false);

            Assert.Equal(
                Path.Combine(_projectRoot, expectedRelativePath.Replace('/', Path.DirectorySeparatorChar)),
                destinationPath,
                StringComparer.OrdinalIgnoreCase);
        }

        [Theory]
        [InlineData("ue4ss/Mods/UltraPlusExtensions/scripts/main.lua")]
        [InlineData("dwmapi.dll")]
        [InlineData("VERSION.DLL")]
        public void ResolveDestinationPath_MapsRootInjectionFilesNextToExecutable(string archivePath)
        {
            var destinationPath = ModArchivePathMapper.ResolveDestinationPath(
                archivePath,
                _installRoot,
                _projectRoot,
                _executablePath,
                installRootOnly: false);

            Assert.Equal(
                Path.Combine(Path.GetDirectoryName(_executablePath)!, archivePath.Replace('/', Path.DirectorySeparatorChar)),
                destinationPath,
                StringComparer.OrdinalIgnoreCase);
        }

        [Fact]
        public void ResolveDestinationPath_PreservesInstallRootOnlyLayout()
        {
            const string archivePath = "bin/x64/version.dll";

            var destinationPath = ModArchivePathMapper.ResolveDestinationPath(
                archivePath,
                _installRoot,
                unrealProjectPath: null,
                executablePath: null,
                installRootOnly: true);

            Assert.Equal(
                Path.Combine(_installRoot, archivePath.Replace('/', Path.DirectorySeparatorChar)),
                destinationPath,
                StringComparer.OrdinalIgnoreCase);
        }

        [Theory]
        [InlineData("../outside.dll")]
        [InlineData("folder/../../outside.dll")]
        [InlineData("/absolute/path.dll")]
        [InlineData("C:/absolute/path.dll")]
        public void ResolveDestinationPath_RejectsUnsafePaths(string archivePath)
        {
            Assert.Throws<InvalidDataException>(() => ModArchivePathMapper.ResolveDestinationPath(
                archivePath,
                _installRoot,
                _projectRoot,
                _executablePath,
                installRootOnly: false));
        }

        [Fact]
        public void ResolveDestinationPath_DoesNotTreatEngineBinariesAsGameBinaries()
        {
            const string archivePath = "Engine/Binaries/Win64/tool.dll";

            var destinationPath = ModArchivePathMapper.ResolveDestinationPath(
                archivePath,
                _installRoot,
                _projectRoot,
                _executablePath,
                installRootOnly: false);

            Assert.Equal(
                Path.Combine(_installRoot, archivePath.Replace('/', Path.DirectorySeparatorChar)),
                destinationPath,
                StringComparer.OrdinalIgnoreCase);
        }
    }
}
