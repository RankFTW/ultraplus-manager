using UltraPlusModManager.Services;
using Xunit;

namespace UltraPlusModManager.Tests.Services
{
    public sealed class GamePassInstallCandidateIndexTests
    {
        [Fact]
        public void EnumerateBaseGameCandidates_ExcludesOptionalPackageDirectory()
        {
            var index = new GamePassInstallCandidateIndex();
            index.Add(@"D:\XboxGames\Avowed", "Microsoft.Avowed");
            index.Add(@"D:\XboxGames\Avowed Digital Extras", "Microsoft.AvowedDigitalExtras");

            index.MarkOptionalPackage("Microsoft.AvowedDigitalExtras");

            var candidate = Assert.Single(index.EnumerateBaseGameCandidates());
            Assert.Equal(@"D:\XboxGames\Avowed", candidate.DirectoryPath);
            Assert.Equal("Microsoft.Avowed", candidate.IdentityName);
        }

        [Fact]
        public void MarkOptionalPackage_MatchesIdentityCaseInsensitively()
        {
            var index = new GamePassInstallCandidateIndex();
            index.Add(@"D:\XboxGames\Extras", "Publisher.OptionalContent");

            index.MarkOptionalPackage("publisher.optionalcontent");

            Assert.Empty(index.EnumerateBaseGameCandidates());
        }

        [Fact]
        public void EnumerateBaseGameCandidates_PreservesCandidatesWithoutPackageMetadata()
        {
            var index = new GamePassInstallCandidateIndex();
            index.Add(@"D:\XboxGames\OpaqueFolder", null);

            var candidate = Assert.Single(index.EnumerateBaseGameCandidates());

            Assert.Equal(@"D:\XboxGames\OpaqueFolder", candidate.DirectoryPath);
        }

        [Fact]
        public void TryGetDirectory_ResolvesMutableDirectoryFromPackageIdentity()
        {
            var index = new GamePassInstallCandidateIndex();
            index.Add(@"D:\XboxGames\Avowed", "Microsoft.Avowed");

            var found = index.TryGetDirectory("microsoft.avowed", out var directoryPath);

            Assert.True(found);
            Assert.Equal(@"D:\XboxGames\Avowed", directoryPath);
        }
    }
}
