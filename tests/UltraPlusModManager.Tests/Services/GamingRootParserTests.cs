using System.Text;
using UltraPlusModManager.Services;
using Xunit;

namespace UltraPlusModManager.Tests.Services
{
    public class GamingRootParserTests
    {
        [Fact]
        public void ParseRelativePaths_ReadsStructuredUtf16Paths()
        {
            var bytes = CreateStructuredMarker("XboxGames", @"Games\Secondary");

            var paths = GamingRootParser.ParseRelativePaths(bytes);

            Assert.Equal(2, paths.Count);
            Assert.Contains("XboxGames", paths, StringComparer.OrdinalIgnoreCase);
            Assert.Contains(@"Games\Secondary", paths, StringComparer.OrdinalIgnoreCase);
        }

        [Theory]
        [InlineData(null)]
        [InlineData("")]
        [InlineData("NOTX")]
        public void ParseRelativePaths_RejectsInvalidHeaders(string? header)
        {
            var bytes = header == null ? null : Encoding.ASCII.GetBytes(header);

            var paths = GamingRootParser.ParseRelativePaths(bytes!);

            Assert.Empty(paths);
        }

        [Fact]
        public void ParseRelativePaths_TrimsDirectorySeparators()
        {
            var bytes = CreateStructuredMarker(@"\XboxGames\");

            var paths = GamingRootParser.ParseRelativePaths(bytes);

            Assert.Single(paths);
            Assert.Equal("XboxGames", paths[0]);
        }

        private static byte[] CreateStructuredMarker(params string[] paths)
        {
            using var stream = new MemoryStream();
            stream.Write(Encoding.ASCII.GetBytes("RGBX"));
            stream.Write(BitConverter.GetBytes(paths.Length));
            foreach (var path in paths)
            {
                stream.Write(Encoding.Unicode.GetBytes(path));
                stream.WriteByte(0);
                stream.WriteByte(0);
            }

            return stream.ToArray();
        }
    }
}
