#nullable enable
using System;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;

namespace UltraPlusModManager.Services;

/// <summary>Edits configuration only, never replaces the shipped console implementation.</summary>
public static class ConsoleModEditor
{
    private static readonly Regex ModEntry = new(
        @"^(?<prefix>[ \t]*ConsoleEnablerMod[ \t]*:[ \t]*)(?<enabled>[01])(?<suffix>[ \t]*(?:(?:;|#|--|//)[^\r\n]*)?)\r?$",
        RegexOptions.Multiline | RegexOptions.CultureInvariant);
    private static readonly Regex KeyTable = new(
        @"^[ \t]*local[ \t]+KeysToAdd[ \t]*=[ \t]*\{(?<keys>[^{}]*)\}",
        RegexOptions.Multiline | RegexOptions.CultureInvariant);
    private static readonly Regex KeyEntry = new(
        "UEHelpers\\.FindFName\\(\\s*[\"'](?<key>[A-Za-z][A-Za-z0-9_]{0,63})[\"']\\s*\\)",
        RegexOptions.CultureInvariant);
    private static readonly Regex ConsoleArray = new(
        @"^(?<line>(?<indent>[ \t]*)local[ \t]+ConsoleKeys[ \t]*=[ \t]*InputSettings\.ConsoleKeys[ \t]*(?:--[^\r\n]*)?)(?<newline>\r?\n)(?:[ \t]*ConsoleKeys:Empty\(\)[ \t]*-- UPM: replace console keys\r?\n)?",
        RegexOptions.Multiline | RegexOptions.CultureInvariant);

    public static string[] ParseKeys(string text) => ValidateKeys(
        text.Split(',', StringSplitOptions.None).Select(key => key.Trim()).ToArray());

    public static string[] ValidateKeys(string[] keys)
    {
        if (keys.Length is < 1 or > 8 || keys.Any(key => key == null ||
            !Regex.IsMatch(key, @"\A[A-Za-z][A-Za-z0-9_]{0,63}\z") ||
            key.Equals("None", StringComparison.OrdinalIgnoreCase) ||
            key.Equals("AnyKey", StringComparison.OrdinalIgnoreCase)))
        {
            throw new ArgumentException("Enter 1–8 comma-separated Unreal key names, for example Tilde, F10. Use letters, digits or underscores, starting with a letter. None and AnyKey are not console bindings.");
        }
        return keys.Distinct(StringComparer.OrdinalIgnoreCase).ToArray();
    }

    public static bool ReadEnabled(string modsText, bool hasEnabledFile)
    {
        var entries = ModEntry.Matches(modsText);
        if (entries.Count == 0) return hasEnabledFile;
        var states = entries.Select(entry => entry.Groups["enabled"].Value).Distinct().ToArray();
        if (states.Length != 1)
            throw new InvalidDataException("mods.txt contains conflicting ConsoleEnablerMod entries. Resolve them before configuring the console.");
        return states[0] == "1" || hasEnabledFile;
    }

    public static string SetEnabled(string modsText, bool enabled)
    {
        var value = enabled ? "1" : "0";
        if (ModEntry.IsMatch(modsText))
            return ModEntry.Replace(modsText, match => match.Value.Remove(
                match.Groups["enabled"].Index - match.Index, 1).Insert(
                match.Groups["enabled"].Index - match.Index, value));

        // Do not append a second entry if the existing entry uses an unknown format.
        if (Regex.IsMatch(modsText, @"^[ \t]*ConsoleEnablerMod\b", RegexOptions.Multiline))
            throw new InvalidDataException("The ConsoleEnablerMod entry in mods.txt has an unsupported format.");
        var newline = modsText.Contains("\r\n") ? "\r\n" : "\n";
        return modsText + (modsText.Length > 0 && !modsText.EndsWith("\n") ? newline : "") +
            $"ConsoleEnablerMod : {value}{newline}";
    }

    public static string[]? ReadKeys(string script)
    {
        var tables = KeyTable.Matches(script);
        if (tables.Count != 1) return null;
        var body = Regex.Replace(tables[0].Groups["keys"].Value, @"--[^\r\n]*", "");
        var keys = KeyEntry.Matches(body).Select(match => match.Groups["key"].Value).ToArray();
        if (keys.Length == 0 || !Regex.IsMatch(KeyEntry.Replace(body, ""), @"\A[\s,]*\z"))
            return null;
        return keys;
    }

    public static string SetKeys(string script, string[] keys)
    {
        keys = ValidateKeys(keys);
        if (ReadKeys(script) == null || ConsoleArray.Matches(script).Count != 1)
            throw new InvalidDataException("This ConsoleEnablerMod script format is not supported for key changes. Its files were not modified; enable/disable is still available.");

        var newline = script.Contains("\r\n") ? "\r\n" : "\n";
        var table = "local KeysToAdd = {" + newline +
            string.Join("," + newline, keys.Select(key => $"    UEHelpers.FindFName(\"{key}\")")) + newline + "}";
        var updated = KeyTable.Replace(script, _ => table, 1);
        // UE4SS TArray.Empty is required: the shipped loop only adds keys, so changing
        // KeysToAdd alone would leave the game's original console bindings active.
        return ConsoleArray.Replace(updated, match => match.Groups["line"].Value +
            match.Groups["newline"].Value + match.Groups["indent"].Value +
            "ConsoleKeys:Empty() -- UPM: replace console keys" + match.Groups["newline"].Value, 1);
    }
}