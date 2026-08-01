using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Hosting;
using Microsoft.UI.Composition;
using UltraPlusModManager.ViewModels;
using UltraPlusModManager.Models;
using System;
using System.IO;
using System.Numerics;
using Windows.ApplicationModel.DataTransfer;

namespace UltraPlusModManager.Views
{
    public sealed partial class MainPage : Page
    {
        private const double CompactConfigLayoutHeightThreshold = 900;
        private const double CompactConfigLayoutWidthThreshold = 900;
        private CompositionPropertySet _stickyHeaderAnimationProperties;
        private readonly Microsoft.UI.Dispatching.DispatcherQueueTimer _fontViewReloadTimer;
        private bool _isPageLoaded;
        private bool _isConfigToolbarUpdateQueued;
        private double _configTitleDesiredWidth;

        public MainViewModel ViewModel => (MainViewModel)DataContext;
        private static bool _hasDownloadedStatusTable = false;
        
        public MainPage()
        {
            this.InitializeComponent();
            this.DataContext = App.SharedViewModel ?? new MainViewModel();

            _fontViewReloadTimer = DispatcherQueue.CreateTimer();
            _fontViewReloadTimer.Interval = TimeSpan.FromMilliseconds(200);
            _fontViewReloadTimer.IsRepeating = false;
            _fontViewReloadTimer.Tick += FontViewReloadTimer_Tick;

            ViewModel.PropertyChanged += ViewModel_PropertyChanged;
            ViewModel.ScrollToSettingRequested += OnScrollToSettingRequested;
            UpdateFontScale();
        }

        private void ViewModel_PropertyChanged(object sender, System.ComponentModel.PropertyChangedEventArgs e)
        {
            if (e.PropertyName == nameof(ViewModel.AppFontSize))
            {
                UpdateFontScale();
                if (_isPageLoaded)
                {
                    _fontViewReloadTimer.Stop();
                    _fontViewReloadTimer.Start();
                }
            }
            else if (e.PropertyName == nameof(ViewModel.SelectedGame))
            {
                RefreshGameCardHighlights();
            }
            else if (e.PropertyName == nameof(ViewModel.StickyConfigHeaderEnabled))
            {
                UpdateStickyConfigHeaderEnabledState();
            }
        }

        private void FontViewReloadTimer_Tick(
            Microsoft.UI.Dispatching.DispatcherQueueTimer sender,
            object args)
        {
            sender.Stop();
            if (!_isPageLoaded || App.MainWindow is not MainWindow mainWindow) return;

            mainWindow.ReloadMainPage(ContentFrame.Visibility == Visibility.Visible);
        }

        private void MainPage_Loaded(object sender, RoutedEventArgs e)
        {
            _isPageLoaded = true;
            if (XamlRoot != null)
            {
                XamlRoot.Changed -= XamlRoot_Changed;
                XamlRoot.Changed += XamlRoot_Changed;
            }

            UpdateResponsiveConfigLayout();
            ApplySidebarState();
            DispatcherQueue.TryEnqueue(
                Microsoft.UI.Dispatching.DispatcherQueuePriority.Low,
                UpdateStickyConfigHeaderEnabledState);
        }

        private void MainPage_Unloaded(object sender, RoutedEventArgs e)
        {
            _isPageLoaded = false;
            _fontViewReloadTimer.Stop();
            ViewModel.PropertyChanged -= ViewModel_PropertyChanged;
            ViewModel.ScrollToSettingRequested -= OnScrollToSettingRequested;
            if (XamlRoot != null)
                XamlRoot.Changed -= XamlRoot_Changed;

            ResetStickyConfigHeader("stop sticky header animation");
        }

        private void XamlRoot_Changed(XamlRoot sender, XamlRootChangedEventArgs args)
        {
            UpdateResponsiveConfigLayout();
        }

        private void MainPage_SizeChanged(object sender, SizeChangedEventArgs e)
        {
            UpdateResponsiveConfigLayout();
        }

