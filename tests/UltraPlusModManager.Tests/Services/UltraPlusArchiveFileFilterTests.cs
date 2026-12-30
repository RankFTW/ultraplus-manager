using UltraPlusModManager.Services;
using Xunit;

namespace UltraPlusModManager.Tests.Services
{
    public class UltraPlusArchiveFileFilterTests
    {
        [Theory]
        [InlineData("Game/Binaries/Win64/EACbegone.bat")]
        [InlineData(@"Game\Binaries\WinGDK\EACBEGONE.BAT")]
        [InlineData("EACbegone.bat")]
        public void ShouldInstallWithUserManagedUE4SS_AllowsConfiguredLaunchScript(string archivePath)
        {
            Assert.True(UltraPlusArchiveFileFilter.ShouldInstallWithUserManagedUE4SS(archivePath, "EACbegone.bat"));
        }

        [Theory]
        [InlineData("Game/Binaries/Win64/EACbegone.bat", null)]
        [InlineData("Game/Binaries/Win64/EACbegone.bat", "")]
        [InlineData("Game/Binaries/Win64/Other.bat", "EACbegone.bat")]
        [InlineData("Game/Binaries/Win64/EACbegone.bat.bak", "EACbegone.bat")]
        [InlineData("Game/Binaries/Win64/UE4SS.dll", "EACbegone.bat")]
        [InlineData("Game/Binaries/Win64/dwmapi.dll", "EACbegone.bat")]
        public void ShouldInstallWithUserManagedUE4SS_DoesNotAllowUnconfiguredScriptsOrRuntime(string archivePath, string? launchScript)
        {
            Assert.False(UltraPlusArchiveFileFilter.ShouldInstallWithUserManagedUE4SS(archivePath, launchScript!));
        }

        [Theory]
        [InlineData("UE4SS.dll")]
        [InlineData("../EACbegone.bat")]
        public void ShouldInstallWithUserManagedUE4SS_RejectsInvalidScriptConfiguration(string launchScript)
        {
            Assert.Throws<InvalidDataException>(() =>
                UltraPlusArchiveFileFilter.ShouldInstallWithUserManagedUE4SS("UE4SS.dll", launchScript));
        }

        [Theory]
        [InlineData("Game/Binaries/Win64/ue4ss/Mods/UltraPlusExtensions/scripts/main.lua")]
        [InlineData("Game/Binaries/Win64/ue4ss/Mods/UObjectCacheMod/dlls/main.dll")]
        [InlineData(@"Game\Binaries\Win64\ue4ss\Mods\UObjectCacheMod\enabled.txt")]
        [InlineData("Content/Paks/~mods/UltraPlus.pak")]
        [InlineData("Game/Content/Paks/~mods/UltraPlus.ucas")]
        [InlineData("game/content/paks/~mods/ultraplus.UTOC")]
        public void ShouldInstallWithUserManagedUE4SS_AllowsUltraPlusOwnedFiles(string archivePath)
        {
            Assert.True(UltraPlusArchiveFileFilter.ShouldInstallWithUserManagedUE4SS(archivePath));
        }

        [Theory]
        [InlineData("Game/Binaries/Win64/UE4SS.dll")]
        [InlineData("Game/Binaries/Win64/dwmapi.dll")]
        [InlineData("Game/Binaries/Win64/ue4ss/UE4SS-settings.ini")]
        [InlineData("Documentation/Content/readme.txt")]
        [InlineData("")]
        public void ShouldInstallWithUserManagedUE4SS_RejectsBundledRuntimeAndUnrelatedFiles(string archivePath)
        {
            Assert.False(UltraPlusArchiveFileFilter.ShouldInstallWithUserManagedUE4SS(archivePath));
        }

        [Theory]
        [InlineData("HogwartsFogScattering/scripts/main.lua")]
        [InlineData("HogwartsRayTracing/enabled.txt")]
        [InlineData("HogwartsRenderTargets/dlls/main.dll")]
        [InlineData("UltraPlusFrameGenUI/scripts/main.lua")]
        [InlineData("SomeFutureMod/main.lua")]
        [InlineData("sharedExtra/main.lua")]
        [InlineData("CustomMod/shared/helper.lua")]
        [InlineData("CustomMod/mods.txt")]
        public void ShouldInstallWithUserManagedUE4SS_AllowsAdditionalModEntries(string entry)
        {
            Assert.True(UltraPlusArchiveFileFilter.ShouldInstallWithUserManagedUE4SS("Mods/" + entry));
            Assert.True(UltraPlusArchiveFileFilter.ShouldInstallWithUserManagedUE4SS(
                "Game/Binaries/Win64/ue4ss/Mods/" + entry));
        }

        [Theory]
        [InlineData("ConsoleEnablerMod/scripts/main.lua")]
        [InlineData("BPModLoaderMod/scripts/main.lua")]
        [InlineData("BPML_GenericFunctions/scripts/main.lua")]
        [InlineData("shared/helper.lua")]
        [InlineData("mods.txt")]
        [InlineData("shared/Content/test.pak")]
        public void ShouldInstallWithUserManagedUE4SS_ExcludesUserManagedModEntries(string entry)
        {
            Assert.False(UltraPlusArchiveFileFilter.ShouldInstallWithUserManagedUE4SS("Mods/" + entry));
            Assert.False(UltraPlusArchiveFileFilter.ShouldInstallWithUserManagedUE4SS(
                ("Game/Binaries/Win64/ue4ss/Mods/" + entry).ToUpperInvariant().Replace('/', '\\')));
        }
    }
}