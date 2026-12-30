using UltraPlusModManager.Services;
using Xunit;

namespace UltraPlusModManager.Tests.Services
{
    public sealed class GamePlatformDetectionTests : IDisposable
    {
        private readonly string _root = Path.Combine(Path.GetTempPath(), Guid.NewGuid().ToString());

        [Theory]
        [InlineData("Games")]
        [InlineData("XboxGames")]
        [InlineData("WindowsApps")]
        public void Detect_UnverifiedLibraryEntryUsesRegularArchive(string library)
        {
            var directory = Path.Combine(_root, library, "TestGame");
            Directory.CreateDirectory(directory);
            var platform = GamePlatformDetection.Detect(directory, "Unknown");

            Assert.Equal("Unknown", platform);
            Assert.True(ModDownloadPlatformPolicy.Matches("TestGame Ultra Plus v1.0.zip", platform, "TestGame"));
            Assert.False(ModDownloadPlatformPolicy.Matches("TestGame Ultra Plus v1.0-gamepass.zip", platform, "TestGame"));
        }

        [Theory]
        [InlineData("MicrosoftGame.config")]
        [InlineData("Content/MicrosoftGame.config")]
        [InlineData("Content/GameLaunchHelper.exe")]
        public void Detect_InstallationEvidenceIdentifiesGamePass(string marker)
        {
            var directory = Path.Combine(_root, "Games", "TestGame");
            var markerPath = Path.Combine(directory, marker);
            Directory.CreateDirectory(Path.GetDirectoryName(markerPath)!);
            File.WriteAllText(markerPath, string.Empty);

            Assert.Equal("GamePass", GamePlatformDetection.Detect(directory, "Unknown"));
        }

        [Theory]
        [InlineData("Epic")]
        [InlineData("GamePass")]
        public void Detect_PreservesMetadataPlatform(string platform)
        {
            Assert.Equal(platform, GamePlatformDetection.Detect(Path.Combine(_root, "Games", "TestGame"), platform));
        }

        public void Dispose()
        {
            if (Directory.Exists(_root)) Directory.Delete(_root, true);
        }
    }
}