        private void GameDetailsBorder_SizeChanged(object sender, SizeChangedEventArgs e)
        {
            UpdateResponsiveConfigLayout();
            UpdateStickyConfigHeaderMetrics();
        }

        private void GameDetailsScrollViewer_ViewChanged(object sender, ScrollViewerViewChangedEventArgs e)
        {
            UpdateStickyConfigHeaderMetrics();
        }

        private void ConfigStickyHeader_SizeChanged(object sender, SizeChangedEventArgs e)
        {
            UpdateStickyConfigHeaderMetrics();
        }

        private void InitializeStickyConfigHeaderAnimation()
        {
            if (!_isPageLoaded || GameDetailsScrollViewer == null || ConfigStickyHeader == null) return;

            try
            {
                var headerVisual = ElementCompositionPreview.GetElementVisual(ConfigStickyHeader);
                var compositor = headerVisual.Compositor;
                var scrollProperties = ElementCompositionPreview
                    .GetScrollViewerManipulationPropertySet(GameDetailsScrollViewer);

                _stickyHeaderAnimationProperties ??= compositor.CreatePropertySet();
                _stickyHeaderAnimationProperties.InsertScalar("HeaderTop", 0);
                _stickyHeaderAnimationProperties.InsertScalar("MaximumTranslation", 0);

                ElementCompositionPreview.SetIsTranslationEnabled(ConfigStickyHeader, true);
                var animation = compositor.CreateExpressionAnimation(
                    "Clamp(-scroll.Translation.Y - metrics.HeaderTop, 0.0f, metrics.MaximumTranslation)");
                animation.SetReferenceParameter("scroll", scrollProperties);
                animation.SetReferenceParameter("metrics", _stickyHeaderAnimationProperties);
                headerVisual.StartAnimation("Translation.Y", animation);

                UpdateStickyConfigHeaderMetrics();
            }
            catch (Exception ex)
            {
                System.Diagnostics.Debug.WriteLine($"Sticky header unavailable; using normal header: {ex.Message}");
                _stickyHeaderAnimationProperties = null;
                ResetStickyConfigHeader("reset unavailable sticky header");
            }
        }

        private void UpdateStickyConfigHeaderEnabledState()
        {
            if (!_isPageLoaded || ConfigStickyHeader == null) return;

            if (ViewModel.StickyConfigHeaderEnabled)
            {
                InitializeStickyConfigHeaderAnimation();
                return;
            }

            ResetStickyConfigHeader("disable sticky header animation");
        }

        private void UpdateStickyConfigHeaderMetrics()
        {
            if (!_isPageLoaded || _stickyHeaderAnimationProperties == null || GameDetailsScrollViewer == null
                || ConfigSection == null || ConfigStickyHeader == null
                || ConfigSection.Visibility != Visibility.Visible)
                return;

            try
            {
                var sectionTop = ConfigSection
                    .TransformToVisual(GameDetailsScrollViewer)
                    .TransformPoint(new Windows.Foundation.Point()).Y
                    + GameDetailsScrollViewer.VerticalOffset;
                var headerTop = sectionTop + ConfigSection.Padding.Top;
                var maximumTranslation = Math.Max(
                    0,
                    sectionTop + ConfigSection.ActualHeight - ConfigStickyHeader.ActualHeight - headerTop);

                _stickyHeaderAnimationProperties.InsertScalar("HeaderTop", (float)headerTop);
                _stickyHeaderAnimationProperties.InsertScalar("MaximumTranslation", (float)maximumTranslation);
            }
            catch (Exception ex)
            {
                System.Diagnostics.Debug.WriteLine($"Unable to update sticky header layout: {ex.Message}");
            }
        }

        private void ResetStickyConfigHeader(string operation)
        {
            if (ConfigStickyHeader == null) return;

            try
            {
                ElementCompositionPreview.GetElementVisual(ConfigStickyHeader)
                    .StopAnimation("Translation.Y");
                ConfigStickyHeader.Translation = Vector3.Zero;
            }
            catch (Exception ex)
            {
                System.Diagnostics.Debug.WriteLine($"Unable to {operation}: {ex.Message}");
            }
        }

