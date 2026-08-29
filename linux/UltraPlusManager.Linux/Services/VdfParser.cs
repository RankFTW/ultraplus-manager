using System;
using System.Collections.Generic;
using System.IO;
using System.Text.RegularExpressions;

namespace UltraPlusManager.Linux.Services;

/// <summary>
/// Parser for Steam VDF (Valve Data Format) files.
/// Used to parse libraryfolders.vdf to find Steam library locations.
/// </summary>
public static class VdfParser
{
    /// <summary>
    /// Parses libraryfolders.vdf and extracts all Steam library paths.
    /// </summary>
    /// <param name="vdfContent">The content of libraryfolders.vdf</param>
    /// <returns>List of library paths (steamapps directories)</returns>
    public static List<string> ParseLibraryPaths(string vdfContent)
    {
        var libraryPaths = new List<string>();
        
        if (string.IsNullOrWhiteSpace(vdfContent))
            return libraryPaths;

        try
        {
            var lines = vdfContent.Split(new[] { '\r', '\n' }, StringSplitOptions.RemoveEmptyEntries);
            
            bool inLibrarySection = false;
            int braceDepth = 0;
            
            foreach (var rawLine in lines)
            {
                var line = rawLine.Trim();
                if (string.IsNullOrEmpty(line)) continue;
                
                // Track brace depth for nested sections
                if (line == "{")
                {
                    braceDepth++;
                    continue;
                }
                if (line == "}")
                {
                    braceDepth--;
                    if (braceDepth <= 1) inLibrarySection = false;
                    continue;
                }
                
                // Check if we're entering a library section (numbered entries like "0", "1", etc.)
                if (braceDepth == 1 && line.StartsWith('"') && line.EndsWith('"'))
                {
                    var sectionName = line.Trim('"');
                    if (int.TryParse(sectionName, out _))
                    {
                        inLibrarySection = true;
                    }
                    continue;
                }
                
                // Extract path from library sections
                if (inLibrarySection && braceDepth == 2 && line.Contains("\"path\""))
                {
                    var pathMatch = Regex.Match(line, @"""path""\s*""([^""]+)""");
                    if (pathMatch.Success)
                    {
                        var path = pathMatch.Groups[1].Value;
                        // Normalize path separators for Linux
                        path = path.Replace("\\\\", "/").Replace("\\", "/");
                        
                        // Add steamapps subdirectory
                        var steamappsPath = Path.Combine(path, "steamapps").Replace("\\", "/");
                        
                        if (!libraryPaths.Contains(steamappsPath))
                        {
                            libraryPaths.Add(steamappsPath);
                        }
                    }
                }
            }
        }
        catch (Exception ex)
        {
            Console.WriteLine($"Error parsing VDF: {ex.Message}");
        }
        
        return libraryPaths;
    }

    /// <summary>
    /// Parses libraryfolders.vdf from a file path.
    /// </summary>
    /// <param name="vdfPath">Path to libraryfolders.vdf</param>
    /// <returns>List of library paths</returns>
    public static List<string> ParseLibraryPathsFromFile(string vdfPath)
    {
        if (!File.Exists(vdfPath))
        {
            Console.WriteLine($"VDF file not found: {vdfPath}");
            return new List<string>();
        }

        try
        {
            var content = File.ReadAllText(vdfPath);
            return ParseLibraryPaths(content);
        }
        catch (IOException ex)
        {
            Console.WriteLine($"Error reading VDF file: {ex.Message}");
            return new List<string>();
        }
    }

    /// <summary>
    /// Parses a Steam appmanifest_&lt;appid&gt;.acf file's content and extracts the
    /// "appid" and "installdir" keys. These are flat top-level keys (no nesting to
    /// worry about), so a simple regex per key is enough.
    /// </summary>
    /// <returns>The (AppId, InstallDir) pair, with either value null if not found.</returns>
    public static (string? AppId, string? InstallDir) ParseAppManifest(string acfContent)
    {
        if (string.IsNullOrWhiteSpace(acfContent))
            return (null, null);

        var appIdMatch = Regex.Match(acfContent, @"""appid""\s*""([^""]+)""", RegexOptions.IgnoreCase);
        var installDirMatch = Regex.Match(acfContent, @"""installdir""\s*""([^""]+)""", RegexOptions.IgnoreCase);

        var appId = appIdMatch.Success ? appIdMatch.Groups[1].Value : null;
        var installDir = installDirMatch.Success ? installDirMatch.Groups[1].Value : null;

        return (appId, installDir);
    }
}
