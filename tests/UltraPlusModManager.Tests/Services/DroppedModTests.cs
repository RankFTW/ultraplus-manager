using UltraPlusModManager.Models;
using UltraPlusModManager.Services;
using Xunit;

namespace UltraPlusModManager.Tests.Services;

public class DroppedModTests
{
    private static Game Target(string name, string platform = "Steam", params string[] prefixes) =>
        new() { Name = name, Platform = platform, Config = new GameConfig { mod_filename_prefixes = prefixes.ToList() } };

    [Theory]
    [InlineData("CodeVein2 Ultra Plus v1.2.3.zip")]
    [InlineData("Code_Vein_2_Ultra_Plus_v1.2.3_test.7z")]
    [InlineData("CODEVEIN2-UltraPlus-v1.2.3.ZIP")]
    [InlineData("Code Vein 2 U+ v1.2.3.zip")]
    public void MatchesOnlyTheFullGameName(string file)
    {
        var drop = new DroppedMod(file);
        Assert.True(drop.Matches(Target("CodeVein2")));
        Assert.False(drop.Matches(Target("CodeVein")));
        Assert.False(drop.Matches(Target("CodeVein2", "GamePass")));
    }

    [Theory]
    [InlineData("Avowed Ultra Skin v1.zip")]
    [InlineData("Avowed NoFog Ultra Plus v1.zip")]
    [InlineData("Avowed Ultra Plush v1.zip")]
    [InlineData("OtherGame Ultra Plus v1.zip")]
    public void DoesNotGuessFromSimilarNames(string file)
        => Assert.False(new DroppedMod(file).Matches(Target("Avowed")));

    [Fact]
    public void SignedAttachmentMatchesGamePassOnly()
    {
        var drop = new DroppedMod(null, new Uri("https://cdn.discordapp.com/attachments/1/2/Avowed_Ultra_Plus_v2.1-gamepass.7z?ex=123"));
        Assert.True(drop.Matches(Target("Avowed", "GamePass")));
        Assert.False(drop.Matches(Target("Avowed")));
    }

    [Fact]
    public void HonorsModSourcesAndCustomPrefixes()
    {
        var generic = new DroppedMod("UE5_Generic_Ultra_Plus_v1.0.7z");
        Assert.True(generic.Matches(Target("Manual", "GamePass", "UE5_Generic")));
        Assert.True(generic.Matches(Target("Avowed", "Steam", "UE5_Generic")));
        Assert.False(generic.Matches(Target("Manual", "Steam", "UE4_Generic")));
        Assert.False(new DroppedMod("Avowed Ultra Plus v1.zip").Matches(Target("Avowed", "Steam", "UE5_Generic")));
        Assert.True(new DroppedMod("Cyberpunk Ultra Plus v1.zip").Matches(Target("Cyberpunk2077", "GOG", "Cyberpunk2077 UltraPlus")));
        Assert.True(new DroppedMod("TheWitcher3_UltraPlus_v2.zip").Matches(Target("Witcher", "GOG", "TheWitcher3 Ultra Plus")));
    }

    [Fact]
    public void OnlyRecognizesAddonsConfiguredForTheTargetGame()
    {
        var game = Target("AtomicHeart");
        var drop = new DroppedMod("AtomicHeart_DLSSRRReShadeFix_Ultra_Plus_v1.0.0.zip");
        Assert.False(drop.Matches(game));
        var addon = new GameAddon { FileName = "DLSSRRReShadeFix" };
        game.Config.addons.Add(addon);
        Assert.True(drop.Matches(game));
        Assert.Same(addon, drop.FindAddon(game));
        var storeSpecific = new DroppedMod("AtomicHeart_DLSSRRReShadeFix_Ultra_Plus_v1.0.0-gamepass.zip");
        Assert.False(storeSpecific.Matches(game));
        Assert.True(storeSpecific.Matches(game, platformRequired: false));
        Assert.Null(new DroppedMod("AtomicHeart Ultra Plus v1.0.0.zip").FindAddon(game));
        Assert.False(new DroppedMod("UltraPlusLumenEnhance_HWRT_Addon_alpha12.zip").Matches(game));
    }

    [Fact]
    public void RejectsUnrelatedPackageContents()
    {
        Assert.False(DroppedMod.ContainsUltraPlusFiles(new[]
        {
            new ModArchiveFile("other.dll", 12), new ModArchiveFile("UltraPlus_README.txt", 52),
            new ModArchiveFile("NotUltraPlusExtensions/scripts/main.lua", 64)
        }));
        Assert.True(DroppedMod.ContainsUltraPlusFiles(new[] { new ModArchiveFile("Content/Paks/~UltraPlus_Avowed_P.pak", 12) }));
        Assert.True(DroppedMod.ContainsUltraPlusFiles(new[] { new ModArchiveFile(@"ue4ss\Mods\UltraPlusExtensions\scripts\main.lua", 12) }));
    }
}
