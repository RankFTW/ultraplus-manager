using UltraPlusModManager.Services;
using Xunit;

namespace UltraPlusModManager.Tests.Services
{
    public class UltraPlusVersionResolverTests
    {
        [Fact]
        public void Resolve_DetectedVersionFileTakesPriority()
        {
            var version = UltraPlusVersionResolver.Resolve(" 3.1.0 ", "2.5.0");

            Assert.Equal("3.1.0", version);
        }

        [Fact]
        public void Resolve_MissingVersionFileFallsBackToInstallRegistry()
        {
            var version = UltraPlusVersionResolver.Resolve(null, " 2.5.0 ");

            Assert.Equal("2.5.0", version);
        }

        [Fact]
        public void Resolve_EmptyVersionFileFallsBackToInstallRegistry()
        {
            var version = UltraPlusVersionResolver.Resolve(" ", "2.5.0");

            Assert.Equal("2.5.0", version);
        }

        [Fact]
        public void Resolve_ReturnsUnknownWhenNeitherSourceIsAvailable()
        {
            var version = UltraPlusVersionResolver.Resolve(null, " ");

            Assert.Equal("Unknown", version);
        }
    }
}