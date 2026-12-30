using UltraPlusModManager.Services;
using Xunit;

namespace UltraPlusModManager.Tests.Services
{
    /// <summary>
    /// Covers games that declare <c>executable_directory</c> (Phantom Blade Zero: platform/steam) because
    /// their UE4SS-loading executable is not under Binaries/Win*.
    /// </summary>
    public sealed class ExecutableDirectoryLayoutTests : IDisposable
    {
        private const string ExecutableDirectory = "platform/steam";

        private readonly string _installRoot = Path.Combine(
            Path.GetTempPath(),
            $"executable_directory_{Guid.NewGuid():N}",
            "PBZ");

        private string ProjectPath => Path.Combine(_installRoot, "ProjectPBZ");
        private string ExecutableFolder => Path.Combine(_installRoot, "platform", "steam");
        private string ExecutablePath => Path.Combine(ExecutableFolder, "PBZ.exe");

        public void Dispose()
        {
            try
            {
                var parent = Path.GetDirectoryName(_installRoot)!;
                if (Directory.Exists(parent)) Directory.Delete(parent, true);
            }
            catch
            {
            }
        }

        private void CreateInstallation()
        {
            Directory.CreateDirectory(ExecutableFolder);
            Directory.CreateDirectory(Path.Combine(ProjectPath, "Content", "Paks"));
            Directory.CreateDirectory(Path.Combine(_installRoot, "steam"));
            File.WriteAllText(ExecutablePath, "game");
            File.WriteAllText(Path.Combine(_installRoot, "steam_api64.dll"), "api");
            File.WriteAllText(Path.Combine(_installRoot, "steam", "Helper.exe"), "helper");
        }

        [Theory]
        [InlineData("platform/steam", "platform/steam")]
        [InlineData(@"platform\steam", "platform/steam")]
        [InlineData("/platform/steam/", "")]
        [InlineData("./platform//steam/", "platform/steam")]
        [InlineData("", "")]
        [InlineData(null, "")]
        [InlineData("../outside", "")]
        [InlineData("platform/../../outside", "")]
        [InlineData("C:/Games/PBZ", "")]
        public void Normalize_AcceptsOnlyRelativeForwardSlashDirectories(string? value, string expected)
        {
            Assert.Equal(expected, ExecutableDirectoryLayout.Normalize(value));
            Assert.Equal(expected.Length > 0, ExecutableDirectoryLayout.IsConfigured(value));
        }

        [Fact]
        public void Ue4ssAndConfigPaths_HangOffTheExecutableDirectory()
        {
            var ue4ssPath = ExecutableDirectoryLayout.GetUE4SSDirectory(_installRoot, ExecutableDirectory);

            Assert.Equal(Path.Combine(_installRoot, "platform", "steam", "ue4ss"), ue4ssPath);
            Assert.Equal(
                Path.Combine(ue4ssPath!, "Mods", "UltraPlusExtensions", "scripts", "config", "UltraPlusConfig.ini"),
                ExecutableDirectoryLayout.GetConfigPath(ue4ssPath));
            Assert.Equal(ExecutableFolder, ExecutableDirectoryLayout.GetDirectory(_installRoot, ExecutableDirectory));
            Assert.Null(ExecutableDirectoryLayout.GetUE4SSDirectory(_installRoot, null));
            Assert.Null(ExecutableDirectoryLayout.GetDirectory(_installRoot, ""));
        }

        [Theory]
        [InlineData("ProjectPBZ/Content/Paks/~mods/~UltraPlus_PhantomBladeZero_P.pak", "ProjectPBZ/Content/Paks/~mods/~UltraPlus_PhantomBladeZero_P.pak")]
        [InlineData("ProjectPBZ/Content/Paks/~mods/~UltraPlus_PhantomBladeZero_P.utoc", "ProjectPBZ/Content/Paks/~mods/~UltraPlus_PhantomBladeZero_P.utoc")]
        [InlineData("platform/steam/dwmapi.dll", "platform/steam/dwmapi.dll")]
        [InlineData("platform/steam/ue4ss/UE4SS.dll", "platform/steam/ue4ss/UE4SS.dll")]
        [InlineData("platform/steam/ue4ss/Mods/UltraPlusExtensions/scripts/config/UltraPlusConfig.ini", "platform/steam/ue4ss/Mods/UltraPlusExtensions/scripts/config/UltraPlusConfig.ini")]
        [InlineData(@"Platform\Steam\DWMAPI.dll", "platform/steam/DWMAPI.dll")]
        public void ResolveDestinationPath_MapsExecutableDirectoryEntriesUnderInstallRoot(string archivePath, string expectedRelativePath)
        {
            var destinationPath = ModArchivePathMapper.ResolveDestinationPath(
                archivePath,
                _installRoot,
                ProjectPath,
                ExecutablePath,
                installRootOnly: false,
                configuredExecutableDirectory: ExecutableDirectory);

            Assert.Equal(
                Path.Combine(_installRoot, expectedRelativePath.Replace('/', Path.DirectorySeparatorChar)),
                destinationPath,
                StringComparer.OrdinalIgnoreCase);
        }

