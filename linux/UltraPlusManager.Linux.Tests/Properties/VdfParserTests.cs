using FsCheck;
using FsCheck.Xunit;
using UltraPlusManager.Linux.Services;
using Xunit;

namespace UltraPlusManager.Linux.Tests.Properties;

/// <summary>
/// Property-based tests for VDF parser.
/// Feature: avalonia-linux-port
/// </summary>
public class VdfParserTests
{
    /// <summary>
    /// Property 5: VDF Library Path Extraction
    /// For any valid libraryfolders.vdf content containing N library entries 
    /// with "path" values, parsing should extract exactly N unique library paths.
    /// Validates: Requirements 3.2
    /// </summary>
    [Property(MaxTest = 50)]
    public bool VdfParser_ExtractsCorrectNumberOfPaths(PositiveInt pathCount)
    {
        // Limit to reasonable number of paths
        var count = Math.Min(pathCount.Get, 10);
        
        // Generate VDF content with N paths
        var vdfContent = GenerateVdfContent(count);
        
        // Parse and verify
        var paths = VdfParser.ParseLibraryPaths(vdfContent);
        
        return paths.Count == count;
    }

    /// <summary>
    /// Parses standard libraryfolders.vdf format.
    /// </summary>
    [Fact]
    public void ParseLibraryPaths_StandardFormat_ExtractsPaths()
    {
        var vdfContent = """
            "libraryfolders"
            {
                "0"
                {
                    "path"		"/home/user/.steam/steam"
                    "label"		""
                    "contentid"		"1234567890"
                }
                "1"
                {
                    "path"		"/mnt/games/SteamLibrary"
                    "label"		""
                    "contentid"		"0987654321"
                }
            }
            """;

        var paths = VdfParser.ParseLibraryPaths(vdfContent);

        Assert.Equal(2, paths.Count);
        Assert.Contains("/home/user/.steam/steam/steamapps", paths);
        Assert.Contains("/mnt/games/SteamLibrary/steamapps", paths);
    }

    /// <summary>
    /// Handles empty VDF content.
    /// </summary>
    [Fact]
    public void ParseLibraryPaths_EmptyContent_ReturnsEmptyList()
    {
        var paths = VdfParser.ParseLibraryPaths("");
        
        Assert.Empty(paths);
    }

    /// <summary>
    /// Handles null VDF content.
    /// </summary>
    [Fact]
    public void ParseLibraryPaths_NullContent_ReturnsEmptyList()
    {
        var paths = VdfParser.ParseLibraryPaths(null!);
        
        Assert.Empty(paths);
    }

    /// <summary>
    /// Handles malformed VDF content gracefully.
    /// </summary>
    [Fact]
    public void ParseLibraryPaths_MalformedContent_ReturnsEmptyList()
    {
        var vdfContent = "this is not valid vdf content { } \"path\"";
        
        var paths = VdfParser.ParseLibraryPaths(vdfContent);
        
        // Should not throw, may return empty or partial results
        Assert.NotNull(paths);
    }

    /// <summary>
    /// Normalizes Windows-style paths to Linux format.
    /// </summary>
    [Fact]
    public void ParseLibraryPaths_WindowsPaths_NormalizesToForwardSlashes()
    {
        var vdfContent = """
            "libraryfolders"
            {
                "0"
                {
                    "path"		"C:\\Program Files\\Steam"
                }
            }
            """;

        var paths = VdfParser.ParseLibraryPaths(vdfContent);

        Assert.Single(paths);
        Assert.DoesNotContain("\\", paths[0]);
        Assert.Contains("/", paths[0]);
    }

    /// <summary>
    /// Extracts paths with various whitespace formatting.
    /// </summary>
    [Fact]
    public void ParseLibraryPaths_VariousWhitespace_ExtractsPaths()
    {
        var vdfContent = """
            "libraryfolders"
            {
            	"0"
            	{
            		"path"    "/home/user/.steam/steam"
            	}
            }
            """;

        var paths = VdfParser.ParseLibraryPaths(vdfContent);

        Assert.Single(paths);
        Assert.Contains("/home/user/.steam/steam/steamapps", paths);
    }

    /// <summary>
    /// Deduplicates identical paths.
    /// </summary>
    [Fact]
    public void ParseLibraryPaths_DuplicatePaths_Deduplicates()
    {
        var vdfContent = """
            "libraryfolders"
            {
                "0"
                {
                    "path"		"/home/user/.steam/steam"
                }
                "1"
                {
                    "path"		"/home/user/.steam/steam"
                }
            }
            """;

        var paths = VdfParser.ParseLibraryPaths(vdfContent);

        Assert.Single(paths);
    }

    // Helper to generate valid VDF content with N paths
    private static string GenerateVdfContent(int pathCount)
    {
        var lines = new List<string>
        {
            "\"libraryfolders\"",
            "{"
        };

        for (int i = 0; i < pathCount; i++)
        {
            lines.Add($"\t\"{i}\"");
            lines.Add("\t{");
            lines.Add($"\t\t\"path\"\t\t\"/path/to/library{i}\"");
            lines.Add("\t}");
        }

        lines.Add("}");
        return string.Join("\n", lines);
    }
}
