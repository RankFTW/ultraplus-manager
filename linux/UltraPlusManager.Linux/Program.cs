using Avalonia;
using System;
using UltraPlusManager.Linux.Services;

namespace UltraPlusManager.Linux;

sealed class Program
{
    // Initialization code. Don't use any Avalonia, third-party APIs or any
    // SynchronizationContext-reliant code before AppMain is called: things aren't initialized
    // yet and stuff might break.
    [STAThread]
    public static void Main(string[] args)
    {
        // Invoked by a Hyprland keybind (bind = ..., exec, ultraplus-manager --toggle-overlay)
        // rather than by the user launching the app - see OverlayHotkeyService for why this
        // has to be a separate short-lived process instead of an in-app global hotkey.
        if (args.Length > 0 && args[0] == "--toggle-overlay")
        {
            OverlayHotkeyService.SendToggleRequest();
            return;
        }

        BuildAvaloniaApp().StartWithClassicDesktopLifetime(args);
    }

    // Avalonia configuration, don't remove; also used by visual designer.
    public static AppBuilder BuildAvaloniaApp()
        => AppBuilder.Configure<App>()
            .UsePlatformDetect()
            .WithInterFont()
            .LogToTrace();
}
