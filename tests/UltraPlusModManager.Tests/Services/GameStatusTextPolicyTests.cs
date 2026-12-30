using UltraPlusModManager.Services;
using Xunit;

namespace UltraPlusModManager.Tests.Services
{
    public class GameStatusTextPolicyTests
    {
        [Theory]
        [InlineData(false, false)]
        [InlineData(false, true)]
        [InlineData(true, false)]
        [InlineData(true, true)]
        public void LogReadError_TakesPriorityWhileRunning(bool active, bool missing)
        {
            Assert.Equal("Running - Unable to read UE4SS log",
                GameStatusTextPolicy.GetStatusText(true, active, missing, true));
            Assert.Equal("#FFA500", GameStatusTextPolicy.GetStatusColor(true, missing, true));
        }

        [Fact]
        public void LogReadError_DoesNotOverrideStoppedStatus()
        {
            Assert.Equal("Not Running", GameStatusTextPolicy.GetStatusText(false, false, false, true));
            Assert.Equal("#808080", GameStatusTextPolicy.GetStatusColor(false, false, true));
        }

        [Fact]
        public void ClearedLogReadError_AllowsActiveStatus()
        {
            Assert.Equal("Running - U+ Extensions Active",
                GameStatusTextPolicy.GetStatusText(true, true, false, false));
            Assert.Equal("#00AA00", GameStatusTextPolicy.GetStatusColor(true, false, false));
        }

        [Fact]
        public void GetStatusText_NotRunning_ReturnsNotRunning()
        {
            Assert.Equal(
                "Not Running",
                GameStatusTextPolicy.GetStatusText(false, false, true));
        }

        [Fact]
        public void GetStatusText_ActiveExtensions_ReturnsActiveStatus()
        {
            Assert.Equal(
                "Running - U+ Extensions Active",
                GameStatusTextPolicy.GetStatusText(true, true, false));
        }

        [Fact]
        public void GetStatusText_UE4SSWithoutUltraPlus_ReturnsNotDetectedStatus()
        {
            Assert.Equal(
                "Running - U+ not detected",
                GameStatusTextPolicy.GetStatusText(true, false, true));
        }

        [Fact]
        public void GetStatusText_RunningWithoutSpecialState_ReturnsRunning()
        {
            Assert.Equal(
                "Running",
                GameStatusTextPolicy.GetStatusText(true, false, false));
        }

        [Fact]
        public void GetStatusText_ActiveExtensionsTakePriorityOverMissingFlag()
        {
            Assert.Equal(
                "Running - U+ Extensions Active",
                GameStatusTextPolicy.GetStatusText(true, true, true));
        }

        [Theory]
        [InlineData(false, false, "#808080")]
        [InlineData(true, true, "#FFA500")]
        [InlineData(true, false, "#00AA00")]
        public void GetStatusColor_ReflectsRuntimeHealth(
            bool isRunning,
            bool isUltraPlusMissing,
            string expectedColor)
        {
            Assert.Equal(
                expectedColor,
                GameStatusTextPolicy.GetStatusColor(isRunning, isUltraPlusMissing));
        }
    }
}