        [Fact]
        public void ResolveDestinationPath_DoesNotCaptureSiblingFoldersWithAPrefixOfTheExecutableDirectory()
        {
            // "platform/steamworks" must not match "platform/steam"; it falls through to the install root.
            var destinationPath = ModArchivePathMapper.ResolveDestinationPath(
                "platform/steamworks/tool.dll",
                _installRoot,
                ProjectPath,
                ExecutablePath,
                installRootOnly: false,
                configuredExecutableDirectory: ExecutableDirectory);

            Assert.Equal(
                Path.Combine(_installRoot, "platform", "steamworks", "tool.dll"),
                destinationPath,
                StringComparer.OrdinalIgnoreCase);
        }

        [Fact]
        public void ResolveDestinationPath_RejectsExecutableDirectoryEntriesThatEscapeTheInstallRoot()
        {
            Assert.Throws<InvalidDataException>(() => ModArchivePathMapper.ResolveDestinationPath(
                "platform/steam/../../../outside.dll",
                _installRoot,
                ProjectPath,
                ExecutablePath,
                installRootOnly: false,
                configuredExecutableDirectory: ExecutableDirectory));
        }

        [Fact]
        public void ResolveDestinationPath_WithoutTheFieldKeepsBinariesMapping()
        {
            var gameExecutable = Path.Combine(ProjectPath, "Binaries", "Win64", "ProjectPBZ-Win64-Shipping.exe");

            var destinationPath = ModArchivePathMapper.ResolveDestinationPath(
                "ProjectPBZ/Binaries/Win64/dwmapi.dll",
                _installRoot,
                ProjectPath,
                gameExecutable,
                installRootOnly: false);

            Assert.Equal(
                Path.Combine(ProjectPath, "Binaries", "Win64", "dwmapi.dll"),
                destinationPath,
                StringComparer.OrdinalIgnoreCase);
        }

        [Fact]
        public void InferInstallRoot_StripsTheExecutableDirectoryFromTheExecutablePath()
        {
            Assert.Equal(_installRoot, ExecutableDirectoryLayout.InferInstallRoot(ExecutablePath, ExecutableDirectory));
            Assert.Equal(
                _installRoot,
                ExecutableDirectoryLayout.InferInstallRoot(
                    Path.Combine(_installRoot, "PLATFORM", "Steam", "Other.exe"),
                    @"platform\steam"));
            Assert.Null(ExecutableDirectoryLayout.InferInstallRoot(
                Path.Combine(_installRoot, "ProjectPBZ", "Binaries", "Win64", "PBZ.exe"), ExecutableDirectory));
            Assert.Null(ExecutableDirectoryLayout.InferInstallRoot(ExecutablePath, ""));
        }

        [Fact]
        public void InferInstallRootFromExecutable_UsesExecutableDirectoryEvenWhenTheExecutableNameDiffers()
        {
            var root = GameExecutableResolver.InferInstallRootFromExecutable(new GameExecutableSearchOptions
            {
                ExplicitExecutablePath = Path.Combine(ExecutableFolder, "RenamedLauncher.exe"),
                Platform = "Steam",
                ConfiguredExecutablePath = "platform/steam/PBZ.exe",
                UnrealProjectPath = "ProjectPBZ",
                ExecutableDirectory = ExecutableDirectory
            });

            Assert.Equal(_installRoot, root);
        }

        [Fact]
        public void InferInstallRootFromExecutable_WithoutTheFieldKeepsTheExecutableFolderFallback()
        {
            var root = GameExecutableResolver.InferInstallRootFromExecutable(new GameExecutableSearchOptions
            {
                ExplicitExecutablePath = Path.Combine(ExecutableFolder, "RenamedLauncher.exe"),
                Platform = "Steam",
                UnrealProjectPath = "ProjectPBZ"
            });

            Assert.Equal(ExecutableFolder, root);
        }

