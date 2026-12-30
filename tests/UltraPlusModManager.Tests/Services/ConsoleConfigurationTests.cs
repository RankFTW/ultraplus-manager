using System.Text;
using UltraPlusModManager.Models;
using UltraPlusModManager.Services;
using Xunit;

namespace UltraPlusModManager.Tests.Services;

public sealed class ConsoleConfigurationTests : IDisposable
{
    // Matches the shipped ConsoleEnablerMod configuration and remapping structure.
    private const string Script = """
        local UEHelpers = require("UEHelpers")
        local IsDynamicViewport = false
        local KeysToAdd = {
            UEHelpers.FindFName("Tilde")
        }
        local function RemapConsoleKeys()
            local InputSettings = StaticFindObject("/Script/Engine.Default__InputSettings")
            if not InputSettings:IsValid() then return end
            local ConsoleKeys = InputSettings.ConsoleKeys
            for _, KeyName in ipairs(KeysToAdd) do
                if KeyName ~= NAME_None then
                    local KeyIsAlreadySet = false
                    for i = 1, #ConsoleKeys do
                        if ConsoleKeys[i].KeyName == KeyName then
                            KeyIsAlreadySet = true
                            break
                        end
                    end
                    if not KeyIsAlreadySet then
                        ConsoleKeys[#ConsoleKeys + 1].KeyName = KeyName
                    end
                end
            end
        end
        -- shipped hook implementation v1
        """;
    private const string Mods = "; console documentation\r\nOtherMod : 1\r\nConsoleEnablerMod : 1 ; keep comment\r\nUltraPlusExtensions : 1\r\n";
    private readonly string _root = Path.Combine(Path.GetTempPath(), "upm-console-" + Guid.NewGuid().ToString("N"));
    private string DataPath => Path.Combine(_root, "data");
    private string UE4SSPath => Path.Combine(_root, "game", "ue4ss");
    private string ScriptPath => Path.Combine(UE4SSPath, "Mods", "ConsoleEnablerMod", "scripts", "main.lua");
    private string ModsPath => Path.Combine(UE4SSPath, "Mods", "mods.txt");
    private string EnabledPath => Path.Combine(UE4SSPath, "Mods", "ConsoleEnablerMod", "enabled.txt");
    private ConsoleConfigurationService Service => new(DataPath);

    public ConsoleConfigurationTests()
    {
        Directory.CreateDirectory(Path.GetDirectoryName(ScriptPath)!);
        File.WriteAllText(ScriptPath, Script);
        File.WriteAllText(ModsPath, Mods);
    }

    [Fact]
    public void UnmanagedGameAndOpeningDialog_DoNotWriteAnything()
    {
        var scriptBytes = File.ReadAllBytes(ScriptPath);
        var modsBytes = File.ReadAllBytes(ModsPath);
        var installed = ConsoleConfigurationService.ReadInstalled(UE4SSPath);
        Assert.True(installed.Enabled);
        Assert.Equal(new[] { "Tilde" }, installed.Keys);
        Assert.Null(Service.GetSaved("Stalker2"));
        Assert.False(Service.Reapply("Stalker2", UE4SSPath));
        Assert.False(Service.Reapply("OtherGame", null));
        Assert.Equal(scriptBytes, File.ReadAllBytes(ScriptPath));
        Assert.Equal(modsBytes, File.ReadAllBytes(ModsPath));
        Assert.False(Directory.Exists(DataPath));
    }

    [Fact]
    public void CustomKeysAndDisable_SurviveRestartAndNewShippedScript()
    {
        Service.SaveAndApply("Stalker2", UE4SSPath, new ConsolePreferences { Enabled = false, Keys = new[] { "F10", "Insert" } });
        Assert.False(ConsoleConfigurationService.ReadInstalled(UE4SSPath).Enabled);
        Assert.Equal(new[] { "F10", "Insert" }, ConsoleConfigurationService.ReadInstalled(UE4SSPath).Keys);

        File.WriteAllText(ScriptPath, Script.Replace("implementation v1", "implementation v2"));
        File.WriteAllText(ModsPath, Mods + "NewShippedMod : 1\r\n");
        Assert.True(Service.Reapply("STALKER2", UE4SSPath));
        Assert.False(ConsoleConfigurationService.ReadInstalled(UE4SSPath).Enabled);
        Assert.Equal(new[] { "F10", "Insert" }, ConsoleConfigurationService.ReadInstalled(UE4SSPath).Keys);
        Assert.Contains("implementation v2", File.ReadAllText(ScriptPath));
        Assert.Contains("NewShippedMod : 1", File.ReadAllText(ModsPath));
        Assert.Contains("ConsoleEnablerMod : 0 ; keep comment", File.ReadAllText(ModsPath));
        Assert.Null(Service.GetSaved("DifferentGame"));
    }

