using Microsoft.UI.Xaml.Controls;
using UltraPlusModManager.ViewModels;
using UltraPlusModManager.Models;
using System;

namespace UltraPlusModManager.Views
{
    public sealed partial class MainPage : Page
    {
        public MainViewModel ViewModel => (MainViewModel)DataContext;
        
        public MainPage()
        {
            this.InitializeComponent();
            this.DataContext = new MainViewModel();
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
            var button = sender as Microsoft.UI.Xaml.Controls.Button;
            var addon = button?.Tag as GameAddon;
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
            var button = sender as Microsoft.UI.Xaml.Controls.Button;
            var addon = button?.Tag as GameAddon;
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
        

        

    }
}