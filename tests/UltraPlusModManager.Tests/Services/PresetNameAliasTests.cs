using UltraPlusModManager.Services;
using Xunit;

namespace UltraPlusModManager.Tests.Services
{
    public class PresetNameAliasTests
    {
        [Theory]
        [InlineData("uplus_defaults")]
        [InlineData("UPLUS_DEFAULTS")]
        public void ToDisplayName_Defaults_ReturnsRecommendedAlias(string presetName)
        {
            Assert.Equal("uplus_recommended", PresetNameAlias.ToDisplayName(presetName));
        }

        [Theory]
        [InlineData("uplus_recommended")]
        [InlineData("UPLUS_RECOMMENDED")]
        public void ToStorageName_RecommendedAlias_ReturnsDefaultsFileName(string presetName)
        {
            Assert.Equal("uplus_defaults", PresetNameAlias.ToStorageName(presetName));
        }

        [Theory]
        [InlineData("high")]
        [InlineData("custom_preset")]
        public void AliasConversions_UnrelatedPresetPassesThrough(string presetName)
        {
            Assert.Equal(presetName, PresetNameAlias.ToDisplayName(presetName));
            Assert.Equal(presetName, PresetNameAlias.ToStorageName(presetName));
        }

        [Theory]
        [InlineData("uplus_defaults")]
        [InlineData("uplus_recommended")]
        [InlineData("UPLUS_RECOMMENDED")]
        public void IsReservedBuiltInName_BothNamesAreReserved(string presetName)
        {
            Assert.True(PresetNameAlias.IsReservedBuiltInName(presetName));
        }

        [Fact]
        public void IsReservedBuiltInName_CustomNameIsNotReserved()
        {
            Assert.False(PresetNameAlias.IsReservedBuiltInName("my_preset"));
        }
    }
}