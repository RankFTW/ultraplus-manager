using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using UltraPlusModManager.ViewModels;
using UltraPlusModManager.Models;
using System;
using System.IO;
using Windows.ApplicationModel.DataTransfer;

namespace UltraPlusModManager.Views
{
    public sealed partial class MainPage : Page
    {
        public MainViewModel ViewModel => (MainViewModel)DataContext;
        private static bool _hasDownloadedStatusTable = false;
        
        public MainPage()
        {
            this.InitializeComponent();
            this.DataContext = App.SharedViewModel ?? new MainViewModel();
            
            ViewModel.PropertyChanged += (s, e) => {
                if (e.PropertyName == nameof(ViewModel.AppFontSize))
                {
                    UpdateFontScale();
                }
                if (e.PropertyName == nameof(ViewModel.SelectedGame))
                {
                    RefreshGameCardHighlights();
                }
            };
            ViewModel.ScrollToSettingRequested += OnScrollToSettingRequested;
            UpdateFontScale();
        }
        
        private void OnScrollToSettingRequested(ConfigSetting setting)
        {
            if (setting == null) return;
            
            // Defer until the layout pass completes so the item container exists and is positioned
            DispatcherQueue.TryEnqueue(Microsoft.UI.Dispatching.DispatcherQueuePriority.Low, () =>
            {
                var container = StandardSettingsItems.ContainerFromItem(setting) as FrameworkElement
                                ?? AdvancedSettingsItems.ContainerFromItem(setting) as FrameworkElement;
                
                container?.StartBringIntoView(new BringIntoViewOptions
                {
                    AnimationDesired = true,
                    VerticalAlignmentRatio = 0.0
                });
            });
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
                comboBox.SelectedItem = null;
                
                if (presetName == "💾 Save Preset...")
                {
                    ViewModel.SavePresetCommand.Execute(null);
                }
                else if (presetName == "📤 Share Current...")
                {
                    SharePreset_Click(null, null);
                }
                else if (presetName == "📥 Import Code...")
                {
                    ImportPreset_Click(null, null);
                }
                else
                {
                    ViewModel.ApplyPreset(presetName);
                }
            }
        }

        private void DeletePresetButton_Click(object sender, Microsoft.UI.Xaml.RoutedEventArgs e)
        {
            var button = sender as Button;
            var presetName = button?.Tag as string;
            if (!string.IsNullOrEmpty(presetName) && presetName != "💾 Save Preset...")
            {
                ViewModel.DeletePresetCommand.Execute(presetName);
            }
        }

        private void PresetItem_PointerEntered(object sender, Microsoft.UI.Xaml.Input.PointerRoutedEventArgs e)
        {
            if (sender is Grid grid)
            {
                var button = grid.FindName("DeleteButton") as Button;
                var presetName = button?.Tag as string;
                if (button != null && !string.IsNullOrEmpty(presetName) && presetName != "💾 Save Preset...")
                {
                    var configPath = ViewModel.SelectedGame?.GetConfigPath();
                    if (configPath != null && ViewModel.ConfigService.IsCustomPreset(configPath, presetName))
                    {
                        button.Opacity = 1;
                    }
                }
            }
        }

