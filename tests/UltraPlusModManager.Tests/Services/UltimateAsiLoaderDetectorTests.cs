using UltraPlusModManager.Services;
using Xunit;

namespace UltraPlusModManager.Tests.Services
{
    public class UltimateAsiLoaderDetectorTests : IDisposable
    {
        private readonly string _testDirectory = Path.Combine(
            Path.GetTempPath(),
            $"UltimateAsiLoaderDetectorTests_{Guid.NewGuid():N}");

        public UltimateAsiLoaderDetectorTests()
        {
            Directory.CreateDirectory(_testDirectory);
        }

        [Theory]
        [InlineData("Requires Ultimate ASI Loader", true)]
        [InlineData("requires ultimate asi loader before use", true)]
        [InlineData("Unrelated add-on", false)]
        [InlineData("", false)]
        [InlineData(null, false)]
        public void IsRequiredByAddonDescription_DetectsMarker(
            string? description,
            bool expected)
        {
            Assert.Equal(
                expected,
                UltimateAsiLoaderDetector.IsRequiredByAddonDescription(description));
        }

        [Fact]
        public void FindLoaderPath_ReturnsDllWithMatchingFileDescription()
        {
            var unrelatedPath = CreateFile("unrelated.dll");
            var loaderPath = CreateFile("version.dll");

            var result = UltimateAsiLoaderDetector.FindLoaderPath(
                _testDirectory,
                path => path == loaderPath ? "Ultimate ASI Loader v7.9" : "Other library");

            Assert.Equal(loaderPath, result);
            Assert.NotEqual(unrelatedPath, result);
        }

        [Fact]
        public void FindLoaderPath_AcceptsWinmmProxyName()
        {
            var loaderPath = CreateFile("winmm.dll");

            var result = UltimateAsiLoaderDetector.FindLoaderPath(
                _testDirectory,
                _ => "ultimate asi loader");

            Assert.Equal(loaderPath, result);
        }

        [Fact]
        public void FindLoaderPath_DoesNotTrustFilenameWithoutMatchingDescription()
        {
            CreateFile("version.dll");
            CreateFile("winmm.dll");

            var result = UltimateAsiLoaderDetector.FindLoaderPath(
                _testDirectory,
                _ => "Unrelated proxy library");

            Assert.Null(result);
        }

        [Fact]
        public void FindLoaderPath_IgnoresMatchingNonDllFiles()
        {
            CreateFile("loader.txt");

            var result = UltimateAsiLoaderDetector.FindLoaderPath(
                _testDirectory,
                _ => "Ultimate ASI Loader");

            Assert.Null(result);
        }

        [Fact]
        public void FindLoaderPath_ReturnsNullForMissingFolder()
        {
            var result = UltimateAsiLoaderDetector.FindLoaderPath(
                Path.Combine(_testDirectory, "missing"),
                _ => "Ultimate ASI Loader");

            Assert.Null(result);
        }

        public void Dispose()
        {
            Directory.Delete(_testDirectory, recursive: true);
        }

        private string CreateFile(string fileName)
        {
            var path = Path.Combine(_testDirectory, fileName);
            File.WriteAllBytes(path, Array.Empty<byte>());
            return path;
        }
    }
}