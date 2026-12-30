using UltraPlusModManager.Services;
using Xunit;

namespace UltraPlusModManager.Tests.Services
{
    public class UE4SSSignatureCleanupTests : IDisposable
    {
        private readonly string _temporaryDirectory;

        public UE4SSSignatureCleanupTests()
        {
            _temporaryDirectory = Path.Combine(
                Path.GetTempPath(),
                $"ue4ss_signature_cleanup_{Guid.NewGuid():N}");
            Directory.CreateDirectory(_temporaryDirectory);
        }

        public void Dispose()
        {
            try
            {
                if (Directory.Exists(_temporaryDirectory))
                {
                    Directory.Delete(_temporaryDirectory, true);
                }
            }
            catch
            {
            }
        }

        [Theory]
        [InlineData(@"Game\Binaries\Win64\ue4ss\UE4SS_Signatures\FName.lua")]
        [InlineData("Game/Binaries/WinGDK/ue4ss/ue4ss_signatures/FName.lua")]
        [InlineData(@"UE4SS_Signatures\nested\Signature.lua")]
        public void IsSignaturePath_ReturnsTrueForSignatureDirectory(string path)
        {
            Assert.True(UE4SSSignatureCleanup.IsSignaturePath(path));
        }

        [Theory]
        [InlineData(@"Game\Binaries\Win64\ue4ss\Mods\UltraPlusExtensions\scripts\main.lua")]
        [InlineData(@"Game\Binaries\Win64\ue4ss\UE4SS_Signatures_Backup\FName.lua")]
        [InlineData("")]
        public void IsSignaturePath_ReturnsFalseOutsideSignatureDirectory(string path)
        {
            Assert.False(UE4SSSignatureCleanup.IsSignaturePath(path));
        }

        [Fact]
        public void SynchronizeSignatureDirectories_RemovesEverythingNotInCurrentArchive()
        {
            var signatureDirectory = Path.Combine(_temporaryDirectory, "ue4ss", "UE4SS_Signatures");
            var modDirectory = Path.Combine(_temporaryDirectory, "ue4ss", "Mods", "UltraPlusExtensions");
            Directory.CreateDirectory(signatureDirectory);
            Directory.CreateDirectory(modDirectory);

            var currentSignature = Path.Combine(signatureDirectory, "Current.lua");
            var staleSignature = Path.Combine(signatureDirectory, "Stale.lua");
            var untrackedSignature = Path.Combine(signatureDirectory, "User.lua");
            var currentModFile = Path.Combine(modDirectory, "main.lua");
            File.WriteAllText(currentSignature, "current");
            File.WriteAllText(staleSignature, "stale");
            File.WriteAllText(untrackedSignature, "untracked");
            File.WriteAllText(currentModFile, "keep");

            var deletedCount = UE4SSSignatureCleanup.SynchronizeSignatureDirectories(
                new[] { currentSignature },
                new PathResolutionService());

            Assert.Equal(2, deletedCount);
            Assert.True(File.Exists(currentSignature));
            Assert.False(File.Exists(staleSignature));
            Assert.False(File.Exists(untrackedSignature));
            Assert.True(File.Exists(currentModFile));
        }

        [Fact]
        public void SynchronizeSignatureDirectories_RemovesStaleNestedDirectories()
        {
            var signatureDirectory = Path.Combine(_temporaryDirectory, "ue4ss", "UE4SS_Signatures");
            var currentDirectory = Path.Combine(signatureDirectory, "Current");
            var staleDirectory = Path.Combine(signatureDirectory, "Old", "Nested");
            Directory.CreateDirectory(currentDirectory);
            Directory.CreateDirectory(staleDirectory);

            var currentSignature = Path.Combine(currentDirectory, "Current.lua");
            var staleSignature = Path.Combine(staleDirectory, "Stale.lua");
            File.WriteAllText(currentSignature, "current");
            File.WriteAllText(staleSignature, "stale");

            var deletedCount = UE4SSSignatureCleanup.SynchronizeSignatureDirectories(
                new[] { currentSignature },
                new PathResolutionService());

            Assert.Equal(1, deletedCount);
            Assert.True(File.Exists(currentSignature));
            Assert.False(File.Exists(staleSignature));
            Assert.False(Directory.Exists(Path.Combine(signatureDirectory, "Old")));
        }

        [Fact]
        public void SynchronizeSignatureDirectories_IgnoresNonSignaturePaths()
        {
            var signatureDirectory = Path.Combine(_temporaryDirectory, "ue4ss", "UE4SS_Signatures");
            var modDirectory = Path.Combine(_temporaryDirectory, "ue4ss", "Mods", "UltraPlusExtensions");
            Directory.CreateDirectory(signatureDirectory);
            Directory.CreateDirectory(modDirectory);

            var staleSignature = Path.Combine(signatureDirectory, "Stale.lua");
            var modFile = Path.Combine(modDirectory, "main.lua");
            File.WriteAllText(staleSignature, "stale");
            File.WriteAllText(modFile, "mod");

            var deletedCount = UE4SSSignatureCleanup.SynchronizeSignatureDirectories(
                new[] { modFile },
                new PathResolutionService());

            Assert.Equal(0, deletedCount);
            Assert.True(File.Exists(staleSignature));
            Assert.True(File.Exists(modFile));
        }
    }
}