        private void PresetItem_PointerExited(object sender, Microsoft.UI.Xaml.Input.PointerRoutedEventArgs e)
        {
            if (sender is Grid grid)
            {
                var button = grid.FindName("DeleteButton") as Button;
                if (button != null)
                {
                    button.Opacity = 0;
                }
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

        private async void SetupWizard_Click(object sender, Microsoft.UI.Xaml.RoutedEventArgs e)
        {
            var (hasDefaults, qualityPresets) = ViewModel.GetWizardPresets();
            var canReset = ViewModel.CanResetToDefaults();
            var hasHdr = ViewModel.HasSetting("HDR");
            var hasDenoiser = ViewModel.HasSetting("Denoiser");
            var denoiserFaq = hasDenoiser ? new Services.FaqService().FindByQuestionContains("denoiser") : null;
            var systemSettings = ViewModel.GetWizardCategorySettings("System");
            var customSettings = ViewModel.GetWizardCategorySettings("U+ Custom");
            var postProcessingSettings = ViewModel.GetWizardCategorySettings("Postprocessing");

            if (!hasDefaults && qualityPresets.Count == 0 && customSettings.Count == 0 && postProcessingSettings.Count == 0)
            {
                var info = new ContentDialog
                {
                    Title = "Configuration Wizard",
                    Content = "No presets or configurable settings are available for this game, so there is nothing for the wizard to apply.",
                    CloseButtonText = "OK",
                    XamlRoot = this.XamlRoot
                };
                await info.ShowAsync();
                return;
            }

            var wizard = new ConfigurationWizardDialog(hasDefaults, canReset, qualityPresets, hasHdr, hasDenoiser, denoiserFaq, systemSettings, customSettings, postProcessingSettings)
            {
                XamlRoot = this.XamlRoot
            };

            if (await wizard.ShowAsync() == ContentDialogResult.Primary)
            {
                var resetFirst = wizard.GetResetRequested();
                var presets = wizard.GetSelectedPresets();
                var overrides = wizard.GetChangedSettings();
                if (resetFirst || presets.Count > 0 || overrides.Count > 0)
                    ViewModel.ApplyWizardConfiguration(resetFirst, presets, overrides);
            }
        }

        private async void Faq_Click(object sender, Microsoft.UI.Xaml.RoutedEventArgs e)
        {
            var faq = new FaqDialog { XamlRoot = this.XamlRoot };
            await faq.ShowAsync();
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

        private void GameCard_PointerEntered(object sender, Microsoft.UI.Xaml.Input.PointerRoutedEventArgs e)
        {
            if (sender is Microsoft.UI.Xaml.Controls.Border border)
            {
                var overlay = border.FindName("HoverOverlay") as Microsoft.UI.Xaml.Controls.Border;
                var game = border.DataContext as Game;
                if (overlay != null && game != ViewModel.SelectedGame) overlay.Opacity = 1;
            }
        }

        private void GameCard_PointerExited(object sender, Microsoft.UI.Xaml.Input.PointerRoutedEventArgs e)
        {
            if (sender is Microsoft.UI.Xaml.Controls.Border border)
            {
                var overlay = border.FindName("HoverOverlay") as Microsoft.UI.Xaml.Controls.Border;
                var game = border.DataContext as Game;
                if (overlay != null && game != ViewModel.SelectedGame) overlay.Opacity = 0;
            }
        }

        private void GameCard_Loaded(object sender, Microsoft.UI.Xaml.RoutedEventArgs e)
        {
            if (sender is Microsoft.UI.Xaml.Controls.Border border && border.DataContext is Game game)
            {
                UpdateGameCardSelection(border, game);
            }
        }

        private void UpdateGameCardSelection(Microsoft.UI.Xaml.Controls.Border border, Game game)
        {
            var overlay = border.FindName("HoverOverlay") as Microsoft.UI.Xaml.Controls.Border;
            if (overlay != null && game == ViewModel.SelectedGame)
            {
                overlay.Opacity = 1;
            }
        }

        private void RefreshGameCardHighlights()
        {
            var listView = FindName("GamesListView") as Microsoft.UI.Xaml.Controls.ListView;
            if (listView == null) return;

            foreach (var item in listView.Items)
            {
                var container = listView.ContainerFromItem(item) as Microsoft.UI.Xaml.Controls.ListViewItem;
                if (container != null)
                {
                    var border = FindVisualChild<Microsoft.UI.Xaml.Controls.Border>(container);
                    if (border?.Name == "GameCardBorder")
                    {
                        var overlay = border.FindName("HoverOverlay") as Microsoft.UI.Xaml.Controls.Border;
                        if (overlay != null)
                        {
                            overlay.Opacity = (border.DataContext == ViewModel.SelectedGame) ? 1 : 0;
                        }
                    }
                }
            }
        }

        private T FindVisualChild<T>(Microsoft.UI.Xaml.DependencyObject parent) where T : Microsoft.UI.Xaml.DependencyObject
        {
            for (int i = 0; i < Microsoft.UI.Xaml.Media.VisualTreeHelper.GetChildrenCount(parent); i++)
            {
                var child = Microsoft.UI.Xaml.Media.VisualTreeHelper.GetChild(parent, i);
                if (child is T typedChild) return typedChild;
                var result = FindVisualChild<T>(child);
                if (result != null) return result;
            }
            return null;
        }

        private async void SharePreset_Click(object sender, Microsoft.UI.Xaml.RoutedEventArgs e)
        {
            var code = await ViewModel.SharePreset();
            if (code != null)
            {
                var dialog = new ContentDialog
                {
                    Title = "Preset Shared",
                    Content = $"Share this code:\n\n{code}",
                    CloseButtonText = "Copy & Close",
                    XamlRoot = this.XamlRoot
                };
                await dialog.ShowAsync();
                
                var dataPackage = new DataPackage();
                dataPackage.SetText(code);
                Clipboard.SetContent(dataPackage);
            }
        }

        private async void ImportPreset_Click(object sender, Microsoft.UI.Xaml.RoutedEventArgs e)
        {
            var inputBox = new TextBox { PlaceholderText = "Enter preset code" };
            var dialog = new ContentDialog
            {
                Title = "Import Preset",
                Content = inputBox,
                PrimaryButtonText = "Import",
                CloseButtonText = "Cancel",
                XamlRoot = this.XamlRoot
            };
            
            if (await dialog.ShowAsync() == ContentDialogResult.Primary)
            {
                var success = await ViewModel.ImportPreset(inputBox.Text);
                var resultDialog = new ContentDialog
                {
                    Title = success ? "Success" : "Error",
                    Content = success ? "Preset imported successfully" : "Invalid code or import failed",
                    CloseButtonText = "OK",
                    XamlRoot = this.XamlRoot
                };
                await resultDialog.ShowAsync();
            }
        }

        private void ConfigToolbar_SizeChanged(object sender, Microsoft.UI.Xaml.SizeChangedEventArgs e)
        {
            if (ConfigTitle == null || ConfigButtons == null) return;
            ConfigTitle.Visibility = Microsoft.UI.Xaml.Visibility.Visible;
            ConfigTitle.UpdateLayout();
            ConfigButtons.UpdateLayout();
            ConfigTitle.Visibility = (ConfigTitle.ActualWidth + ConfigButtons.ActualWidth + 20 > e.NewSize.Width) 
                ? Microsoft.UI.Xaml.Visibility.Collapsed 
                : Microsoft.UI.Xaml.Visibility.Visible;
        }

        private async void ShowStatusTable_Click(object sender, Microsoft.UI.Xaml.RoutedEventArgs e)
        {
            var tablePath = Services.UpdateService.GetLocalGamesTablePath();
            
            if (!_hasDownloadedStatusTable)
            {
                var updateService = new Services.UpdateService();
                await updateService.UpdateGamesTable();
                _hasDownloadedStatusTable = true;
            }

            if (!System.IO.File.Exists(tablePath))
            {
                var errorDialog = new ContentDialog
                {
                    Title = "Download Failed",
                    Content = "Failed to download status table",
                    CloseButtonText = "OK",
                    XamlRoot = this.XamlRoot
                };
                await errorDialog.ShowAsync();
                return;
            }
            
            var html = await System.IO.File.ReadAllTextAsync(tablePath);
            
            var dataFolder = Path.Combine(Path.GetTempPath(), "UltraPlusWebView2");
            var env = await Microsoft.Web.WebView2.Core.CoreWebView2Environment.CreateWithOptionsAsync(null, dataFolder, new Microsoft.Web.WebView2.Core.CoreWebView2EnvironmentOptions());
            var webView = new Microsoft.UI.Xaml.Controls.WebView2 { Width = 1100, Height = 800 };
            await webView.EnsureCoreWebView2Async(env);
            webView.NavigateToString(html);

            var dialog = new ContentDialog
            {
                Title = $"U+ Status",
                Content = webView,
                CloseButtonText = "Close",
                XamlRoot = App.MainWindow.Content.XamlRoot
            };
            dialog.Resources["ContentDialogMaxWidth"] = 1200.0;
            dialog.Resources["ContentDialogMaxHeight"] = 900.0;
            await dialog.ShowAsync();
        }
        
        private async void ShowPathIssues_Click(object sender, Microsoft.UI.Xaml.RoutedEventArgs e)
        {
            await ViewModel.ShowPathIssuesDialogAsync();
        }
    }
}