    [Fact]
    public void ToggleOnly_LeavesCurrentAndFutureShippedKeysUnmodified()
    {
        var installed = ConsoleConfigurationService.ReadInstalled(UE4SSPath);
        var preferences = ConsoleConfigurationService.CreatePreferences(installed, null, false, "Tilde");
        Assert.Null(preferences.Keys);
        Service.SaveAndApply("Stalker2", UE4SSPath, preferences);
        Assert.Equal(Script, File.ReadAllText(ScriptPath));
        var updatedScript = Script.Replace("Tilde", "F12");
        File.WriteAllText(ScriptPath, updatedScript);
        File.WriteAllText(ModsPath, Mods);
        Service.Reapply("Stalker2", UE4SSPath);
        Assert.Equal(updatedScript, File.ReadAllText(ScriptPath));
        Assert.False(ConsoleConfigurationService.ReadInstalled(UE4SSPath).Enabled);
    }

    [Fact]
    public void StopPreserving_LeavesCurrentFilesAndNextUpdateUnmanaged()
    {
        Service.SaveAndApply("Stalker2", UE4SSPath, new ConsolePreferences { Enabled = false });
        var before = File.ReadAllBytes(ModsPath);
        Service.StopManaging("Stalker2");
        Assert.Null(Service.GetSaved("Stalker2"));
        Assert.Equal(before, File.ReadAllBytes(ModsPath));
        File.WriteAllText(ModsPath, Mods);
        Assert.False(Service.Reapply("Stalker2", UE4SSPath));
        Assert.Equal(Mods, File.ReadAllText(ModsPath));
    }

    [Fact]
    public void CustomKeys_ClearExistingGameBindingsAndAreIdempotent()
    {
        var updated = ConsoleModEditor.SetKeys(Script, new[] { "F10", "Insert" });
        Assert.Contains("local ConsoleKeys = InputSettings.ConsoleKeys\n    ConsoleKeys:Empty()", updated.Replace("\r\n", "\n"));
        Assert.Equal(updated, ConsoleModEditor.SetKeys(updated, new[] { "F10", "Insert" }));
        var preferences = ConsoleConfigurationService.CreatePreferences(
            new ConsolePreferences { Enabled = true, Keys = new[] { "F10", "Insert" } },
            new ConsolePreferences { Enabled = true, Keys = new[] { "F10", "Insert" } }, false, "F10, Insert");
        Assert.Equal(new[] { "F10", "Insert" }, preferences.Keys);
    }

    [Theory]
    [InlineData("")]
    [InlineData("F10,")]
    [InlineData("Ctrl+F10")]
    [InlineData("None")]
    [InlineData("AnyKey")]
    [InlineData("F10\"); os.execute('bad')")]
    [InlineData("F1,F2,F3,F4,F5,F6,F7,F8,F9")]
    public void InvalidKeys_AreRejected(string text) => Assert.Throws<ArgumentException>(() => ConsoleModEditor.ParseKeys(text));

    [Fact]
    public void ParseKeys_TrimsAndDeduplicates() =>
        Assert.Equal(new[] { "F10", "Tilde" }, ConsoleModEditor.ParseKeys(" F10, f10, Tilde "));

    [Fact]
    public void ModsEditing_IsTargetedAndUpdatesAllDuplicateEntries()
    {
        const string input = "; ConsoleEnablerMod : 1\nConsoleEnablerModExtra : 1\n ConsoleEnablerMod\t: 1\nConsoleEnablerMod:1";
        Assert.Equal("; ConsoleEnablerMod : 1\nConsoleEnablerModExtra : 1\n ConsoleEnablerMod\t: 0\nConsoleEnablerMod:0",
            ConsoleModEditor.SetEnabled(input, false));
        Assert.Equal("Other : 1\nConsoleEnablerMod : 0\n", ConsoleModEditor.SetEnabled("Other : 1", false));
        Assert.Throws<InvalidDataException>(() => ConsoleModEditor.SetEnabled("ConsoleEnablerMod : invalid", true));
    }

