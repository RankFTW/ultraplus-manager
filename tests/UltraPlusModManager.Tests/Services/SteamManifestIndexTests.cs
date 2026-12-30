using UltraPlusModManager.Services;
using Xunit;

namespace UltraPlusModManager.Tests.Services
{
    public sealed class SteamManifestIndexTests : IDisposable
    {
        private readonly string _steamAppsDirectory;

        public SteamManifestIndexTests()
        {
            _steamAppsDirectory = Path.Combine(
                Path.GetTempPath(),
                $"steam_manifest_index_{Guid.NewGuid():N}");
            Directory.CreateDirectory(_steamAppsDirectory);
        }

        public void Dispose()
        {
            try
            {
                if (Directory.Exists(_steamAppsDirectory))
                    Directory.Delete(_steamAppsDirectory, true);
            }
            catch
            {
            }
        }

        [Fact]
        public void LoadAppIdsByInstallDirectory_IndexesEveryManifestInOneLibrary()
        {
            WriteManifest("100", "First Game");
            WriteManifest("200", "SecondGame");

            var index = SteamManifestIndex.LoadAppIdsByInstallDirectory(_steamAppsDirectory);

            Assert.Equal(2, index.Count);
            Assert.Equal("100", index["First Game"]);
            Assert.Equal("200", index["SecondGame"]);
        }

        [Fact]
        public void LoadAppIdsByInstallDirectory_UsesCaseInsensitiveInstallDirectoryKeys()
        {
            WriteManifest("300", "MixedCaseGame");

            var index = SteamManifestIndex.LoadAppIdsByInstallDirectory(_steamAppsDirectory);

            Assert.True(index.TryGetValue("mixedcasegame", out var appId));
            Assert.Equal("300", appId);
        }

        [Fact]
        public void LoadAppIdsByInstallDirectory_IgnoresMalformedManifestAndKeepsValidOnes()
        {
            File.WriteAllText(
                Path.Combine(_steamAppsDirectory, "appmanifest_400.acf"),
                "not a valid Steam manifest");
            WriteManifest("500", "ValidGame");

            var index = SteamManifestIndex.LoadAppIdsByInstallDirectory(_steamAppsDirectory);

            Assert.Single(index);
            Assert.Equal("500", index["ValidGame"]);
        }

        [Fact]
        public void LoadAppIdsByInstallDirectory_ReturnsEmptyIndexForMissingLibrary()
        {
            var missingDirectory = Path.Combine(_steamAppsDirectory, "Missing");

            var index = SteamManifestIndex.LoadAppIdsByInstallDirectory(missingDirectory);

            Assert.Empty(index);
        }

        private void WriteManifest(string appId, string installDirectory)
        {
            File.WriteAllText(
                Path.Combine(_steamAppsDirectory, $"appmanifest_{appId}.acf"),
                $"\"AppState\"\n{{\n    \"appid\"    \"{appId}\"\n    \"installdir\"    \"{installDirectory}\"\n}}");
        }
    }
}
