#nullable enable
using System;
using System.Collections.Generic;
using System.Linq;

namespace UltraPlusModManager.Models;

public sealed record ConsoleKeyOption(string KeyName, string DisplayName)
{
    public override string ToString() => DisplayName;
}

/// <summary>Shared key choices and editing rules for both console settings dialogs.</summary>
public sealed class ConsoleKeySelection
{
    public const int MaximumBindings = 8;
    private static readonly IReadOnlyList<ConsoleKeyOption> StandardChoices = CreateStandardChoices();
    private readonly List<ConsoleKeyOption> _selected = new();

    public IReadOnlyList<ConsoleKeyOption> Choices { get; }
    public IReadOnlyList<ConsoleKeyOption> Selected => _selected.AsReadOnly();
    public bool IsSupported { get; }
    public bool CanAdd => IsSupported && _selected.Count < MaximumBindings;
    public bool CanRemove => IsSupported && _selected.Count > 1;

    public ConsoleKeySelection(string[]? installedKeys)
    {
        IsSupported = installedKeys != null;
        var choices = StandardChoices.ToList();
        foreach (var key in installedKeys ?? Array.Empty<string>())
        {
            var option = choices.FirstOrDefault(choice => choice.KeyName.Equals(key, StringComparison.OrdinalIgnoreCase));
            if (option == null)
            {
                // Preserve unfamiliar bindings instead of silently replacing a user's key.
                option = new ConsoleKeyOption(key, IsReserved(key)
                    ? "F12 — reserved for mod keybind; choose another key"
                    : $"Existing binding ({key})");
                choices.Add(option);
            }
            _selected.Add(option);
        }
        Choices = choices.AsReadOnly();
        if (IsSupported && _selected.Count == 0) Add();
    }

    public void Add()
    {
        if (!CanAdd) return;
        _selected.Add(Choices.First(choice => !_selected.Contains(choice)));
    }

    public void Remove(int index)
    {
        if (CanRemove) _selected.RemoveAt(index);
    }

    public void Select(int index, ConsoleKeyOption option)
    {
        if (!Choices.Contains(option)) throw new ArgumentException("Select a key from the list.");
        _selected[index] = option;
    }

    public string GetKeyNames()
    {
        if (_selected.Any(option => IsReserved(option.KeyName)))
            throw new ArgumentException("F12 is reserved for a default mod keybind. Choose another console key, such as F10 or Insert.");
        if (_selected.Select(option => option.KeyName).Distinct(StringComparer.OrdinalIgnoreCase).Count() != _selected.Count)
            throw new ArgumentException("Each console binding must use a different key. Remove the duplicate or choose another key.");
        return string.Join(", ", _selected.Select(option => option.KeyName));
    }

    private static bool IsReserved(string key) => key.Equals("F12", StringComparison.OrdinalIgnoreCase);

    private static IReadOnlyList<ConsoleKeyOption> CreateStandardChoices()
    {
        var choices = new List<ConsoleKeyOption>
        {
            new("Tilde", "Backtick / tilde (` / ~)"),
            new("F10", "F10"),
            new("Insert", "Insert")
        };
        for (var number = 1; number <= 12; number++)
        {
            if (number != 10 && number != 12) choices.Add(new($"F{number}", $"F{number}"));
        }
        choices.AddRange(new[]
        {
            new ConsoleKeyOption("Home", "Home"),
            new ConsoleKeyOption("End", "End"),
            new ConsoleKeyOption("PageUp", "Page Up"),
            new ConsoleKeyOption("PageDown", "Page Down"),
            new ConsoleKeyOption("Delete", "Delete"),
            new ConsoleKeyOption("Pause", "Pause / Break"),
            new ConsoleKeyOption("ScrollLock", "Scroll Lock"),
            new ConsoleKeyOption("BackSpace", "Backspace"),
            new ConsoleKeyOption("Tab", "Tab"),
            new ConsoleKeyOption("Enter", "Enter / Return"),
            new ConsoleKeyOption("CapsLock", "Caps Lock"),
            new ConsoleKeyOption("Escape", "Escape (Esc)"),
            new ConsoleKeyOption("SpaceBar", "Space bar"),
            new ConsoleKeyOption("Up", "Up arrow (↑)"),
            new ConsoleKeyOption("Down", "Down arrow (↓)"),
            new ConsoleKeyOption("Left", "Left arrow (←)"),
            new ConsoleKeyOption("Right", "Right arrow (→)")
        });
        for (var letter = 'A'; letter <= 'Z'; letter++)
            choices.Add(new(letter.ToString(), letter.ToString()));
        var digits = new[] { "Zero", "One", "Two", "Three", "Four", "Five", "Six", "Seven", "Eight", "Nine" };
        for (var number = 0; number < digits.Length; number++)
            choices.Add(new(digits[number], $"{number} (number row)"));
        for (var number = 0; number < digits.Length; number++)
            choices.Add(new("NumPad" + digits[number], $"Numpad {number}"));
        choices.AddRange(new[]
        {
            new ConsoleKeyOption("Hyphen", "Minus / hyphen (-)"),
            new ConsoleKeyOption("Equals", "Equals (=)"),
            new ConsoleKeyOption("LeftBracket", "Left bracket ([)"),
            new ConsoleKeyOption("RightBracket", "Right bracket (])"),
            new ConsoleKeyOption("Backslash", "Backslash (\\)"),
            new ConsoleKeyOption("Semicolon", "Semicolon (;)"),
            new ConsoleKeyOption("Apostrophe", "Apostrophe (')"),
            new ConsoleKeyOption("Comma", "Comma (,)"),
            new ConsoleKeyOption("Period", "Period / full stop (.)"),
            new ConsoleKeyOption("Slash", "Slash (/)"),
            new ConsoleKeyOption("Add", "Numpad +"),
            new ConsoleKeyOption("Subtract", "Numpad −"),
            new ConsoleKeyOption("Multiply", "Numpad ×"),
            new ConsoleKeyOption("Divide", "Numpad ÷"),
            new ConsoleKeyOption("Decimal", "Numpad decimal point")
        });
        return choices.AsReadOnly();
    }
}