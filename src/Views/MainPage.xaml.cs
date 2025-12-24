using Microsoft.UI.Xaml.Controls;
using UltraPlusModManager.ViewModels;
using UltraPlusModManager.Models;
using System;
using Windows.ApplicationModel.DataTransfer;

namespace UltraPlusModManager.Views
{
    public sealed partial class MainPage : Page
    {
        public MainViewModel ViewModel => (MainViewModel)DataContext;
        
        public MainPage()
        {
            this.InitializeComponent();
            this.DataContext = new MainViewModel();
            
            ViewModel.PropertyChanged += (s, e) => {
                if (e.PropertyName == nameof(ViewModel.AppFontSize))
                {
                    UpdateFontScale();
                }
            };
            UpdateFontScale();
        }
        
        private void UpdateFontScale()
        {
            var scale = ViewModel.AppFontSize / 14.0;
            this.Resources["TextControlFontSize"] = 14 * scale;
            this.Resources["ControlContentThemeFontSize"] = 14 * scale;
            this.Resources["ContentControlFontSize"] = 14 * scale;
            this.Resources["TextBoxFontSize"] = 14 * scale;
            this.Resources["BodyTextBlockFontSize"] = 14 * scale;
            this.Resources["BodyStrongTextBlockFontSize"] = 14 * scale;
            this.Resources["CaptionTextBlockFontSize"] = 12 * scale;
            this.Resources["BaseTextBlockFontSize"] = 14 * scale;
            this.Resources["SubtitleTextBlockFontSize"] = 20 * scale;
            this.Resources["TitleTextBlockFontSize"] = 28 * scale;
            this.Resources["SmallFontSize"] = 11 * scale;
            this.Resources["MediumFontSize"] = 13 * scale;
            this.Resources["LargeFontSize"] = 16 * scale;
            this.Resources["TinyFontSize"] = 10 * scale;
            this.Resources["NormalFontSize"] = 12 * scale;
            
            InvalidateMeasure();
            InvalidateArrange();
        }

        public void NavigateToConfig(string configPath)
        {
            // Config is now displayed inline in MainPage
        }

        public void NavigateToSettings()
        {
            ContentFrame.Navigate(typeof(SettingsPage));
            ContentFrame.Visibility = Microsoft.UI.Xaml.Visibility.Visible;
            GameListBorder.Visibility = Microsoft.UI.Xaml.Visibility.Collapsed;
            GameDetailsBorder.Visibility = Microsoft.UI.Xaml.Visibility.Collapsed;
        }
        
        public void NavigateBack()
        {
            ContentFrame.Visibility = Microsoft.UI.Xaml.Visibility.Collapsed;
            GameListBorder.Visibility = Microsoft.UI.Xaml.Visibility.Visible;
            GameDetailsBorder.Visibility = Microsoft.UI.Xaml.Visibility.Visible;
        }
        
        private void InstallAddon_Click(object sender, Microsoft.UI.Xaml.RoutedEventArgs e)
        {
            GameAddon addon = null;
            if (sender is Microsoft.UI.Xaml.Controls.Button button)
            {
                addon = button.Tag as GameAddon;
            }
            else if (sender is Microsoft.UI.Xaml.Controls.MenuFlyoutItem menuItem)
            {
                addon = menuItem.CommandParameter as GameAddon;
            }
            
            if (addon != null)
            {
                ViewModel.InstallAddonCommand.Execute(addon);
            }
        }
        
        private void UninstallAddon_Click(object sender, Microsoft.UI.Xaml.RoutedEventArgs e)
        {
            var button = sender as Microsoft.UI.Xaml.Controls.Button;
            var addon = button?.Tag as GameAddon;
            if (addon != null)
            {
                ViewModel.UninstallAddonCommand.Execute(addon);
            }
        }
        
        private void DownloadAddon_Click(object sender, Microsoft.UI.Xaml.RoutedEventArgs e)
        {
            GameAddon addon = null;
            if (sender is Microsoft.UI.Xaml.Controls.Button button)
            {
                addon = button.Tag as GameAddon;
            }
            else if (sender is Microsoft.UI.Xaml.Controls.MenuFlyoutItem menuItem)
            {
                addon = menuItem.CommandParameter as GameAddon;
            }
            
            if (addon != null)
            {
                ViewModel.DownloadAddonCommand.Execute(addon);
            }
        }
        


