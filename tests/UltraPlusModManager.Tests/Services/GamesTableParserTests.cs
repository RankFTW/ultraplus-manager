using UltraPlusModManager.Services;
using Xunit;

namespace UltraPlusModManager.Tests.Services;

public class GamesTableParserTests
{
    [Fact]
    public void Parse_ExtractsRowsLinksAndDecodesEntities()
    {
        const string html = """
            <table>
              <thead>
                <tr><th>Game</th><th>Status</th><th>Nexus</th><th>Wiki</th><th>Notes</th></tr>
              </thead>
              <tbody>
                <tr>
                  <td>Hogwarts Legacy &amp; DLC</td>
                  <td>Supported</td>
                  <td><a href="https://www.nexusmods.com/hogwartslegacy/mods/660">Nexus Page</a></td>
                  <td><a href="https://wiki.ultraplus.example/hogwarts">Wiki Guide</a></td>
                  <td>Supports <b>RT</b> &amp; DLSS</td>
                </tr>
                <tr>
                  <td>Unsafe Game</td>
                  <td>Beta</td>
                  <td><a href="javascript:alert(1)">Click Me</a></td>
                  <td>N/A</td>
                  <td>Plain note</td>
                </tr>
              </tbody>
            </table>
            """;

        var entries = GamesTableParser.Parse(html);

        Assert.Equal(2, entries.Count);

        Assert.Equal("Hogwarts Legacy & DLC", entries[0].Game);
        Assert.Equal("Supported", entries[0].Status);
        Assert.Equal("Nexus Page", entries[0].NexusText);
        Assert.Equal("https://www.nexusmods.com/hogwartslegacy/mods/660", entries[0].NexusUrl);
        Assert.True(entries[0].HasNexusUrl);
        Assert.Equal("Wiki Guide", entries[0].WikiText);
        Assert.Equal("https://wiki.ultraplus.example/hogwarts", entries[0].WikiUrl);
        Assert.Equal("Supports RT & DLSS", entries[0].Notes);

        Assert.Equal("Unsafe Game", entries[1].Game);
        Assert.Null(entries[1].NexusUrl);
        Assert.False(entries[1].HasNexusUrl);
        Assert.True(entries[1].HasNexusPlainText);
        Assert.Equal("Click Me", entries[1].NexusText);
        Assert.Equal("N/A", entries[1].WikiText);
        Assert.Null(entries[1].WikiUrl);
    }

    [Fact]
    public void Parse_NullOrEmptyHtml_ReturnsEmptyList()
    {
        Assert.Empty(GamesTableParser.Parse(null));
        Assert.Empty(GamesTableParser.Parse("   "));
    }
}
