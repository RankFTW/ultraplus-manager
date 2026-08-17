using Avalonia;
using Avalonia.Controls;
using UltraPlusManager.Linux.ViewModels;

namespace UltraPlusManager.Linux.Views;

/// <summary>
/// A small always-on-top panel showing the selected game's settings and presets, so they can
/// be tweaked without alt-tabbing out of the game. Ported from the Windows app's OverlayWindow;
/// toggled via <see cref="OverlayHotkeyService"/> instead of a win32 RegisterHotKey global hook,
/// since Wayland compositors don't expose global hotkeys to apps at all - see that class for
/// how toggling actually reaches a running instance from a fresh process invocation.
/// </summary>
public partial class OverlayWindow : Window
{
    private static OverlayWindow? _instance;

    public OverlayWindow()
    {
        InitializeComponent();
    }

    /// <summary>Shows the overlay if hidden/not created yet, or hides it if currently shown.</summary>
    public static void ToggleFor(MainWindowViewModel viewModel)
    {
        if (_instance == null)
        {
            _instance = new OverlayWindow { DataContext = viewModel };
            _instance.Closed += (_, _) => _instance = null;
            PositionTopRight(_instance);
            _instance.Show();
            return;
        }

        if (_instance.IsVisible)
            _instance.Hide();
        else
        {
            PositionTopRight(_instance);
            _instance.Show();
            _instance.Activate();
        }
    }

    public static void CloseInstance()
    {
        _instance?.Close();
        _instance = null;
    }

    private static void PositionTopRight(Window window)
    {
        var screen = window.Screens?.Primary;
        if (screen == null) return;

        var area = screen.WorkingArea;
        var x = area.X + area.Width - (int)window.Width - 24;
        var y = area.Y + (int)(area.Height * 0.1);
        window.Position = new PixelPoint(x, y);
    }
}
