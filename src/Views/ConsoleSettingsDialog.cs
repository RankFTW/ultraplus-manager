using System;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using UltraPlusModManager.Services;

namespace UltraPlusModManager.Views;

public sealed class ConsoleSettingsDialog : ContentDialog
{
    public ConsoleSettingsDialog(string gameKey, string displayName, string ue4ssPath)
    {
        var service = new ConsoleConfigurationService(PathService.GetDataPath());
        var installed = ConsoleConfigurationService.ReadInstalled(ue4ssPath);
        var saved = service.GetSaved(gameKey);

        Title = $"Console Settings — {displayName}";
        PrimaryButtonText = "Apply";
        SecondaryButtonText = saved == null ? "" : "Stop preserving";
        CloseButtonText = "Cancel";
        DefaultButton = ContentDialogButton.Primary;

        var enabled = new ToggleSwitch { Header = "Enable in-game console", IsOn = installed.Enabled };
        var keys = new Controls.ConsoleKeySelector(installed.Keys);
        var error = new TextBlock { TextWrapping = TextWrapping.Wrap, Visibility = Visibility.Collapsed };
        var panel = new StackPanel { Spacing = 14, MaxWidth = 500 };
        panel.Children.Add(new TextBlock
        {
            Text = "Changes take effect on the next game launch. Apply saves preferences for this game in UPM and restores them after mod updates. Cancelling leaves everything unchanged.",
            TextWrapping = TextWrapping.Wrap
        });
        panel.Children.Add(enabled);
        panel.Children.Add(keys);
        panel.Children.Add(new TextBlock
        {
            Text = installed.Keys == null
                ? "This script's key format is not supported. You can still enable or disable the console."
                : "Your current keys are selected above. Choose a key from each list; any selected key will open the console. Add up to 8 keys. F10 or Insert are easy choices. F12 is reserved for a default mod keybind. Keys used for gameplay will also open the console, so avoid conflicts. Ctrl/Alt/Shift combinations are not supported.",
            TextWrapping = TextWrapping.Wrap
        });
        panel.Children.Add(new TextBlock
        {
            Text = "Disabling stops ConsoleEnablerMod; it cannot disable a console provided by the game itself or another mod." +
                (saved == null ? "" : " Stop preserving removes UPM's saved override without changing current game files. The next mod install/update will use its shipped console defaults."),
            TextWrapping = TextWrapping.Wrap
        });
        panel.Children.Add(error);
        Content = new ScrollViewer { Content = panel, VerticalScrollBarVisibility = ScrollBarVisibility.Auto };

        PrimaryButtonClick += (_, args) =>
        {
            try
            {
                var preferences = ConsoleConfigurationService.CreatePreferences(installed, saved, enabled.IsOn, keys.GetKeyNames());
                service.SaveAndApply(gameKey, ue4ssPath, preferences);
            }
            catch (Exception exception)
            {
                args.Cancel = true;
                error.Text = exception.Message;
                error.Visibility = Visibility.Visible;
            }
        };
        SecondaryButtonClick += (_, args) =>
        {
            try { service.StopManaging(gameKey); }
            catch (Exception exception)
            {
                args.Cancel = true;
                error.Text = exception.Message;
                error.Visibility = Visibility.Visible;
            }
        };
    }
}