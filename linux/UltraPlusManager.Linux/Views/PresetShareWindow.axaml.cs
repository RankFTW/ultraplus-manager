using System.Threading.Tasks;
using Avalonia.Controls;
using Avalonia.Input.Platform;

namespace UltraPlusManager.Linux.Views;

/// <summary>
/// Small modal dialog used both to display a generated preset share code
/// (with a copy-to-clipboard button) and to prompt for a code to import.
/// </summary>
public partial class PresetShareWindow : Window
{
    private bool _isImportMode;

    public PresetShareWindow()
    {
        InitializeComponent();
    }

    /// <summary>
    /// Shows the generated share code to the user. Closes when dismissed.
    /// </summary>
    public static async Task ShowShareCodeAsync(Window owner, string code)
    {
        var dialog = new PresetShareWindow();
        dialog.TitleText.Text = "Preset Shared";
        dialog.MessageText.Text = "Share this code with anyone who wants to import your settings:";
        dialog.CodeBox.Text = code;
        dialog.CodeBox.IsReadOnly = true;
        dialog.PrimaryButton.Content = "Copy to Clipboard";
        dialog.SecondaryButton.Content = "Close";

        dialog.PrimaryButton.Click += async (_, _) =>
        {
            var clipboard = owner.Clipboard;
            if (clipboard != null)
                await clipboard.SetTextAsync(code);
        };

        await dialog.ShowDialog(owner);
    }

    /// <summary>
    /// Prompts the user for a share code. Returns null if cancelled.
    /// </summary>
    public static async Task<string?> ShowImportPromptAsync(Window owner)
    {
        var dialog = new PresetShareWindow { _isImportMode = true };
        dialog.TitleText.Text = "Import Preset";
        dialog.MessageText.Text = "Enter the share code you received:";
        dialog.CodeBox.IsReadOnly = false;
        dialog.PrimaryButton.Content = "Import";
        dialog.SecondaryButton.Content = "Cancel";

        var result = await dialog.ShowDialog<string?>(owner);
        return result;
    }

    private void OnPrimaryClick(object? sender, Avalonia.Interactivity.RoutedEventArgs e)
    {
        Close(_isImportMode ? CodeBox.Text : null);
    }

    private void OnSecondaryClick(object? sender, Avalonia.Interactivity.RoutedEventArgs e)
    {
        Close(null);
    }
}
