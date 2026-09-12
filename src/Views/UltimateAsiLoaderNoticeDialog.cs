using System;
using System.IO;
using System.Threading.Tasks;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using UltraPlusModManager.Models;

namespace UltraPlusModManager.Views
{
    /// <summary>
    /// Tells the user that an installed U+ add-on requires Ultimate ASI Loader and directs them to
    /// its official releases page.
    /// </summary>
    public static class UltimateAsiLoaderNoticeDialog
    {
        private static readonly Uri ReleasesUri = new(
            "https://github.com/ThirteenAG/Ultimate-ASI-Loader/releases");

        public static async Task ShowAsync(
            Game game,
            GameAddon addon,
            string binaryFolder,
            XamlRoot xamlRoot)
        {
            if (game == null || addon == null || xamlRoot == null) return;

            var dialog = new ContentDialog
            {
                Title = "Ultimate ASI Loader Required",
                Content = BuildContent(game, addon, binaryFolder),
                PrimaryButtonText = "Open Download Page",
                CloseButtonText = "OK",
                DefaultButton = ContentDialogButton.Primary,
                XamlRoot = xamlRoot
            };

            if (await dialog.ShowAsync() == ContentDialogResult.Primary)
            {
                await Windows.System.Launcher.LaunchUriAsync(ReleasesUri);
            }
        }

        private static FrameworkElement BuildContent(
            Game game,
            GameAddon addon,
            string binaryFolder)
        {
            var panel = new StackPanel { Spacing = 8 };
            panel.Children.Add(new TextBlock
            {
                Text = $"The installed U+ add-on '{addon.Name}' for {game.DisplayName} requires " +
                       "Ultimate ASI Loader.",
                TextWrapping = TextWrapping.Wrap
            });
            panel.Children.Add(new TextBlock
            {
                Text = "Download Ultimate ASI Loader as either version.dll or winmm.dll, then " +
                       "place the DLL in the game's binary folder and reselect the game.",
                TextWrapping = TextWrapping.Wrap
            });
            panel.Children.Add(new TextBlock
            {
                Text = $"Binary folder: {binaryFolder ?? Path.GetDirectoryName(game.CachedExecutablePath) ?? "Unknown"}",
                TextWrapping = TextWrapping.Wrap,
                IsTextSelectionEnabled = true,
                FontFamily = new Microsoft.UI.Xaml.Media.FontFamily("Consolas"),
                Opacity = 0.9
            });

            return panel;
        }
    }
}