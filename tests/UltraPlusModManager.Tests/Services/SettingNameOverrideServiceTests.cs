using System.Reflection;
using System.Text.Json;
using UltraPlusModManager.Services;
using Xunit;

namespace UltraPlusModManager.Tests.Services
{
    public class SettingNameOverrideServiceTests
    {
        [Theory]
        [InlineData("AutoApplyConfig", "Automatically Apply Configuration")]
        [InlineData("AOIntensity", "Ambient Occlusion Intensity")]
        [InlineData("DLSS_Upscaled_DOF", "DLSS Upscaled Depth of Field")]
        [InlineData("RTSkyLight", "RT Sky Light")]
        [InlineData("RTSkylight", "RT Skylight")]
        public void GetDisplayName_KnownSetting_ReturnsCuratedName(string key, string expected)
        {
            var service = CreateEmbeddedOnlyService();

            Assert.Equal(expected, service.GetDisplayName(key));
        }

        [Fact]
        public void GetDisplayName_UnknownSetting_PreservesRawKey()
        {
            var service = CreateEmbeddedOnlyService();

            Assert.Equal("FutureSetting", service.GetDisplayName("FutureSetting"));
        }

        [Fact]
        public void GetDisplayName_ValidCache_PrefersDownloadedOverride()
        {
            var cachePath = CreateCacheFile("{\"AutoApplyConfig\":\"Cached Name\"}");
            try
            {
                var service = new SettingNameOverrideService(cachePath);

                Assert.Equal("Cached Name", service.GetDisplayName("AutoApplyConfig"));
            }
            finally
            {
                File.Delete(cachePath);
            }
        }

        [Fact]
        public void Reload_ChangedCache_AppliesNewOverride()
        {
            var cachePath = CreateCacheFile("{\"AutoApplyConfig\":\"First Name\"}");
            try
            {
                var service = new SettingNameOverrideService(cachePath);
                File.WriteAllText(cachePath, "{\"AutoApplyConfig\":\"Updated Name\"}");

                service.Reload();

                Assert.Equal("Updated Name", service.GetDisplayName("AutoApplyConfig"));
            }
            finally
            {
                File.Delete(cachePath);
            }
        }

        [Fact]
        public void GetDisplayName_InvalidCache_FallsBackToEmbeddedOverride()
        {
            var cachePath = CreateCacheFile("not json");
            try
            {
                var service = new SettingNameOverrideService(cachePath);

                Assert.Equal("Automatically Apply Configuration", service.GetDisplayName("AutoApplyConfig"));
            }
            finally
            {
                File.Delete(cachePath);
            }
        }

        [Fact]
        public void OverrideDatasets_CoverEveryDumpedSetting()
        {
            var assembly = Assembly.GetExecutingAssembly();
            var dumpKeys = ReadKeys(assembly, "TestData.extensions_v2_settings_dump.json");
            var nameKeys = ReadKeys(assembly, "UltraPlusModManager.src.Data.UltraPlusSettings_name_overrides.json");
            var descriptionKeys = ReadKeys(assembly, "TestData.UltraPlusSettings_description_overrides.json");

            Assert.Equal(212, dumpKeys.Count);
            Assert.True(dumpKeys.SetEquals(nameKeys));
            Assert.True(dumpKeys.SetEquals(descriptionKeys));
        }

        private static HashSet<string> ReadKeys(Assembly assembly, string resourceName)
        {
            using var stream = assembly.GetManifestResourceStream(resourceName);
            Assert.NotNull(stream);
            using var document = JsonDocument.Parse(stream);

            return document.RootElement.EnumerateObject()
                .Select(property => property.Name)
                .ToHashSet(StringComparer.Ordinal);
        }

        private static SettingNameOverrideService CreateEmbeddedOnlyService()
        {
            return new SettingNameOverrideService(Path.Combine(Path.GetTempPath(), $"missing-{Guid.NewGuid():N}.json"));
        }

        private static string CreateCacheFile(string content)
        {
            var path = Path.Combine(Path.GetTempPath(), $"name-overrides-{Guid.NewGuid():N}.json");
            File.WriteAllText(path, content);
            return path;
        }
    }
}