        private void UpdateResponsiveConfigLayout()
        {
            if (ViewModel == null) return;

            // XamlRoot reports the visible viewport. ActualHeight can instead reflect the page's
            // desired content size when an undersized window clips that content.
            var viewportSize = XamlRoot?.Size ?? new Windows.Foundation.Size(ActualWidth, ActualHeight);
            var availableDetailsWidth = Math.Max(0, viewportSize.Width - SidebarColumn.ActualWidth);
            ViewModel.UpdateResponsiveConfigLayout(
                viewportSize.Height < CompactConfigLayoutHeightThreshold
                || availableDetailsWidth < CompactConfigLayoutWidthThreshold);
        }

        private void ConfigViewMode_Click(object sender, RoutedEventArgs e)
        {
            if (sender is RadioMenuFlyoutItem { Tag: string mode })
                ViewModel.SetConfigViewMode(mode);
        }

        private void FontSize_Click(object sender, RoutedEventArgs e)
        {
            if (sender is RadioMenuFlyoutItem { Tag: string fontSizeText }
                && double.TryParse(fontSizeText, out var fontSize))
            {
                ViewModel.SetAppFontSize(fontSize);
            }
        }

        private void ConfigCategoryComboBox_SelectionChanged(object sender, SelectionChangedEventArgs e)
        {
            if (sender is not ComboBox { SelectedItem: string categoryName } comboBox) return;

            comboBox.SelectedItem = null;
            ViewModel.NavigateToConfigCategory(categoryName);
        }
        
        private void OnScrollToSettingRequested(ConfigSetting setting)
        {
            if (setting == null) return;
            
            // Defer until the layout pass completes so the item container exists and is positioned
            DispatcherQueue.TryEnqueue(Microsoft.UI.Dispatching.DispatcherQueuePriority.Low, () =>
            {
                var container = FindElementWithDataContext(StandardSettingsItems, setting);
                
                container?.StartBringIntoView(new BringIntoViewOptions
                {
                    AnimationDesired = true,
                    VerticalAlignmentRatio = 0.0,
                    VerticalOffset = ViewModel.StickyConfigHeaderEnabled
                        ? ConfigStickyHeader?.ActualHeight ?? 0
                        : 0
                });
            });
        }

        private static FrameworkElement FindElementWithDataContext(DependencyObject parent, object dataContext)
        {
            if (parent == null) return null;

            var childCount = Microsoft.UI.Xaml.Media.VisualTreeHelper.GetChildrenCount(parent);
            for (var index = 0; index < childCount; index++)
            {
                var child = Microsoft.UI.Xaml.Media.VisualTreeHelper.GetChild(parent, index);
                if (child is FrameworkElement element && ReferenceEquals(element.DataContext, dataContext))
                    return element;

                var descendant = FindElementWithDataContext(child, dataContext);
                if (descendant != null) return descendant;
            }

            return null;
        }
        
        private void UpdateFontScale()
        {
            var scale = ViewModel.AppFontSize / 14.0;
            ApplyFontScale(Application.Current.Resources, scale);
            ApplyFontScale(Resources, scale);
            
            InvalidateMeasure();
            InvalidateArrange();
        }

        private static void ApplyFontScale(ResourceDictionary resources, double scale)
        {
            resources["TextControlFontSize"] = 14 * scale;
            resources["ControlContentThemeFontSize"] = 14 * scale;
            resources["ContentControlFontSize"] = 14 * scale;
            resources["TextBoxFontSize"] = 14 * scale;
            resources["BodyTextBlockFontSize"] = 14 * scale;
            resources["BodyStrongTextBlockFontSize"] = 14 * scale;
            resources["CaptionTextBlockFontSize"] = 12 * scale;
            resources["BaseTextBlockFontSize"] = 14 * scale;
            resources["SubtitleTextBlockFontSize"] = 20 * scale;
            resources["TitleTextBlockFontSize"] = 28 * scale;
            resources["PageTitleFontSize"] = 24 * scale;
            resources["SmallFontSize"] = 11 * scale;
            resources["MediumFontSize"] = 13 * scale;
            resources["LargeFontSize"] = 16 * scale;
            resources["TinyFontSize"] = 10 * scale;
            resources["NormalFontSize"] = 12 * scale;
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
            SidebarToggle.Visibility = Microsoft.UI.Xaml.Visibility.Collapsed;
        }
        
