using UltraPlusModManager.Services;
using Xunit;

namespace UltraPlusModManager.Tests.Services
{
    public sealed class GameIdentityMatchPolicyTests
    {
        [Fact]
        public void HasStrongPublicNameEvidence_AcceptsPublicTitleWithDifferentPunctuation()
        {
            var result = GameIdentityMatchPolicy.HasStrongPublicNameEvidence(
                new[] { "The-Last-Caretaker" },
                "TheLastCaretaker",
                "TheLastCaretaker",
                "The Last Caretaker");

            Assert.True(result);
        }

        [Fact]
        public void HasStrongPublicNameEvidence_RejectsInternalProjectAlias()
        {
            var result = GameIdentityMatchPolicy.HasStrongPublicNameEvidence(
                new[] { "Voyage" },
                "TheLastCaretaker",
                "TheLastCaretaker",
                "The Last Caretaker");

            Assert.False(result);
        }

        [Fact]
        public void HasStrongPublicNameEvidence_RejectsUnrelatedNameContainingInternalAlias()
        {
            var result = GameIdentityMatchPolicy.HasStrongPublicNameEvidence(
                new[] { "Voyage Beyond" },
                "TheLastCaretaker",
                "TheLastCaretaker",
                "The Last Caretaker");

            Assert.False(result);
        }

        [Fact]
        public void DoesExecutableCorroborate_AcceptsConfiguredTheLastCaretakerExecutable()
        {
            var result = GameIdentityMatchPolicy.DoesExecutableCorroborate(
                @"D:\SteamLibrary\steamapps\common\Voyage\Voyage\Binaries\Win64\VoyageSteam-Win64-Shipping.exe",
                null,
                "Voyage/Binaries/Win64/VoyageSteam-Win64-Shipping.exe",
                null);

            Assert.True(result);
        }

        [Fact]
        public void DoesExecutableCorroborate_RejectsDifferentGameUsingVoyageFolderName()
        {
            var result = GameIdentityMatchPolicy.DoesExecutableCorroborate(
                @"D:\Games\Voyage\Voyage-Win64-Shipping.exe",
                null,
                "Voyage/Binaries/Win64/VoyageSteam-Win64-Shipping.exe",
                null);

            Assert.False(result);
        }

        [Fact]
        public void DoesExecutableCorroborate_AllowsEquivalentGamePassPlatformSuffix()
        {
            var result = GameIdentityMatchPolicy.DoesExecutableCorroborate(
                @"D:\XboxGames\Game\Content\Project\Binaries\WinGDK\Project-WinGDK-Shipping.exe",
                null,
                "Project/Binaries/Win64/Project-Win64-Shipping.exe",
                null);

            Assert.True(result);
        }

        [Theory]
        [InlineData("Win64", "VoyageSteam-Win64-Shipping.exe")]
        [InlineData("WinGDK", "Voyage-WinGDK-Shipping.exe")]
        [InlineData("WinGRTS", "VoyageGame-WinGRTS-Shipping.exe")]
        public void IsReasonableUnrealExecutablePath_AcceptsCrossStoreExecutableNamesInConfiguredProject(
            string binaryDirectory,
            string executableName)
        {
            var executablePath = Path.Combine(
                "D:\\XboxGames\\The Last Caretaker\\Content",
                "Voyage",
                "Binaries",
                binaryDirectory,
                executableName);

            var result = GameIdentityMatchPolicy.IsReasonableUnrealExecutablePath(
                executablePath,
                "Voyage");

            Assert.True(result);
        }

        [Fact]
        public void IsReasonableUnrealExecutablePath_RejectsExecutableOutsideBinariesLayout()
        {
            var result = GameIdentityMatchPolicy.IsReasonableUnrealExecutablePath(
                @"D:\Games\Voyage\Voyage-Win64-Shipping.exe",
                "Voyage");

            Assert.False(result);
        }

        [Fact]
        public void IsReasonableUnrealExecutablePath_RejectsDifferentUnrealProject()
        {
            var result = GameIdentityMatchPolicy.IsReasonableUnrealExecutablePath(
                @"D:\Games\OtherVoyage\Binaries\Win64\OtherVoyage-Win64-Shipping.exe",
                "Voyage");

            Assert.False(result);
        }

        [Fact]
        public void IsReasonableUnrealExecutablePath_RejectsEngineExecutable()
        {
            var result = GameIdentityMatchPolicy.IsReasonableUnrealExecutablePath(
                @"D:\Games\Voyage\Engine\Binaries\Win64\UnrealGame-Win64-Shipping.exe",
                "Engine");

            Assert.False(result);
        }
    }
}
