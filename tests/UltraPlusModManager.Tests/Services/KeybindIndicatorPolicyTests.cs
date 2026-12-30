using UltraPlusModManager.Services;
using Xunit;

namespace UltraPlusModManager.Tests.Services
{
    public class KeybindIndicatorPolicyTests
    {
        [Theory]
        [InlineData("on")]
        [InlineData("ON")]
        [InlineData(" On ")]
        public void ShouldShow_EnableKeybindsOnWithKeybind_ReturnsTrue(string enableKeybindsValue)
        {
            Assert.True(KeybindIndicatorPolicy.ShouldShow(enableKeybindsValue, "F12"));
        }

        [Theory]
        [InlineData("off")]
        [InlineData("false")]
        [InlineData("0")]
        [InlineData("")]
        [InlineData(null)]
        public void ShouldShow_EnableKeybindsNotOn_ReturnsFalse(string? enableKeybindsValue)
        {
            Assert.False(KeybindIndicatorPolicy.ShouldShow(enableKeybindsValue, "F12"));
        }

        [Theory]
        [InlineData("")]
        [InlineData(" ")]
        [InlineData(null)]
        public void ShouldShow_MissingIndicatorKeybind_ReturnsFalse(string? keybind)
        {
            Assert.False(KeybindIndicatorPolicy.ShouldShow("on", keybind));
        }
    }
}