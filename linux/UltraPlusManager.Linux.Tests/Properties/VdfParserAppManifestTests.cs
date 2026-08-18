using UltraPlusManager.Linux.Services;
using Xunit;

namespace UltraPlusManager.Linux.Tests.Properties;

/// <summary>
/// Covers VdfParser.ParseAppManifest, which extracts the Steam AppID and install
/// directory from an appmanifest_&lt;appid&gt;.acf file, used to resolve a detected
/// game's Steam AppID for the ProtonDB badge/link.
/// </summary>
public class VdfParserAppManifestTests
{
    private const string RealisticManifest = """
        "AppState"
        {
        	"appid"		"2358720"
        	"Universe"		"1"
        	"name"		"Black Myth: Wukong"
        	"StateFlags"		"4"
        	"installdir"		"BlackMythWukong"
        	"LastUpdated"		"1786787882"
        }
        """;

    [Fact]
    public void ParseAppManifest_RealisticManifest_ExtractsAppIdAndInstallDir()
    {
        var (appId, installDir) = VdfParser.ParseAppManifest(RealisticManifest);

        Assert.Equal("2358720", appId);
        Assert.Equal("BlackMythWukong", installDir);
    }

    [Fact]
    public void ParseAppManifest_EmptyContent_ReturnsNulls()
    {
        var (appId, installDir) = VdfParser.ParseAppManifest("");

        Assert.Null(appId);
        Assert.Null(installDir);
    }

    [Fact]
    public void ParseAppManifest_MissingInstallDir_ReturnsNullInstallDirOnly()
    {
        var content = "\"AppState\"\n{\n\t\"appid\"\t\t\"123\"\n}";

        var (appId, installDir) = VdfParser.ParseAppManifest(content);

        Assert.Equal("123", appId);
        Assert.Null(installDir);
    }
}
