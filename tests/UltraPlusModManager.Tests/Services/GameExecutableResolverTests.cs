using System.Text;
using UltraPlusModManager.Services;
using Xunit;

namespace UltraPlusModManager.Tests.Services
{
    public sealed class GameExecutableResolverTests : IDisposable
    {
        private readonly string _temporaryDirectory;

        public GameExecutableResolverTests()
        {
            _temporaryDirectory = Path.Combine(
                Path.GetTempPath(),
                $"game_executable_resolver_{Guid.NewGuid():N}");
            Directory.CreateDirectory(_temporaryDirectory);
        }

        public void Dispose()
        {
            try
            {
                if (Directory.Exists(_temporaryDirectory))
                    Directory.Delete(_temporaryDirectory, true);
            }
            catch
            {
            }
        }

        [Fact]
        public void Resolve_UsesConfiguredSteamExecutablePath()
        {
            var executablePath = CreateExecutable(
                "Windows",
                "GameProject",
                "Binaries",
                "Win64",
                "GameProject-Win64-Shipping.exe");

            var resolvedPath = GameExecutableResolver.Resolve(new GameExecutableSearchOptions
            {
                InstallRootPath = _temporaryDirectory,
                Platform = "Steam",
                ConfiguredExecutablePath = "Windows/GameProject/Binaries/Win64/GameProject-Win64-Shipping.exe",
                UnrealProjectPath = "GameProject"
            });

            Assert.Equal(executablePath, resolvedPath, StringComparer.OrdinalIgnoreCase);
        }

        [Theory]
        [InlineData("WinGDK")]
        [InlineData("WinGRTS")]
        public void Resolve_UsesGamePassExecutableAcrossGdkLayouts(string binariesDirectoryName)
        {
            var executablePath = CreateExecutable(
                "Content",
                "GameProject",
                "Binaries",
                binariesDirectoryName,
                $"GameProject-{binariesDirectoryName}-Shipping.exe");

            var resolvedPath = GameExecutableResolver.Resolve(new GameExecutableSearchOptions
            {
                InstallRootPath = _temporaryDirectory,
                Platform = "GamePass",
                GamePassExecutablePath = $"Content/GameProject/Binaries/{binariesDirectoryName}/GameProject-{binariesDirectoryName}-Shipping.exe",
                UnrealProjectPath = "GameProject"
            });

            Assert.Equal(executablePath, resolvedPath, StringComparer.OrdinalIgnoreCase);
        }

        [Fact]
        public void Resolve_FallsBackToShippingExecutableWhenMetadataIsMissing()
        {
            var expectedExecutablePath = CreateExecutable(
                "UnexpectedProject",
                "Binaries",
                "Win64",
                "UnexpectedProject-Win64-Shipping.exe");
            CreateExecutable("Launcher.exe");

            var resolvedPath = GameExecutableResolver.Resolve(new GameExecutableSearchOptions
            {
                InstallRootPath = _temporaryDirectory,
                Platform = "Epic"
            });

            Assert.Equal(expectedExecutablePath, resolvedPath, StringComparer.OrdinalIgnoreCase);
        }

        [Fact]
        public void Resolve_ExcludesEngineExecutables()
        {
            CreateExecutable("Engine", "Binaries", "Win64", "UnrealGame-Win64-Shipping.exe");
            var expectedExecutablePath = CreateExecutable(
                "RealGame",
                "Binaries",
                "Win64",
                "RealGame-Win64-Shipping.exe");

            var resolvedPath = GameExecutableResolver.Resolve(new GameExecutableSearchOptions
            {
                InstallRootPath = _temporaryDirectory,
                Platform = "Steam"
            });

            Assert.Equal(expectedExecutablePath, resolvedPath, StringComparer.OrdinalIgnoreCase);
        }

        [Fact]
        public void Resolve_SkipsExecutablesInsideUnrealAssetContent()
        {
            Directory.CreateDirectory(Path.Combine(_temporaryDirectory, "GameProject", "Binaries"));
            CreateExecutable(
                "GameProject",
                "Content",
                "ThirdPartyTool",
                "Decoy-Win64-Shipping.exe");

            var resolvedPath = GameExecutableResolver.Resolve(new GameExecutableSearchOptions
            {
                InstallRootPath = _temporaryDirectory,
                Platform = "Steam"
            });

            Assert.Null(resolvedPath);
        }

        [Fact]
        public void Resolve_WhenGivenProjectContentRoot_SearchesProjectBinariesInstead()
        {
            var executablePath = CreateExecutable(
                "GameProject",
                "Binaries",
                "Win64",
                "GameProject-Win64-Shipping.exe");
            var contentDirectory = Path.Combine(_temporaryDirectory, "GameProject", "Content");
            Directory.CreateDirectory(contentDirectory);

            var resolvedPath = GameExecutableResolver.Resolve(new GameExecutableSearchOptions
            {
                InstallRootPath = contentDirectory,
                Platform = "GamePass"
            });

            Assert.Equal(executablePath, resolvedPath, StringComparer.OrdinalIgnoreCase);
        }

        [Fact]
        public void Resolve_PrefersExplicitExecutableOverride()
        {
            var configuredExecutablePath = CreateExecutable(
                "Configured",
                "Binaries",
                "Win64",
                "Configured-Win64-Shipping.exe");
            var explicitExecutablePath = CreateExecutable(
                "Selected",
                "Binaries",
                "Win64",
                "Selected-Win64-Shipping.exe");

            var resolvedPath = GameExecutableResolver.Resolve(new GameExecutableSearchOptions
            {
                InstallRootPath = _temporaryDirectory,
                Platform = "Steam",
                ConfiguredExecutablePath = Path.GetRelativePath(_temporaryDirectory, configuredExecutablePath),
                ExplicitExecutablePath = explicitExecutablePath
            });

            Assert.Equal(explicitExecutablePath, resolvedPath, StringComparer.OrdinalIgnoreCase);
        }

        [Theory]
        [InlineData("Win64", "Steam")]
        [InlineData("WinGDK", "GamePass")]
        [InlineData("WinGRTS", "GamePass")]
        public void InferInstallRootFromExecutable_RemovesConfiguredStoreLayout(
            string binariesDirectoryName,
            string platform)
        {
            var prefix = platform == "GamePass" ? new[] { "Content" } : new[] { "Windows" };
            var executableSegments = prefix
                .Concat(new[]
                {
                    "GameProject",
                    "Binaries",
                    binariesDirectoryName,
                    $"GameProject-{binariesDirectoryName}-Shipping.exe"
                })
                .ToArray();
            var executablePath = CreateExecutable(executableSegments);
            var configuredRelativePath = Path.Combine(executableSegments);

            var inferredRoot = GameExecutableResolver.InferInstallRootFromExecutable(new GameExecutableSearchOptions
            {
                ExplicitExecutablePath = executablePath,
                Platform = platform,
                ConfiguredExecutablePath = platform == "GamePass" ? null : configuredRelativePath,
                GamePassExecutablePath = platform == "GamePass" ? configuredRelativePath : null,
                UnrealProjectPath = "GameProject"
            });

            Assert.Equal(_temporaryDirectory, inferredRoot, StringComparer.OrdinalIgnoreCase);
        }

        private string CreateExecutable(params string[] relativePathSegments)
        {
            var executablePath = Path.Combine(new[] { _temporaryDirectory }
                .Concat(relativePathSegments)
                .ToArray());
            Directory.CreateDirectory(Path.GetDirectoryName(executablePath)!);
            File.WriteAllText(executablePath, "test executable");
            return Path.GetFullPath(executablePath);
        }
    }
}
