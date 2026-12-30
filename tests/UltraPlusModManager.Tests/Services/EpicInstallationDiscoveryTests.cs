using System.Text.Json;
using UltraPlusModManager.Services;
using Xunit;

namespace UltraPlusModManager.Tests.Services
{
    public sealed class EpicInstallationDiscoveryTests : IDisposable
    {
        private readonly string _root = Path.Combine(Path.GetTempPath(), Guid.NewGuid().ToString());
        private readonly List<string> _messages = new();

        private string DirectoryAt(string name)
        {
            var path = Path.GetFullPath(Path.Combine(_root, name));
            Directory.CreateDirectory(path);
            return path;
        }

        private void WriteManifest(string name, object data) => File.WriteAllText(
            Path.Combine(DirectoryAt("EpicGamesLauncher/Data/Manifests"), name + ".item"), JsonSerializer.Serialize(data));

        private void WriteList(params EpicInstallation[] installations) => File.WriteAllText(
            Path.Combine(DirectoryAt("UnrealEngineLauncher"), "LauncherInstalled.dat"),
            JsonSerializer.Serialize(new { InstallationList = installations }));

        private IReadOnlyList<EpicInstallation> Discover() => EpicInstallationDiscovery.Discover(_root, path => path, _messages.Add);

        [Fact]
        public void Discover_UsesRegisteredPathWhenManifestPathIsStale()
        {
            var actual = DirectoryAt("Games/CustomFolder");
            WriteManifest("game", new { AppName = "OpaqueApp", DisplayName = "Avowed", InstallLocation = Path.Combine(_root, "Missing") });
            WriteList(new EpicInstallation { AppName = "opaqueapp", InstallLocation = actual });

            var installation = Assert.Single(Discover());
            Assert.Equal(actual, installation.InstallLocation);
            Assert.Equal("Avowed", installation.DisplayName);
            Assert.Contains(_messages, message => message.Contains("using LauncherInstalled.dat"));
        }

        [Fact]
        public void Discover_ValidManifestSurvivesStaleOrMissingApplicationList()
        {
            var actual = DirectoryAt("Custom/Folder");
            WriteManifest("game", new { AppName = "App", InstallLocation = actual });
            Assert.Equal(actual, Assert.Single(Discover()).InstallLocation);
            WriteList(new EpicInstallation { AppName = "App", InstallLocation = Path.Combine(_root, "Missing") });
            Assert.Equal(actual, Assert.Single(Discover()).InstallLocation);
        }

        [Fact]
        public void Discover_ConflictingManifestsPreferRegisteredPath()
        {
            var first = DirectoryAt("First");
            var second = DirectoryAt("Second");
            WriteManifest("a", new { AppName = "App", InstallLocation = first });
            WriteManifest("b", new { AppName = "APP", InstallLocation = second });
            Assert.Empty(Discover());

            WriteList(new EpicInstallation { AppName = "App", InstallLocation = second });
            Assert.Equal(second, Assert.Single(Discover()).InstallLocation);
        }

        [Fact]
        public void Discover_CollapsesDuplicatePaths()
        {
            var actual = DirectoryAt("Game");
            WriteManifest("a", new { AppName = "App", InstallLocation = actual });
            WriteManifest("b", new { AppName = "App", InstallLocation = actual + Path.DirectorySeparatorChar });
            Assert.Single(Discover());
        }

        [Fact]
        public void Discover_RejectsAmbiguousFallbackPaths()
        {
            WriteManifest("a", new { AppName = "App", InstallLocation = "" });
            WriteList(new EpicInstallation { AppName = "App", InstallLocation = DirectoryAt("One") },
                new EpicInstallation { AppName = "App", InstallLocation = DirectoryAt("Two") });
            Assert.Empty(Discover());
        }

        [Fact]
        public void Discover_BadMetadataDoesNotHideOtherGames()
        {
            var manifests = DirectoryAt("EpicGamesLauncher/Data/Manifests");
            File.WriteAllText(Path.Combine(manifests, "bad.item"), "{broken");
            WriteManifest("empty", new { });
            WriteManifest("null", (object)null!);
            File.WriteAllText(Path.Combine(DirectoryAt("UnrealEngineLauncher"), "LauncherInstalled.dat"), "{broken");
            WriteManifest("good", new { AppName = "Good", InstallLocation = DirectoryAt("Game") });

            Assert.Equal("Good", Assert.Single(Discover()).AppName);
            Assert.Contains(_messages, message => message.Contains("bad.item"));
            Assert.Contains(_messages, message => message.Contains("installation list"));
        }

        [Fact]
        public void Discover_IncompleteManifestCannotBeResurrectedByApplicationList()
        {
            var actual = DirectoryAt("Game");
            WriteManifest("game", new { AppName = "App", InstallLocation = actual, bIsIncompleteInstall = true });
            WriteList(new EpicInstallation { AppName = "App", InstallLocation = actual });
            Assert.Empty(Discover());
            Assert.Contains(_messages, message => message.Contains("incomplete installation"));
        }

        [Theory]
        [InlineData("games", null, true)]
        [InlineData(null, null, true)]
        [InlineData("addons", "Base", false)]
        [InlineData("addons/launchable", "Base", true)]
        [InlineData("plugins/engine", null, false)]
        [InlineData("digitalextras", null, false)]
        [InlineData("applications", null, false)]
        public void GetExclusionReason_ClassifiesContent(string? category, string? parent, bool allowed)
        {
            var manifest = new EpicInstallation
            {
                AppName = "App", MainGameAppName = parent,
                AppCategories = category == null ? null : new[] { category }
            };
            Assert.Equal(allowed, EpicInstallationDiscovery.GetExclusionReason(manifest) == null);
        }

        [Fact]
        public void GetExclusionReason_RecognizesPluginMetadata()
        {
            Assert.NotNull(EpicInstallationDiscovery.GetExclusionReason(new EpicInstallation { CompatibleApps = new[] { "UE_5.5" } }));
            Assert.NotNull(EpicInstallationDiscovery.GetExclusionReason(new EpicInstallation { TechnicalType = "plugins/engine" }));
        }

        [Theory]
        [InlineData("Avowed", true)]
        [InlineData("AVOWED™", true)]
        [InlineData("Avowed Digital Extras", false)]
        [InlineData("", false)]
        public void MatchesAlias_UsesExactNormalizedTitleNotSubstring(string title, bool expected)
        {
            Assert.Equal(expected, EpicInstallationDiscovery.MatchesAlias(title, new[] { "Avowed" }));
        }

        public void Dispose()
        {
            if (Directory.Exists(_root)) Directory.Delete(_root, true);
        }
    }
}