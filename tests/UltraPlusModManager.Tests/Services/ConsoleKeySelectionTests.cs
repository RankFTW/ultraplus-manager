using UltraPlusModManager.Models;
using UltraPlusModManager.Services;
using Xunit;

namespace UltraPlusModManager.Tests.Services;

public sealed class ConsoleKeySelectionTests
{
    [Fact]
    public void ReservedF12_IsNotOfferedOrAdded()
    {
        var selection = new ConsoleKeySelection(new[] { "Tilde" });
        Assert.DoesNotContain(selection.Choices, option => option.KeyName == "F12");
        while (selection.CanAdd) selection.Add();
        Assert.DoesNotContain(selection.Selected, option => option.KeyName == "F12");
    }

    [Theory]
    [InlineData("F12")]
    [InlineData("f12")]
    public void ExistingReservedF12_RequiresReplacementBeforeApply(string key)
    {
        var selection = new ConsoleKeySelection(new[] { key });
        Assert.Contains("reserved", selection.Selected[0].DisplayName);
        Assert.Contains("reserved", Assert.Throws<ArgumentException>(() => selection.GetKeyNames()).Message);
        selection.Select(0, selection.Choices.Single(option => option.KeyName == "F10"));
        Assert.Equal("F10", selection.GetKeyNames());
    }

    [Fact]
    public void InstalledKeys_ArePreselectedInOrder_WithFriendlyNames()
    {
        var selection = new ConsoleKeySelection(new[] { "Tilde", "PageUp", "NumPadOne" });
        Assert.Equal(new[] { "Backtick / tilde (` / ~)", "Page Up", "Numpad 1" },
            selection.Selected.Select(option => option.DisplayName));
        Assert.Equal("Tilde, PageUp, NumPadOne", selection.GetKeyNames());
    }

    [Fact]
    public void UnchangedPreselection_DoesNotOptIntoCustomKeys()
    {
        var installed = new ConsolePreferences { Enabled = true, Keys = new[] { "Tilde" } };
        var selection = new ConsoleKeySelection(installed.Keys);
        Assert.Null(ConsoleConfigurationService.CreatePreferences(installed, null, false, selection.GetKeyNames()).Keys);
        selection.Select(0, selection.Choices.Single(option => option.KeyName == "PageDown"));
        Assert.Equal(new[] { "PageDown" }, ConsoleConfigurationService.CreatePreferences(installed, null, true, selection.GetKeyNames()).Keys);
    }

    [Fact]
    public void UnfamiliarInstalledKey_IsPreservedAndSelectable()
    {
        var selection = new ConsoleKeySelection(new[] { "InternationalKey" });
        Assert.Equal("Existing binding (InternationalKey)", selection.Selected[0].DisplayName);
        Assert.Contains(selection.Selected[0], selection.Choices);
        Assert.Equal("InternationalKey", selection.GetKeyNames());
    }

    [Fact]
    public void AddAndRemove_KeepAtLeastOneAndAtMostEightDistinctBindings()
    {
        var selection = new ConsoleKeySelection(new[] { "Tilde" });
        selection.Remove(0);
        Assert.Single(selection.Selected);
        selection.Add();
        Assert.Equal("Tilde, F10", selection.GetKeyNames());
        for (var index = 0; index < 10; index++) selection.Add();
        Assert.Equal(8, selection.Selected.Count);
        Assert.False(selection.CanAdd);
        Assert.Equal(8, ConsoleModEditor.ParseKeys(selection.GetKeyNames()).Length);
        selection.Remove(0);
        Assert.Equal(7, selection.Selected.Count);
        Assert.True(selection.CanAdd);
    }

    [Fact]
    public void DuplicateKeys_ReportFriendlyValidation()
    {
        var selection = new ConsoleKeySelection(new[] { "Tilde", "F10" });
        selection.Select(1, selection.Selected[0]);
        Assert.Contains("different key", Assert.Throws<ArgumentException>(() => selection.GetKeyNames()).Message);
    }

    [Fact]
    public void UnsupportedScript_HasNoInventedBindings()
    {
        var selection = new ConsoleKeySelection(null);
        selection.Add();
        Assert.False(selection.IsSupported);
        Assert.False(selection.CanAdd);
        Assert.False(selection.CanRemove);
        Assert.Empty(selection.Selected);
        Assert.Equal("", selection.GetKeyNames());
    }

    [Fact]
    public void Choices_AreUniqueAndContainValidUnrealIdentifiers()
    {
        var selection = new ConsoleKeySelection(new[] { "Tilde" });
        Assert.Equal(selection.Choices.Count, selection.Choices.Select(option => option.KeyName).Distinct().Count());
        Assert.All(selection.Choices, option =>
        {
            Assert.False(string.IsNullOrWhiteSpace(option.DisplayName));
            Assert.Equal(new[] { option.KeyName }, ConsoleModEditor.ValidateKeys(new[] { option.KeyName }));
        });
    }
}