        [Fact]
        public void Resolve_FindsTheExecutableInsideTheExecutableDirectory()
        {
            CreateInstallation();

            var resolved = GameExecutableResolver.Resolve(new GameExecutableSearchOptions
            {
                InstallRootPath = _installRoot,
                Platform = "Steam",
                ConfiguredExecutablePath = "platform/steam/PBZ.exe",
                UnrealProjectPath = "ProjectPBZ",
                ExecutableDirectory = ExecutableDirectory
            });

            Assert.Equal(ExecutablePath, resolved, StringComparer.OrdinalIgnoreCase);
        }

        [Fact]
        public void Resolve_ScansOnlyTheExecutableDirectoryWhenTheConfiguredPathIsMissing()
        {
            CreateInstallation();
            File.Delete(ExecutablePath);
            var discovered = Path.Combine(ExecutableFolder, "PBZ-Renamed.exe");
            File.WriteAllText(discovered, "game");
            File.WriteAllText(Path.Combine(ExecutableFolder, "CrashReportClient.exe"), "crash");

            var resolved = GameExecutableResolver.Resolve(new GameExecutableSearchOptions
            {
                InstallRootPath = _installRoot,
                Platform = "Steam",
                PreferredExecutableName = "PBZ.exe",
                ExecutableDirectory = ExecutableDirectory
            });

            Assert.Equal(discovered, resolved, StringComparer.OrdinalIgnoreCase);
        }

        [Fact]
        public void Resolve_IgnoresExecutablesOutsideTheExecutableDirectory()
        {
            CreateInstallation();
            File.Delete(ExecutablePath);

            var resolved = GameExecutableResolver.Resolve(new GameExecutableSearchOptions
            {
                InstallRootPath = _installRoot,
                Platform = "Steam",
                PreferredExecutableName = "Helper.exe",
                ExecutableDirectory = ExecutableDirectory
            });

            Assert.Null(resolved);
        }

        [Fact]
        public void ManualFolderResolver_AcceptsAnExecutableInTheExecutableDirectory()
        {
            CreateInstallation();

            var fromFolder = ManualGameFolderResolver.ResolveExecutable(
                _installRoot, "Steam", ExecutableDirectory, "platform/steam/PBZ.exe", "PBZ.exe");

            Assert.Equal(ExecutablePath, fromFolder, StringComparer.OrdinalIgnoreCase);
            Assert.Equal(
                ExecutablePath,
                ManualGameFolderResolver.TryResolveExecutableInDirectory(_installRoot, "Steam", ExecutableDirectory),
                StringComparer.OrdinalIgnoreCase);
        }

        [Fact]
        public void ManualFolderResolver_RejectsFoldersThatAreNotTheInstallRoot()
        {
            CreateInstallation();

            Assert.Null(ManualGameFolderResolver.TryResolveExecutableInDirectory(
                Path.Combine(_installRoot, "ProjectPBZ"), "Steam", ExecutableDirectory));
            Assert.Throws<InvalidOperationException>(() => ManualGameFolderResolver.ResolveExecutable(
                Path.Combine(_installRoot, "steam"), "Steam", ExecutableDirectory));
        }

        [Fact]
        public void IdentityPolicy_AcceptsExecutableInTheExecutableDirectoryAndStillRequiresWinBinariesOtherwise()
        {
            Assert.True(GameIdentityMatchPolicy.IsReasonableUnrealExecutablePath(
                ExecutablePath, "ProjectPBZ", ExecutableDirectory));
            Assert.False(GameIdentityMatchPolicy.IsReasonableUnrealExecutablePath(
                Path.Combine(_installRoot, "other", "PBZ.exe"), "ProjectPBZ", ExecutableDirectory));
            Assert.False(GameIdentityMatchPolicy.IsReasonableUnrealExecutablePath(ExecutablePath, "ProjectPBZ"));
            Assert.True(GameIdentityMatchPolicy.IsReasonableUnrealExecutablePath(
                Path.Combine(ProjectPath, "Binaries", "Win64", "ProjectPBZ-Win64-Shipping.exe"), "ProjectPBZ"));
        }
    }
}
