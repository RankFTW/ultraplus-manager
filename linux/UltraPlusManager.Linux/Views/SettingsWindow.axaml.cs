using System;
using Avalonia.Controls;
using Avalonia.Interactivity;

namespace UltraPlusManager.Linux.Views;

/// <summary>
/// App-level settings: user preferences, cache management, bulk UE4SS update, and version
/// info. Ported from the Windows app's SettingsPage as a modal window, following this app's
/// existing PresetShareWindow/ConfigurationWizardWindow pattern. Bound directly to the main
/// window's MainWindowViewModel (set as DataContext by the caller) rather than a dedicated
/// settings view model, since every value it edits already lives there.
/// </summary>
public partial class SettingsWindow : Window
{
    public SettingsWindow()
    {
        InitializeComponent();

        var exePath = Environment.ProcessPath ?? "UltraPlusManager.Linux";
        HyprlandBindTextBox.Text = $"bind = CTRL SHIFT, F11, exec, {exePath} --toggle-overlay";
    }

    private void OnCloseClick(object? sender, RoutedEventArgs e) => Close();

    private async void OnCopyHyprlandBindClick(object? sender, RoutedEventArgs e)
    {
        if (Clipboard != null)
            await Clipboard.SetTextAsync(HyprlandBindTextBox.Text);
    }
}
