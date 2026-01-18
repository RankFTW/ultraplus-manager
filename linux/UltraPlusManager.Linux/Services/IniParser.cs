using System;
using System.Collections.Generic;
using System.IO;
using System.Text.RegularExpressions;

namespace UltraPlusManager.Linux.Services;

/// <summary>
/// Parser for INI-format configuration files.
/// </summary>
public static class IniParser
{
    private static readonly Regex KeyValueRegex = new(@"^(\w+)=(.*)$", RegexOptions.Compiled);

    /// <summary>
    /// Parses INI content into key-value pairs.
    /// </summary>
    /// <param name="content">INI file content</param>
    /// <returns>Dictionary of key-value pairs</returns>
    public static Dictionary<string, string> Parse(string content)
    {
        var values = new Dictionary<string, string>();
        
        if (string.IsNullOrWhiteSpace(content))
            return values;

        var lines = content.Split(new[] { '\r', '\n' }, StringSplitOptions.RemoveEmptyEntries);
        
        foreach (var line in lines)
        {
            var trimmed = line.Trim();
            
            // Skip comments and empty lines
            if (string.IsNullOrEmpty(trimmed) || trimmed.StartsWith(";"))
                continue;

            var match = KeyValueRegex.Match(trimmed);
            if (match.Success)
            {
                var key = match.Groups[1].Value;
                var value = match.Groups[2].Value;
                values[key] = value;
            }
        }

        return values;
    }

    /// <summary>
    /// Parses INI file from disk.
    /// </summary>
    /// <param name="filePath">Path to INI file</param>
    /// <returns>Dictionary of key-value pairs</returns>
    public static Dictionary<string, string> ParseFile(string filePath)
    {
        if (!File.Exists(filePath))
            return new Dictionary<string, string>();

        try
        {
            var content = File.ReadAllText(filePath);
            return Parse(content);
        }
        catch (IOException ex)
        {
            Console.WriteLine($"Error reading INI file: {ex.Message}");
            return new Dictionary<string, string>();
        }
    }

    /// <summary>
    /// Writes key-value pairs to INI format string.
    /// </summary>
    /// <param name="values">Key-value pairs to write</param>
    /// <returns>INI format string</returns>
    public static string Write(Dictionary<string, string> values)
    {
        var lines = new List<string>();
        
        foreach (var kvp in values)
        {
            lines.Add($"{kvp.Key}={kvp.Value}");
        }

        return string.Join(Environment.NewLine, lines);
    }

    /// <summary>
    /// Updates an existing INI file with new values, preserving comments and order.
    /// </summary>
    /// <param name="existingContent">Existing INI content</param>
    /// <param name="updates">Values to update</param>
    /// <returns>Updated INI content</returns>
    public static string UpdateContent(string existingContent, Dictionary<string, string> updates)
    {
        if (string.IsNullOrWhiteSpace(existingContent))
            return Write(updates);

        var lines = existingContent.Split(new[] { '\r', '\n' }, StringSplitOptions.None);
        var result = new List<string>();
        var updatedKeys = new HashSet<string>();

        foreach (var line in lines)
        {
            var trimmed = line.Trim();
            
            // Preserve comments and empty lines
            if (string.IsNullOrEmpty(trimmed) || trimmed.StartsWith(";"))
            {
                result.Add(line);
                continue;
            }

            var match = KeyValueRegex.Match(trimmed);
            if (match.Success)
            {
                var key = match.Groups[1].Value;
                if (updates.TryGetValue(key, out var newValue))
                {
                    result.Add($"{key}={newValue}");
                    updatedKeys.Add(key);
                }
                else
                {
                    result.Add(line);
                }
            }
            else
            {
                result.Add(line);
            }
        }

        // Add any new keys that weren't in the original file
        foreach (var kvp in updates)
        {
            if (!updatedKeys.Contains(kvp.Key))
            {
                result.Add($"{kvp.Key}={kvp.Value}");
            }
        }

        return string.Join(Environment.NewLine, result);
    }
}
