using UltraPlusModManager.Services;
using Xunit;

namespace UltraPlusModManager.Tests.Services
{
    public class AddonVersionLabelTests
    {
        [Theory]
        [InlineData("Game HDNatureTextures Ultra Plus v1.0.0.7z", "v1.0.0")]
        [InlineData("Game HDNatureTextures Ultra Plus v1.0.0.zip", "v1.0.0")]
        [InlineData("Game HDNatureTextures v1.7z", "v1")]
        [InlineData("Game HDNatureTextures v2.1_gamepass.7Z", "v2.1_gamepass")]
        [InlineData("Game HDNatureTextures", null)]
        public void FromRegistryVersion_IgnoresArchiveExtension(string registryVersion, string? expected)
        {
            Assert.Equal(expected, AddonVersionLabel.FromRegistryVersion(registryVersion));
        }
    }
}
