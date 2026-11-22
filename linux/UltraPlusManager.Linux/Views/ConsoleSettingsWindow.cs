using System;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;
using UltraPlusModManager.Services;

namespace UltraPlusManager.Linux.Views;

public sealed class ConsoleSettingsWindow : Window
{
    public ConsoleSettingsWindow(string gameKey, string displayName, string ue4ssPath, string dataDirectory)
    {
        var service = new ConsoleConfigurationService(dataDirectory);
        var installed = ConsoleConfigurationService.ReadInstalled(ue4ssPath);
        var saved = service.GetSaved(gameKey);
        Title = $"Console Settings — {displayName}";
        Width = 560;
        MaxHeight = 800;
        SizeToContent = SizeToContent.Height;
        CanResize = false;
        WindowStartupLocation = WindowStartupLocation.CenterOwner;

        var enabled = new CheckBox { Content = "Enable in-game console", IsChecked = installed.Enabled };
        var keys = new Controls.ConsoleKeySelector(installed.Keys);
        var error = new TextBlock { TextWrapping = TextWrapping.Wrap, IsVisible = false };
        var panel = new StackPanel { Margin = new Thickness(20), Spacing = 14 };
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
        var buttons = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8 };
        var apply = new Button { Content = "Apply" };
        var forget = new Button { Content = "Stop preserving", IsVisible = saved != null };
        var cancel = new Button { Content = "Cancel" };
        apply.Click += (_, _) => Save(() =>
            service.SaveAndApply(gameKey, ue4ssPath,
                ConsoleConfigurationService.CreatePreferences(installed, saved, enabled.IsChecked == true, keys.GetKeyNames())));
        forget.Click += (_, _) => Save(() => service.StopManaging(gameKey));
        cancel.Click += (_, _) => Close(false);
        buttons.Children.Add(apply);
        buttons.Children.Add(forget);
        buttons.Children.Add(cancel);
        panel.Children.Add(buttons);
        Content = new ScrollViewer { Content = panel };

        void Save(Action action)
        {
            try { action(); Close(true); }
            catch (Exception exception)
            {
                error.Text = exception.Message;
                error.IsVisible = true;
            }
        }
    }
}