    [Fact]
    public void UnsupportedScript_RejectsKeyChangesWithoutPartialWritesButAllowsDisabling()
    {
        const string unknownScript = "-- a future implementation\nCreateConsoleDifferently()";
        File.WriteAllText(ScriptPath, unknownScript);
        Assert.Throws<InvalidDataException>(() => Service.SaveAndApply("Stalker2", UE4SSPath,
            new ConsolePreferences { Enabled = false, Keys = new[] { "F10" } }));
        Assert.Equal(unknownScript, File.ReadAllText(ScriptPath));
        Assert.Equal(Mods, File.ReadAllText(ModsPath));
        Assert.Null(Service.GetSaved("Stalker2"));
        Service.SaveAndApply("Stalker2", UE4SSPath, new ConsolePreferences { Enabled = false });
        Assert.Equal(unknownScript, File.ReadAllText(ScriptPath));
        Assert.False(ConsoleConfigurationService.ReadInstalled(UE4SSPath).Enabled);
    }

    [Fact]
    public void FailedPreferenceWrite_RollsBackBothGameFilesAndEnabledSentinel()
    {
        Directory.CreateDirectory(DataPath);
        File.WriteAllText(Path.Combine(DataPath, "console_preferences"), "blocks directory creation");
        File.WriteAllText(EnabledPath, "sentinel contents");
        Assert.Throws<IOException>(() => Service.SaveAndApply("Stalker2", UE4SSPath,
            new ConsolePreferences { Enabled = false, Keys = new[] { "F10" } }));
        Assert.Equal(Script, File.ReadAllText(ScriptPath));
        Assert.Equal(Mods, File.ReadAllText(ModsPath));
        Assert.Equal("sentinel contents", File.ReadAllText(EnabledPath));
        Assert.Empty(Directory.GetFiles(_root, "*.tmp", SearchOption.AllDirectories));
    }

    [Fact]
    public void Disable_RemovesEnabledSentinel_AndEnableWorksAgain()
    {
        File.WriteAllText(EnabledPath, "");
        Service.SaveAndApply("Stalker2", UE4SSPath, new ConsolePreferences { Enabled = false });
        Assert.False(File.Exists(EnabledPath));
        Assert.False(ConsoleConfigurationService.ReadInstalled(UE4SSPath).Enabled);
        Service.SaveAndApply("Stalker2", UE4SSPath, new ConsolePreferences { Enabled = true });
        Assert.True(ConsoleConfigurationService.ReadInstalled(UE4SSPath).Enabled);
    }

    [Fact]
    public void BomAndCrLf_ArePreserved()
    {
        var script = Script.Replace("\r\n", "\n").Replace("\n", "\r\n");
        File.WriteAllText(ScriptPath, script, new UTF8Encoding(true));
        File.WriteAllText(ModsPath, Mods, new UTF8Encoding(true));
        Service.SaveAndApply("Stalker2", UE4SSPath, new ConsolePreferences { Enabled = false, Keys = new[] { "F10" } });
        foreach (var path in new[] { ScriptPath, ModsPath })
        {
            Assert.Equal(new byte[] { 0xEF, 0xBB, 0xBF }, File.ReadAllBytes(path).Take(3));
            Assert.DoesNotContain("\n", File.ReadAllText(path).Replace("\r\n", ""));
        }
    }

    [Theory]
    [InlineData("not json")]
    [InlineData("{}")]
    [InlineData("null")]
    [InlineData("{\"Enabled\":true,\"Keys\":[\"bad key\"]}")]
    public void InvalidSavedPreferences_AreNotSilentlyAppliedOrOverwritten(string invalidJson)
    {
        Service.SaveAndApply("Stalker2", UE4SSPath, new ConsolePreferences { Enabled = true });
        var preferencesPath = Directory.GetFiles(Path.Combine(DataPath, "console_preferences"), "*.json").Single();
        File.WriteAllText(preferencesPath, invalidJson);
        Assert.Throws<InvalidDataException>(() => Service.Reapply("Stalker2", UE4SSPath));
        Assert.Equal(Mods, File.ReadAllText(ModsPath));
        Assert.Equal(invalidJson, File.ReadAllText(preferencesPath));
        Assert.False(Service.Reapply("UnrelatedGame", null));
    }

    public void Dispose() => Directory.Delete(_root, true);
}