        public void NavigateBack()
        {
            ContentFrame.Visibility = Microsoft.UI.Xaml.Visibility.Collapsed;
            GameDetailsBorder.Visibility = Microsoft.UI.Xaml.Visibility.Visible;
            SidebarToggle.Visibility = Microsoft.UI.Xaml.Visibility.Visible;
            ApplySidebarState();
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
                         "  - Running - U+ not detected: UE4SS is installed, but Ultra+ is not active in the running game\n" +
                         "  - Running: Game is running without a detected UE4SS installation\n" +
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
        
        private async void ConfigureKeybinds_Click(object sender, Microsoft.UI.Xaml.RoutedEventArgs e)
        {
            await ViewModel.OpenKeybindsDialog(this.XamlRoot);
        }

        private async void SetupWizard_Click(object sender, Microsoft.UI.Xaml.RoutedEventArgs e)
        {
            var (hasDefaults, qualityPresets, otherPresets) = ViewModel.GetWizardPresets();
            var canReset = ViewModel.CanResetToDefaults();
            var hasHdr = ViewModel.HasSetting("HDR");
            var hasDenoiser = ViewModel.HasSetting("Denoiser");
            var denoiserFaq = hasDenoiser ? new Services.FaqService().FindByQuestionContains("denoiser") : null;
            var systemSettings = ViewModel.GetWizardCategorySettings("System");
            var customSettings = ViewModel.GetWizardCategorySettings("U+ Custom");
            var postProcessingSettings = ViewModel.GetWizardCategorySettings("Postprocessing");

            if (!hasDefaults && qualityPresets.Count == 0 && otherPresets.Count == 0 && customSettings.Count == 0 && postProcessingSettings.Count == 0)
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

            var wizard = new ConfigurationWizardDialog(hasDefaults, canReset, qualityPresets, otherPresets, hasHdr, hasDenoiser, denoiserFaq, systemSettings, customSettings, postProcessingSettings)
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
            ViewModel.IsGameSidebarVisible = !ViewModel.IsGameSidebarVisible;
            ApplySidebarState();
        }

        private void ApplySidebarState()
        {
            if (ContentFrame.Visibility == Visibility.Visible)
            {
                GameListBorder.Visibility = Visibility.Collapsed;
                SidebarToggle.Visibility = Visibility.Collapsed;
                return;
            }

            if (ViewModel.IsGameSidebarVisible)
            {
                SidebarColumn.Width = new Microsoft.UI.Xaml.GridLength(400);
                GameListBorder.Visibility = Microsoft.UI.Xaml.Visibility.Visible;
                Grid.SetColumn(SidebarToggle, 0);
                SidebarToggle.HorizontalAlignment = HorizontalAlignment.Right;
                SidebarToggle.CornerRadius = new CornerRadius(8, 0, 0, 8);
                SidebarToggleIcon.Glyph = "\uE76B";
                SidebarToggleToolTip.Content = "Hide game sidebar";
            }
            else
            {
                SidebarColumn.Width = new Microsoft.UI.Xaml.GridLength(0);
                GameListBorder.Visibility = Microsoft.UI.Xaml.Visibility.Collapsed;
                Grid.SetColumn(SidebarToggle, 1);
                SidebarToggle.HorizontalAlignment = HorizontalAlignment.Left;
                SidebarToggle.CornerRadius = new CornerRadius(0, 8, 8, 0);
                SidebarToggleIcon.Glyph = "\uE76C";
                SidebarToggleToolTip.Content = "Show game sidebar";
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

        private void CaptureFullScreenshot_Click(object sender, Microsoft.UI.Xaml.RoutedEventArgs e)
        {
            ViewModel.CaptureFullConfigScreenshotCommand.Execute(ConfigSection);
        }

        private void CaptureCompactScreenshot_Click(object sender, Microsoft.UI.Xaml.RoutedEventArgs e)
        {
            ViewModel.CaptureCompactConfigScreenshotCommand.Execute(null);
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

            UpdateConfigToolbar(e.NewSize.Width);

            if (_isConfigToolbarUpdateQueued) return;
            _isConfigToolbarUpdateQueued = true;
            DispatcherQueue.TryEnqueue(Microsoft.UI.Dispatching.DispatcherQueuePriority.Low, () =>
            {
                _isConfigToolbarUpdateQueued = false;
                if (sender is FrameworkElement toolbar)
                    UpdateConfigToolbar(toolbar.ActualWidth);
            });
        }

        private void UpdateConfigToolbar(double width)
        {
            if (ConfigTitle == null || ConfigButtons == null || width <= 0) return;

            var hasKeybinds = ViewModel.ShowKeybindsButton == Visibility.Visible;

            // Preserve the actions for as long as possible: the title is hidden first, then
            // lower-priority actions progressively move into the overflow menu.
            var overflowRestoreDefaults = width < 820;
            var overflowShare = width < 700;
            var overflowKeybinds = hasKeybinds && width < 600;
            var overflowFaq = width < 500;
            var overflowShow = width < 420;
            var overflowSetupWizard = width < 330;

            RestoreDefaultsButton.Visibility = overflowRestoreDefaults ? Visibility.Collapsed : Visibility.Visible;
            ConfigShareButton.Visibility = overflowShare ? Visibility.Collapsed : Visibility.Visible;
            ConfigureKeybindsButton.Visibility = hasKeybinds && !overflowKeybinds ? Visibility.Visible : Visibility.Collapsed;
            ConfigFaqButton.Visibility = overflowFaq ? Visibility.Collapsed : Visibility.Visible;
            ConfigShowButton.Visibility = overflowShow ? Visibility.Collapsed : Visibility.Visible;
            SetupWizardButton.Visibility = overflowSetupWizard ? Visibility.Collapsed : Visibility.Visible;

            OverflowRestoreDefaultsItem.Visibility = overflowRestoreDefaults ? Visibility.Visible : Visibility.Collapsed;
            OverflowShareItem.Visibility = overflowShare ? Visibility.Visible : Visibility.Collapsed;
            OverflowKeybindsItem.Visibility = overflowKeybinds ? Visibility.Visible : Visibility.Collapsed;
            OverflowFaqItem.Visibility = overflowFaq ? Visibility.Visible : Visibility.Collapsed;
            OverflowShowItem.Visibility = overflowShow ? Visibility.Visible : Visibility.Collapsed;
            OverflowSetupWizardItem.Visibility = overflowSetupWizard ? Visibility.Visible : Visibility.Collapsed;

            var hasOverflowItems = overflowRestoreDefaults || overflowShare || overflowKeybinds
                || overflowFaq || overflowShow || overflowSetupWizard;
            ConfigOverflowButton.Visibility = hasOverflowItems ? Visibility.Visible : Visibility.Collapsed;

            ConfigButtons.UpdateLayout();
            if (_configTitleDesiredWidth <= 0)
            {
                ConfigTitle.Visibility = Visibility.Visible;
                ConfigTitle.Measure(new Windows.Foundation.Size(double.PositiveInfinity, double.PositiveInfinity));
                _configTitleDesiredWidth = ConfigTitle.DesiredSize.Width;
            }

            ConfigTitle.Visibility = _configTitleDesiredWidth + ConfigButtons.ActualWidth + 20 > width
                ? Visibility.Collapsed
                : Visibility.Visible;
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