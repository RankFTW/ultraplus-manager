using System;
using UltraPlusModManager.Services;
using Xunit;

namespace UltraPlusModManager.Tests.Services
{
    public class UltraPlusConfigMergeTests
    {
        [Fact]
        public void Merge_KeepsTheValuesTheUserAssigned()
        {
            var shipped = new[] { "Bloom=game", "DepthOfField=on", "LODBias=game" };
            var user = new[] { "Bloom=1.5", "DepthOfField=off", "LODBias=game" };

            var merged = UltraPlusConfigMerge.Merge(shipped, user);

            Assert.Equal(new[] { "Bloom=1.5", "DepthOfField=off", "LODBias=game" }, merged);
        }

        [Fact]
        public void Merge_AddsSettingsIntroducedByTheRelease()
        {
            var shipped = new[] { "Bloom=game", "NewSetting=game" };
            var user = new[] { "Bloom=2.0" };

            var merged = UltraPlusConfigMerge.Merge(shipped, user);

            Assert.Equal(new[] { "Bloom=2.0", "NewSetting=game" }, merged);
        }

        [Fact]
        public void Merge_DropsSettingsTheReleaseRetired()
        {
            var shipped = new[] { "Bloom=game" };
            var user = new[] { "Bloom=2.0", "RetiredSetting=on" };

            var merged = UltraPlusConfigMerge.Merge(shipped, user);

            Assert.Equal(new[] { "Bloom=2.0" }, merged);
        }

        [Fact]
        public void Merge_PreservesShippedCommentsAndLayout()
        {
            var shipped = new[]
            {
                "; Ultra+ Configuration File",
                "",
                "; Bloom intensity (0.0 = off, 1.0 = default)",
                "Bloom=game",
                "",
                "; F7",
                "LightingAO=lumen"
            };
            var user = new[] { "; my own note", "Bloom=1.25", "LightingAO=gtao" };

            var merged = UltraPlusConfigMerge.Merge(shipped, user);

            Assert.Equal(
                new[]
                {
                    "; Ultra+ Configuration File",
                    "",
                    "; Bloom intensity (0.0 = off, 1.0 = default)",
                    "Bloom=1.25",
                    "",
                    "; F7",
                    "LightingAO=gtao"
                },
                merged);
        }

        [Fact]
        public void Merge_KeepsShippedInlineCommentAndDropsTheUsersStaleOne()
        {
            var shipped = new[] { "Denoiser=game; new option list" };
            var user = new[] { "Denoiser=temporal; old option list" };

            var merged = UltraPlusConfigMerge.Merge(shipped, user);

            Assert.Equal(new[] { "Denoiser=temporal; new option list" }, merged);
        }

        [Fact]
        public void Merge_IgnoresSettingsTheUserCommentedOut()
        {
            var shipped = new[] { "Bloom=game" };
            var user = new[] { ";Bloom=2.0", "; Bloom=3.0" };

            var merged = UltraPlusConfigMerge.Merge(shipped, user);

            Assert.Equal(new[] { "Bloom=game" }, merged);
        }

        [Fact]
        public void Merge_MatchesKeysRegardlessOfCase()
        {
            var shipped = new[] { "Bloom=game" };
            var user = new[] { "bloom=1.5" };

            var merged = UltraPlusConfigMerge.Merge(shipped, user);

            Assert.Equal(new[] { "Bloom=1.5" }, merged);
        }

        [Fact]
        public void Merge_ReadsValuesThatUseSurroundingWhitespace()
        {
            var shipped = new[] { "Bloom=game" };
            var user = new[] { "  Bloom=  1.5  " };

            var merged = UltraPlusConfigMerge.Merge(shipped, user);

            Assert.Equal(new[] { "Bloom=1.5" }, merged);
        }

        [Fact]
        public void Merge_LeavesSectionHeadersAlone()
        {
            var shipped = new[] { "[GlobalKeybinds]", "ApplySettings=F12" };
            var user = new[] { "[GlobalKeybinds]", "ApplySettings=ALT+F9" };

            var merged = UltraPlusConfigMerge.Merge(shipped, user);

            Assert.Equal(new[] { "[GlobalKeybinds]", "ApplySettings=ALT+F9" }, merged);
        }

        [Fact]
        public void Merge_ReturnsShippedFileWhenTheUserHasNothingAssigned()
        {
            var shipped = new[] { "; header", "Bloom=game" };

            Assert.Equal(shipped, UltraPlusConfigMerge.Merge(shipped, Array.Empty<string>()));
            Assert.Equal(shipped, UltraPlusConfigMerge.Merge(shipped, null));
        }

        [Fact]
        public void Merge_RejectsAMissingShippedFile()
        {
            Assert.Throws<ArgumentNullException>(() => UltraPlusConfigMerge.Merge(null, new[] { "Bloom=1.0" }));
        }

        [Fact]
        public void ReadValues_SkipsCommentsBlanksAndSectionHeaders()
        {
            var values = UltraPlusConfigMerge.ReadValues(new[]
            {
                "; a comment",
                "",
                "[Section]",
                "Bloom=1.5",
                "Denoiser=temporal; trailing note"
            });

            Assert.Equal(2, values.Count);
            Assert.Equal("1.5", values["Bloom"]);
            Assert.Equal("temporal", values["Denoiser"]);
        }
    }
}