        private async void GameInfoHelp_Click(object sender, Microsoft.UI.Xaml.RoutedEventArgs e)
        {
            var dialog = new Microsoft.UI.Xaml.Controls.ContentDialog()
            {
                Title = "Game Information Help",
                Content = "• Name: Display name of the game\n" +
                         "• Platform: Where the game was detected (Steam, GamePass, EA, etc.)\n" +
                         "• Path: Installation directory on your computer\n" +
                         "• Ultra+ Version: Version of Ultra+ mod installed, or 'Not Installed'\n" +
                         "• Status: Detects if game is running with Ultra+ extensions active\n" +
                         "  - Not Running: Game is not currently running\n" +
                         "  - Running - U+ Extensions Active: Game is running with Ultra+ active\n" +
                         "  - Running: Game is running but Ultra+ extensions not detected\n" +
                         "• Components: Shows which Ultra+ parts are installed:\n" +
                         "  - PAK: Modified game files\n" +
                         "  - UE4SS: Script system for injection and configuration",
                CloseButtonText = "OK",
                XamlRoot = this.XamlRoot
            };
            await dialog.ShowAsync().AsTask();
        }
        
        private void PresetComboBox_SelectionChanged(object sender, SelectionChangedEventArgs e)
        {
            var comboBox = sender as ComboBox;
            if (comboBox?.SelectedItem is string presetName)
            {
                ViewModel.ApplyPreset(presetName);
                comboBox.SelectedItem = null; // Reset selection
            }
        }
        
        private void AdvancedHeader_Click(object sender, Microsoft.UI.Xaml.RoutedEventArgs e)
        {
            ViewModel.IsAdvancedCollapsed = !ViewModel.IsAdvancedCollapsed;
        }
        
        private async void ConfigureKeybinds_Click(object sender, Microsoft.UI.Xaml.RoutedEventArgs e)
        {
            await ViewModel.OpenKeybindsDialog(this.XamlRoot);
        }

        private void SidebarToggle_Click(object sender, Microsoft.UI.Xaml.RoutedEventArgs e)
        {
            if (SidebarColumn.Width.Value > 0)
            {
                SidebarColumn.Width = new Microsoft.UI.Xaml.GridLength(0);
                SidebarToggle.Content = "▶";
            }
            else
            {
                SidebarColumn.Width = new Microsoft.UI.Xaml.GridLength(400);
                SidebarToggle.Content = "◀";
            }
        }

        private void OpenGameFolder_Click(object sender, Microsoft.UI.Xaml.RoutedEventArgs e)
        {
            if (ViewModel.SelectedGame?.Path != null && System.IO.Directory.Exists(ViewModel.SelectedGame.Path))
            {
                System.Diagnostics.Process.Start("explorer.exe", ViewModel.SelectedGame.Path);
            }
        }

        private void OpenUE4SSFolder_Click(object sender, Microsoft.UI.Xaml.RoutedEventArgs e)
        {
            if (ViewModel.SelectedGame != null)
            {
                var exePath = ViewModel.SelectedGame.GetExecutablePath();
                if (!string.IsNullOrEmpty(exePath) && System.IO.File.Exists(exePath))
                {
                    var ue4ssPath = System.IO.Path.Combine(System.IO.Path.GetDirectoryName(exePath), "UE4SS");
                    if (System.IO.Directory.Exists(ue4ssPath))
                    {
                        System.Diagnostics.Process.Start("explorer.exe", ue4ssPath);
                    }
                }
            }
        }

        private async void CopyUE4SSLog_Click(object sender, Microsoft.UI.Xaml.RoutedEventArgs e)
        {
            if (ViewModel.SelectedGame != null)
            {
                var exePath = ViewModel.SelectedGame.GetExecutablePath();
                if (!string.IsNullOrEmpty(exePath) && System.IO.File.Exists(exePath))
                {
                    var logPath = System.IO.Path.Combine(System.IO.Path.GetDirectoryName(exePath), "UE4SS", "UE4SS.log");
                    if (System.IO.File.Exists(logPath))
                    {
                        try
                        {
                            var logContent = await System.IO.File.ReadAllTextAsync(logPath);
                            var dataPackage = new DataPackage();
                            dataPackage.SetText(logContent);
                            Clipboard.SetContent(dataPackage);
                        }
                        catch { }
                    }
                }
            }
        }

        private void OverrideGamePath_Click(object sender, Microsoft.UI.Xaml.RoutedEventArgs e)
        {
            var menuItem = sender as MenuFlyoutItem;
            var game = menuItem?.Tag as Game;
            
            if (game != null)
            {
                ViewModel.OverrideGamePathCommand.Execute(game);
            }
        }

        private void RemoveManualOverride_Click(object sender, Microsoft.UI.Xaml.RoutedEventArgs e)
        {
            var menuItem = sender as MenuFlyoutItem;
            var game = menuItem?.Tag as Game;
            
            if (game != null)
            {
                ViewModel.RemoveManualOverrideCommand.Execute(game);
            }
        }

        

    }
}