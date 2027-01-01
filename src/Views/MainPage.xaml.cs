using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Documents;
using Microsoft.UI.Xaml.Hosting;
using Microsoft.UI.Composition;
using UltraPlusModManager.ViewModels;
using UltraPlusModManager.Models;
using System;
using System.ComponentModel;
using System.IO;
using System.Numerics;
using System.Runtime.CompilerServices;
using System.Threading.Tasks;
using Windows.ApplicationModel.DataTransfer;

namespace UltraPlusModManager.Views
{
    public sealed partial class MainPage : Page
    {
        private const double CompactConfigLayoutHeightThreshold = 900;
        private const double CompactConfigLayoutWidthThreshold = 900;

        // Chevron pointing at the pane means "take less room"; away from it means "take more".
        private const string SidebarToggleShrinkGlyph = "\uE76B";
        private const string SidebarToggleGrowGlyph = "\uE76C";

        private CompositionPropertySet _stickyHeaderAnimationProperties;
        private readonly Microsoft.UI.Dispatching.DispatcherQueueTimer _fontViewReloadTimer;
        private bool _isPageLoaded;
        private bool _isConfigToolbarUpdateQueued;
        private double _configTitleDesiredWidth;
        private readonly ConditionalWeakTable<ComboBox, SettingComboBoxState> _settingComboStates = new();

        private sealed class SettingComboBoxState
        {
            public ConfigSetting CurrentSetting;
            public bool SuppressSelectionChanged;
            public PropertyChangedEventHandler PropertyChangedHandler;
        }

        public MainViewModel ViewModel => (MainViewModel)DataContext;
        internal Panel ScreenshotRenderHost => OffscreenRenderHost;
        private static bool _hasDownloadedStatusTable = false;
        
        public MainPage()
        {
            this.InitializeComponent();

            // Receive file drops even over controls that handle drag events themselves.
            AllowDrop = true;
            AddHandler(DragOverEvent, new DragEventHandler(ManualGame_DragOver), true);
            AddHandler(DropEvent, new DragEventHandler(ManualGame_Drop), true);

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
                UpdateGameNote();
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
            ViewModel.PropertyChanged -= ViewModel_PropertyChanged;
            ViewModel.PropertyChanged += ViewModel_PropertyChanged;
            ViewModel.ScrollToSettingRequested -= OnScrollToSettingRequested;
            ViewModel.ScrollToSettingRequested += OnScrollToSettingRequested;

            if (XamlRoot != null)
            {
                XamlRoot.Changed -= XamlRoot_Changed;
                XamlRoot.Changed += XamlRoot_Changed;
            }

            UpdateResponsiveLayout();
            UpdateGameNote();

            // The game selected during startup is restored before this page exists, so any mod
            // enabler notice it raised has been waiting for a XamlRoot to show itself in.
            ViewModel.TryFlushPendingModEnablerNotice();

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
            UpdateResponsiveLayout();
        }

        private void MainPage_SizeChanged(object sender, SizeChangedEventArgs e)
        {
            UpdateResponsiveLayout();
        }

        private void GameDetailsBorder_SizeChanged(object sender, SizeChangedEventArgs e)
        {
            UpdateResponsiveLayout();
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

        /// <summary>
        /// Resizes the game sidebar to its share of the window and then rebalances the
        /// configuration density against whatever width the details pane is left with.
        /// </summary>
        private void UpdateResponsiveLayout()
        {
            if (ViewModel == null) return;

            // XamlRoot reports the visible viewport. ActualHeight can instead reflect the page's
            // desired content size when an undersized window clips that content.
            var viewportSize = XamlRoot?.Size ?? new Windows.Foundation.Size(ActualWidth, ActualHeight);

            ViewModel.UpdateGameSidebarWidth(viewportSize.Width);
            ApplySidebarState();

            // Read the intended width rather than ActualWidth, which still holds the pre-resize
            // value until the layout pass triggered by ApplySidebarState completes.
            var sidebarWidth = ViewModel.IsGameSidebarVisible ? ViewModel.GameSidebarWidth : 0;
            var availableDetailsWidth = Math.Max(0, viewportSize.Width - sidebarWidth);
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

        private void ConfigSearchBox_OverlayChanged(object sender, RoutedEventArgs e)
        {
            var reserved = ConfigSearchBox.FocusState != FocusState.Unfocused && ConfigSearchBox.Text.Length > 0;
            ConfigSearchBox.Padding = reserved ? new Thickness(32, 4, 110, 4) : new Thickness(32, 4, 12, 4);
            ConfigSearchSummaryText.Margin = reserved ? new Thickness(0, 0, 36, 0) : new Thickness(0, 0, 10, 0);
        }
        
        private void OnScrollToSettingRequested(ConfigSetting setting)
        {
            if (setting == null || StandardSettingsItems == null) return;

            // Defer until layout completes, then realize the target item via ItemsRepeater even if
            // it is currently virtualized offscreen.
            DispatcherQueue.TryEnqueue(Microsoft.UI.Dispatching.DispatcherQueuePriority.Low, () =>
            {
                var index = ViewModel.VisibleConfigItems.IndexOf(setting);
                if (index < 0) return;

                var element = StandardSettingsItems.GetOrCreateElement(index) as FrameworkElement;
                StandardSettingsItems.UpdateLayout();

                element?.StartBringIntoView(new BringIntoViewOptions
                {
                    AnimationDesired = true,
                    VerticalAlignmentRatio = 0.0,
                    VerticalOffset = ViewModel.StickyConfigHeaderEnabled
                        ? ConfigStickyHeader?.ActualHeight ?? 0
                        : 0
                });
            });
        }

        private void CategoryHeader_Click(object sender, RoutedEventArgs e)
        {
            if (sender is FrameworkElement { Tag: ConfigCategoryGroup group })
            {
                ViewModel.ToggleConfigCategoryCommand.Execute(group);
            }
        }

        private void NotDetectedGame_Click(object sender, RoutedEventArgs e)
        {
            if (sender is FrameworkElement { Tag: string gameName })
            {
                ViewModel.SelectGameExeCommand.Execute(gameName);
            }
        }

        private void SettingComboBox_Loaded(object sender, RoutedEventArgs e)
        {
            if (sender is ComboBox comboBox)
            {
                BindSettingComboBox(comboBox, comboBox.DataContext as ConfigSetting);
            }
        }

        private void SettingComboBox_Unloaded(object sender, RoutedEventArgs e)
        {
            if (sender is ComboBox comboBox && _settingComboStates.TryGetValue(comboBox, out var state))
            {
                DetachSettingComboBox(state);
            }
        }

        private void SettingComboBox_DataContextChanged(FrameworkElement sender, DataContextChangedEventArgs args)
        {
            if (sender is ComboBox comboBox)
            {
                BindSettingComboBox(comboBox, args.NewValue as ConfigSetting);
            }
        }

        private void SettingComboBox_SelectionChanged(object sender, SelectionChangedEventArgs e)
        {
            if (sender is not ComboBox comboBox) return;
            if (!_settingComboStates.TryGetValue(comboBox, out var state)) return;
            if (state.SuppressSelectionChanged) return;

            var setting = state.CurrentSetting;
            if (setting != null &&
                comboBox.SelectedItem is string newValue &&
                !string.Equals(setting.Value, newValue, StringComparison.Ordinal))
            {
                setting.Value = newValue;
            }
        }

        private void BindSettingComboBox(ComboBox comboBox, ConfigSetting setting)
        {
            var state = _settingComboStates.GetOrCreateValue(comboBox);
            if (ReferenceEquals(state.CurrentSetting, setting))
            {
                // Ensure UI selection matches setting even if reloaded with the same DataContext.
                if (setting != null && !Equals(comboBox.SelectedItem, setting.Value))
                {
                    state.SuppressSelectionChanged = true;
                    try
                    {
                        if (!ReferenceEquals(comboBox.ItemsSource, setting.DisplayOptions))
                            comboBox.ItemsSource = setting.DisplayOptions;
                        comboBox.SelectedItem = setting.Value;
                    }
                    finally
                    {
                        state.SuppressSelectionChanged = false;
                    }
                }
                return;
            }

            DetachSettingComboBox(state);
            state.CurrentSetting = setting;
            state.SuppressSelectionChanged = true;
            try
            {
                comboBox.ItemsSource = setting?.DisplayOptions;
                comboBox.SelectedItem = setting?.Value;
            }
            finally
            {
                state.SuppressSelectionChanged = false;
            }

            if (setting != null)
            {
                state.PropertyChangedHandler = (_, args) =>
                {
                    if (args.PropertyName != nameof(ConfigSetting.Value)) return;

                    void ApplySelection()
                    {
                        if (!ReferenceEquals(state.CurrentSetting, setting)) return;
                        state.SuppressSelectionChanged = true;
                        try
                        {
                            if (!Equals(comboBox.SelectedItem, setting.Value))
                                comboBox.SelectedItem = setting.Value;
                        }
                        finally
                        {
                            state.SuppressSelectionChanged = false;
                        }
                    }

                    if (comboBox.DispatcherQueue != null && !comboBox.DispatcherQueue.HasThreadAccess)
                        comboBox.DispatcherQueue.TryEnqueue(ApplySelection);
                    else
                        ApplySelection();
                };
                setting.PropertyChanged += state.PropertyChangedHandler;
            }
        }

        private static void DetachSettingComboBox(SettingComboBoxState state)
        {
            if (state.CurrentSetting != null && state.PropertyChangedHandler != null)
            {
                state.CurrentSetting.PropertyChanged -= state.PropertyChangedHandler;
            }
            state.CurrentSetting = null;
            state.PropertyChangedHandler = null;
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
            ContentFrame.Content = null;
            ContentFrame.BackStack.Clear();
            GameDetailsBorder.Visibility = Microsoft.UI.Xaml.Visibility.Visible;
            SidebarToggle.Visibility = Microsoft.UI.Xaml.Visibility.Visible;
            UpdateResponsiveLayout();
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
            try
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
            catch (Exception ex)
            {
                System.Diagnostics.Debug.WriteLine($"GameInfoHelp_Click error: {ex.Message}");
            }
        }

        private async void OpenWebLink_Click(object sender, Microsoft.UI.Xaml.RoutedEventArgs e)
        {
            try
            {
                if (sender is not Microsoft.UI.Xaml.Controls.MenuFlyoutItem { Tag: string url } ||
                    !Uri.TryCreate(url, UriKind.Absolute, out var uri) ||
                    (uri.Scheme != Uri.UriSchemeHttp && uri.Scheme != Uri.UriSchemeHttps))
                {
                    return;
                }

                await Windows.System.Launcher.LaunchUriAsync(uri);
            }
            catch (Exception ex)
            {
                System.Diagnostics.Debug.WriteLine($"OpenWebLink_Click error: {ex.Message}");
            }
        }
        
        private void PresetComboBox_SelectionChanged(object sender, SelectionChangedEventArgs e)
        {
            var comboBox = sender as ComboBox;
            if (comboBox?.SelectedItem is string presetName)
            {
                comboBox.SelectedItem = null;
                
                if (presetName == MainViewModel.SavePresetAction)
                {
                    ViewModel.SavePresetCommand.Execute(null);
                }
                else if (presetName == MainViewModel.ManageSavedPresetsAction)
                {
                    ShowSavedPresetLibrary();
                }
                else if (presetName == MainViewModel.ImportPresetAction)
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
            if (!string.IsNullOrEmpty(presetName) &&
                presetName != MainViewModel.SavePresetAction &&
                presetName != MainViewModel.ManageSavedPresetsAction &&
                presetName != MainViewModel.ImportPresetAction)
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
                if (button != null && !string.IsNullOrEmpty(presetName) &&
                    presetName != MainViewModel.SavePresetAction &&
                    presetName != MainViewModel.ManageSavedPresetsAction &&
                    presetName != MainViewModel.ImportPresetAction)
                {
                    var configPath = ViewModel.SelectedGame?.GetConfigPath();
                    if (ViewModel.IsSavedPreset(presetName) ||
                        (configPath != null && ViewModel.ConfigService.IsCustomPreset(configPath, presetName, ViewModel.SelectedGame)))
                    {
                        button.Opacity = 1;
                    }
                }
            }
        }

        private async void ShowSavedPresetLibrary()
        {
            if (ViewModel.SelectedGame == null) return;
            try
            {
                string preferredSourceGameKey = null;
                while (true)
                {
                    var dialog = new SavedPresetLibraryDialog(
                        ViewModel.SelectedGame.Name,
                        ViewModel.SelectedGame.DisplayName,
                        ViewModel.GetAllSavedPresets(),
                        preferredSourceGameKey)
                    {
                        XamlRoot = this.XamlRoot
                    };

                    var result = await dialog.ShowAsync();
                    var selectedPreset = dialog.SelectedPreset;
                    preferredSourceGameKey = dialog.SelectedSourceGameKey;
                    if (result == ContentDialogResult.Primary && selectedPreset != null)
                    {
                        await ViewModel.RestoreSavedPreset(selectedPreset);
                        return;
                    }

                    if (result == ContentDialogResult.Secondary && selectedPreset != null)
                    {
                        await ViewModel.DeleteSavedPreset(selectedPreset);
                        continue;
                    }

                    return;
                }
            }
            catch (Exception ex)
            {
                System.Diagnostics.Debug.WriteLine($"ShowSavedPresetLibrary error: {ex.Message}");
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
            try
            {
                await ViewModel.OpenKeybindsDialog(this.XamlRoot);
            }
            catch (Exception ex)
            {
                System.Diagnostics.Debug.WriteLine($"ConfigureKeybinds_Click error: {ex.Message}");
            }
        }

        private async void ConsoleSettings_Click(object sender, RoutedEventArgs e)
        {
            var game = ViewModel.SelectedGame;
            if (game == null || ViewModel.IsLoading) return;
            try
            {
                var path = Services.GamePathService.GetUE4SSPath(game) ?? game.CachedUE4SSPath;
                var dialog = new ConsoleSettingsDialog(game.Name, game.DisplayName, path) { XamlRoot = XamlRoot };
                await dialog.ShowAsync();
            }
            catch (Exception exception)
            {
                System.Diagnostics.Debug.WriteLine($"Console Settings failed for {game.Name}: {exception.Message}");
                try
                {
                    await new ContentDialog
                    {
                        Title = "Console Settings",
                        Content = exception.Message,
                        CloseButtonText = "OK",
                        XamlRoot = XamlRoot
                    }.ShowAsync();
                }
                catch { }
            }
        }

        private async void SetupWizard_Click(object sender, Microsoft.UI.Xaml.RoutedEventArgs e)
        {
            try
            {
                var (hasDefaults, qualityPresets, otherPresets) = ViewModel.GetWizardPresets();
                var canReset = ViewModel.CanResetToDefaults();
                var hasHdr = ViewModel.HasSetting("HDR");
                var hasDenoiser = ViewModel.HasSetting("Denoiser");
                var denoiserFaq = hasDenoiser ? new Services.FaqService().FindByQuestionContains("denoiser") : null;
                var systemSettings = ViewModel.GetWizardCategorySettings("System");
                var customSettings = ViewModel.GetWizardCategorySettings("U+ Custom");
                var postProcessingSettings = ViewModel.GetWizardCategorySettings("Postprocessing");
                var upscalerSetting = ViewModel.GetWizardSetting("Upscaler");

                if (!hasDefaults && qualityPresets.Count == 0 && otherPresets.Count == 0 && systemSettings.Count == 0 && customSettings.Count == 0 && postProcessingSettings.Count == 0 && upscalerSetting == null)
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
                wizard.ConfigureUpscalerSetting(upscalerSetting);

                if (await wizard.ShowAsync() == ContentDialogResult.Primary)
                {
                    var resetFirst = wizard.GetResetRequested();
                    var presets = wizard.GetSelectedPresets();
                    var overrides = wizard.GetChangedSettings();
                    if (resetFirst || presets.Count > 0 || overrides.Count > 0)
                        ViewModel.ApplyWizardConfiguration(resetFirst, presets, overrides);
                }
            }
            catch (Exception ex)
            {
                System.Diagnostics.Debug.WriteLine($"SetupWizard_Click error: {ex.Message}");
            }
        }

        private async void ConfigHelp_Click(object sender, RoutedEventArgs e)
        {
            try
            {
                var help = new ConfigurationHelpDialog { XamlRoot = this.XamlRoot };
                await help.ShowAsync();
            }
            catch (Exception ex)
            {
                System.Diagnostics.Debug.WriteLine($"ConfigHelp_Click error: {ex.Message}");
            }
        }

        private async void Faq_Click(object sender, Microsoft.UI.Xaml.RoutedEventArgs e)
        {
            try
            {
                var faq = new FaqDialog { XamlRoot = this.XamlRoot };
                await faq.ShowAsync();
            }
            catch (Exception ex)
            {
                System.Diagnostics.Debug.WriteLine($"Faq_Click error: {ex.Message}");
            }
        }

        private void SidebarToggle_Click(object sender, Microsoft.UI.Xaml.RoutedEventArgs e)
        {
            ViewModel.IsGameSidebarVisible = !ViewModel.IsGameSidebarVisible;
            UpdateResponsiveLayout();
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
                SidebarColumn.Width = new GridLength(ViewModel.GameSidebarWidth);
                GameListBorder.Visibility = Visibility.Visible;
                Grid.SetColumn(SidebarToggle, 0);
                SidebarToggle.HorizontalAlignment = HorizontalAlignment.Right;
                SidebarToggle.CornerRadius = new CornerRadius(8, 0, 0, 8);
                SidebarToggleIcon.Glyph = SidebarToggleShrinkGlyph;
                SidebarToggleToolTip.Content = "Hide game sidebar";
            }
            else
            {
                SidebarColumn.Width = new GridLength(0);
                GameListBorder.Visibility = Visibility.Collapsed;
                Grid.SetColumn(SidebarToggle, 1);
                SidebarToggle.HorizontalAlignment = HorizontalAlignment.Left;
                SidebarToggle.CornerRadius = new CornerRadius(0, 8, 8, 0);
                SidebarToggleIcon.Glyph = SidebarToggleGrowGlyph;
                SidebarToggleToolTip.Content = "Show game sidebar";
            }
        }

        private bool _handlingDrop;

        private bool CanReceiveDrop(DragEventArgs args)
        {
            var data = args.DataView;
            return !_handlingDrop && !ViewModel.IsLoading &&
                (data.Contains(StandardDataFormats.StorageItems) || data.Contains(StandardDataFormats.WebLink)
                || (data.Contains(StandardDataFormats.Text) && !args.Handled));
        }

        private void ManualGame_DragOver(object sender, DragEventArgs args)
        {
            if (!CanReceiveDrop(args)) return;
            args.AcceptedOperation = DataPackageOperation.Copy;
            args.DragUIOverride.Caption = "Add game or install Ultra+";
            args.Handled = true;
        }

        private static async Task<Uri> ReadAttachmentAsync(Func<Task<string>> read)
        {
            try { return Services.DiscordArchive.Parse(await read()); }
            catch (Exception ex) when (ex is System.Runtime.InteropServices.COMException
                or IOException or ArgumentException or UnauthorizedAccessException or InvalidOperationException)
            {
                // A virtual format can disappear even though another representation is valid.
                // Avoid logging the signed link.
                System.Diagnostics.Debug.WriteLine($"Unavailable drop format (0x{ex.HResult:X8})");
                return null;
            }
        }

        private static async Task<(string GamePath, Services.DroppedMod Mod)> ReadDropAsync(DataPackageView data)
        {
            // Discord can supply the same attachment as a virtual shortcut, a link and text.
            Uri attachment = null;
            if (data.Contains(StandardDataFormats.WebLink))
                attachment = await ReadAttachmentAsync(async () => (await data.GetWebLinkAsync())?.AbsoluteUri);
            if (attachment == null && data.Contains(StandardDataFormats.Text))
                attachment = await ReadAttachmentAsync(async () => await data.GetTextAsync());

            // Discord may advertise a virtual file that cannot be materialized. Prefer
            // its signed attachment URL before asking Windows to create that file.
            if (attachment != null) return (null, new Services.DroppedMod(null, attachment));
            if (data.Contains(StandardDataFormats.StorageItems))
            {
                var items = await data.GetStorageItemsAsync();
                if (items.Count > 1) throw new InvalidDataException("Drop one game or Ultra+ archive at a time.");
                if (items.Count == 1 && !string.IsNullOrEmpty(items[0].Path))
                {
                    var path = items[0].Path;
                    bool folder = items[0] is Windows.Storage.StorageFolder;
                    if (!folder && Services.ModArchive.HasSupportedExtension(path))
                        return (null, new Services.DroppedMod(path));
                    if (folder || !path.EndsWith(".url", StringComparison.OrdinalIgnoreCase))
                        return (await Task.Run(() => Services.ManualGameFolderResolver.ValidateSelection(path)), null);
                    attachment = await Task.Run(() =>
                    {
                        using var stream = File.OpenRead(path);
                        if (stream.Length > 65536) throw new InvalidDataException("Invalid Internet shortcut.");
                        using var reader = new StreamReader(stream);
                        return Services.DiscordArchive.Parse(reader.ReadToEnd());
                    });
                }
            }

            if (attachment != null) return (null, new Services.DroppedMod(null, attachment));
            if (data.Contains(StandardDataFormats.WebLink) || data.Contains(StandardDataFormats.StorageItems))
                throw new InvalidDataException("Drop the ZIP or 7z attachment from Discord, or download it and drop the local file.");
            return (null, null); // Ordinary text belongs to the search and settings fields.
        }

        private async void ManualGame_Drop(object sender, DragEventArgs args)
        {
            if (!CanReceiveDrop(args)) return;
            args.Handled = true;
            _handlingDrop = true;
            try
            {
                (string GamePath, Services.DroppedMod Mod) drop;
                var deferral = args.GetDeferral();
                try { drop = await ReadDropAsync(args.DataView); }
                finally { deferral.Complete(); }

                if (drop.Mod != null)
                {
                    using var archive = drop.Mod;
                    var target = await ViewModel.ResolveDropTargetAsync(archive);
                    if (target == null) return;
                    if (ContentFrame.Visibility == Visibility.Visible) NavigateBack();
                    if (!ViewModel.Games.Contains(target)) ViewModel.SearchText = "";
                    ViewModel.SelectedGame = target;
                    GamesListView.ScrollIntoView(target);
                    await ViewModel.InstallModAsync(archive);
                }
                else if (drop.GamePath != null)
                {
                    await ViewModel.AddManualGame(drop.GamePath);
                }
            }
            catch (Exception ex)
            {
                await ShowFileErrorAsync("Could not open dropped item", ex);
            }
            finally { _handlingDrop = false; }
        }

        private async Task ShowFileErrorAsync(string title, Exception error)
        {
            if (XamlRoot == null) return;
            try
            {
                await new ContentDialog
                {
                    Title = title,
                    Content = string.IsNullOrWhiteSpace(error.Message) ? $"Error 0x{error.HResult:X8}" : error.Message,
                    CloseButtonText = "OK",
                    XamlRoot = XamlRoot
                }.ShowAsync();
            }
            catch (System.Runtime.InteropServices.COMException ex) when (ex.HResult == unchecked((int)0x80000019))
            {
                // An update or startup notice already owns the window. Opening another
                // ContentDialog from an async event handler would terminate the app.
                System.Diagnostics.Debug.WriteLine($"{title} while another dialog was open (0x{error.HResult:X8})");
            }
        }

        private async Task OpenFolderAsync(string path)
        {
            try
            {
                // Let the shell use the registered folder handler, including Directory Opus.
                System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo(Path.GetFullPath(path))
                {
                    UseShellExecute = true
                })?.Dispose();
            }
            catch (Exception ex) when (ex is Win32Exception or InvalidOperationException or IOException or UnauthorizedAccessException)
            {
                await ShowFileErrorAsync("Could not open folder", ex);
            }
        }

        private async void OpenGameFolder_Click(object sender, Microsoft.UI.Xaml.RoutedEventArgs e)
        {
            if (ViewModel.SelectedGame?.Path != null && System.IO.Directory.Exists(ViewModel.SelectedGame.Path))
            {
                await OpenFolderAsync(ViewModel.SelectedGame.Path);
            }
        }

        private async void OpenUE4SSFolder_Click(object sender, Microsoft.UI.Xaml.RoutedEventArgs e)
        {
            if (ViewModel.SelectedGame == null) return;

            // Resolved the same way the app decides UE4SS is installed, rather than assuming the
            // folder sits beside the executable.
            var ue4ssPath = Services.GamePathService.GetUE4SSPath(ViewModel.SelectedGame)
                            ?? ViewModel.SelectedGame.CachedUE4SSPath;

            if (!string.IsNullOrEmpty(ue4ssPath) && System.IO.Directory.Exists(ue4ssPath))
            {
                await OpenFolderAsync(ue4ssPath);
            }
        }

        private async void CopyUE4SSLog_Click(object sender, Microsoft.UI.Xaml.RoutedEventArgs e)
        {
            var game = ViewModel.SelectedGame;
            if (game == null) return;

            var logPath = Services.GamePathService.FindUE4SSLogPath(game);
            if (logPath == null)
            {
                await ShowCopyUE4SSLogFailureAsync(
                    "No UE4SS log was found for this game. UE4SS writes its log the first time the " +
                    "game runs, so launch the game once and try again.");
                return;
            }

            try
            {
                // Read off the UI thread: a log from a long session can be several megabytes.
                var logContent = await Task.Run(() => Services.GamePathService.ReadSharedLogText(logPath));

                var dataPackage = new DataPackage();
                dataPackage.SetText(logContent);
                Clipboard.SetContent(dataPackage);

                // Without a flush the clipboard still belongs to this process, so the log would be
                // lost if the app closed before the user pasted it.
                Clipboard.Flush();
            }
            catch (Exception ex)
            {
                System.Diagnostics.Debug.WriteLine($"Copy UE4SS log failed for {logPath}: {ex.Message}");
                await ShowCopyUE4SSLogFailureAsync($"Could not copy the UE4SS log:\n\n{ex.Message}");
            }
        }

        private async Task ShowCopyUE4SSLogFailureAsync(string message)
        {
            if (XamlRoot == null) return;

            var dialog = new ContentDialog
            {
                Title = "Copy UE4SS Log",
                Content = message,
                CloseButtonText = "OK",
                XamlRoot = XamlRoot
            };
            await dialog.ShowAsync();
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

        private async void CaptureFullScreenshot_Click(object sender, Microsoft.UI.Xaml.RoutedEventArgs e)
        {
            var previousCacheLength = StandardSettingsItems?.VerticalCacheLength ?? 2.0;
            try
            {
                if (StandardSettingsItems != null)
                {
                    // Temporarily expand realization cache so offscreen virtualized rows render in full captures.
                    StandardSettingsItems.VerticalCacheLength = 200.0;
                    StandardSettingsItems.UpdateLayout();
                    await Task.Delay(50);
                }

                await ViewModel.CaptureFullConfigScreenshotAsync(ConfigSection);
            }
            catch (Exception ex)
            {
                System.Diagnostics.Debug.WriteLine($"CaptureFullScreenshot_Click error: {ex.Message}");
            }
            finally
            {
                if (StandardSettingsItems != null)
                {
                    StandardSettingsItems.VerticalCacheLength = previousCacheLength;
                }
            }
        }

        private void CaptureCompactScreenshot_Click(object sender, Microsoft.UI.Xaml.RoutedEventArgs e)
        {
            ViewModel.CaptureCompactConfigScreenshotCommand.Execute(null);
        }

        private async void SharePreset_Click(object sender, Microsoft.UI.Xaml.RoutedEventArgs e)
        {
            try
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
                    Clipboard.Flush();
                }
            }
            catch (Exception ex)
            {
                System.Diagnostics.Debug.WriteLine($"SharePreset_Click error: {ex.Message}");
            }
        }

        private async void ImportPreset_Click(object sender, Microsoft.UI.Xaml.RoutedEventArgs e)
        {
            try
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
            catch (Exception ex)
            {
                System.Diagnostics.Debug.WriteLine($"ImportPreset_Click error: {ex.Message}");
            }
        }

        /// <summary>
        /// Rebuilds the note's inlines from its markdown links. RichTextBlock.Inlines cannot be
        /// bound, so the paragraph is repopulated whenever the selected game changes.
        /// </summary>
        private void UpdateGameNote()
        {
            if (GameNoteParagraph == null) return;

            GameNoteParagraph.Inlines.Clear();

            var note = ViewModel.SelectedGame?.Config?.note;
            if (string.IsNullOrWhiteSpace(note)) return;

            foreach (var segment in Services.MarkdownLinkParser.Parse(note))
            {
                if (!segment.IsLink)
                {
                    GameNoteParagraph.Inlines.Add(new Run { Text = segment.Text });
                    continue;
                }

                var link = new Hyperlink { NavigateUri = new Uri(segment.LinkUrl) };
                link.Inlines.Add(new Run { Text = segment.Text });
                GameNoteParagraph.Inlines.Add(link);
            }
        }

        private void GameListToolbar_SizeChanged(object sender, SizeChangedEventArgs e)
        {
            UpdateGameListToolbarCaptions(e.NewSize.Width);
        }

        /// <summary>
        /// Button captions cannot shrink continuously the way the pane's spacing and artwork do, so
        /// they are kept only while the toolbar still measures narrow enough to hold them. Measuring
        /// rather than testing a width breakpoint keeps this correct at every app font size.
        /// </summary>
        private void UpdateGameListToolbarCaptions(double availableWidth)
        {
            if (GameListToolbar == null || availableWidth <= 0) return;

            // Restore the captions first so the measurement reflects them rather than the
            // already-collapsed state, otherwise they could never come back as the pane widens.
            RefreshGamesLabel.Visibility = Visibility.Visible;
            CheckForUpdatesLabel.Visibility = Visibility.Visible;
            GameListToolbar.Measure(new Windows.Foundation.Size(
                double.PositiveInfinity,
                double.PositiveInfinity));

            var captionVisibility = GameListToolbar.DesiredSize.Width <= availableWidth
                ? Visibility.Visible
                : Visibility.Collapsed;
            RefreshGamesLabel.Visibility = captionVisibility;
            CheckForUpdatesLabel.Visibility = captionVisibility;

            // The unconstrained measure above left a desired size that does not match the real
            // constraint, so let the next pass measure the toolbar properly.
            GameListToolbar.InvalidateMeasure();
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

            var overflowHelp = width < 600;
            ConfigHelpButton.Visibility = overflowHelp ? Visibility.Collapsed : Visibility.Visible;
            OverflowHelpItem.Visibility = overflowHelp ? Visibility.Visible : Visibility.Collapsed;
            var availableActionWidth = width;
            if (!overflowHelp)
            {
                ConfigHelpButton.Measure(new Windows.Foundation.Size(double.PositiveInfinity, double.PositiveInfinity));
                availableActionWidth -= ConfigHelpButton.DesiredSize.Width;
            }

            // Preserve the actions for as long as possible: the title is hidden first, then
            // lower-priority actions progressively move into the overflow menu.
            var overflowRestoreDefaults = true;
            var overflowShare = availableActionWidth < 600;
            var overflowKeybinds = hasKeybinds;
            var overflowFaq = true;
            var overflowShow = availableActionWidth < 480;
            var overflowSetupWizard = availableActionWidth < 360;

            RestoreDefaultsButton.Visibility = overflowRestoreDefaults ? Visibility.Collapsed : Visibility.Visible;
            ConfigShareButton.Visibility = overflowShare ? Visibility.Collapsed : Visibility.Visible;
            ConfigureKeybindsButton.Visibility = hasKeybinds && !overflowKeybinds ? Visibility.Visible : Visibility.Collapsed;
            ConfigFaqButton.Visibility = overflowFaq ? Visibility.Collapsed : Visibility.Visible;
            ConfigShowButton.Visibility = overflowShow ? Visibility.Collapsed : Visibility.Visible;
            SetupWizardButton.Visibility = overflowSetupWizard ? Visibility.Collapsed : Visibility.Visible;

            OverflowRestoreDefaultsItem.Visibility = overflowRestoreDefaults ? Visibility.Visible : Visibility.Collapsed;
            OverflowShareItem.Visibility = overflowShare ? Visibility.Visible : Visibility.Collapsed;
            // Keybind availability is bound to the view model, not the toolbar width.
            // Writing Visibility here would replace that binding and leave it stale on game switches.
            OverflowFaqItem.Visibility = overflowFaq ? Visibility.Visible : Visibility.Collapsed;
            OverflowShowItem.Visibility = overflowShow ? Visibility.Visible : Visibility.Collapsed;
            OverflowSetupWizardItem.Visibility = overflowSetupWizard ? Visibility.Visible : Visibility.Collapsed;

            var hasOverflowItems = overflowRestoreDefaults || overflowShare || overflowKeybinds
                || overflowFaq || overflowShow || overflowSetupWizard || overflowHelp;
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
            try
            {
                var tablePath = Services.UpdateService.GetLocalGamesTablePath();

                if (!_hasDownloadedStatusTable)
                {
                    if (await ViewModel.UpdateService.UpdateGamesTable())
                        _hasDownloadedStatusTable = true;
                }

                if (!File.Exists(tablePath))
                {
                    var errorDialog = new ContentDialog
                    {
                        Title = "Download Failed",
                        Content = "Failed to download the supported games status table. Please check your internet connection and try again.",
                        CloseButtonText = "OK",
                        XamlRoot = this.XamlRoot
                    };
                    await errorDialog.ShowAsync();
                    return;
                }

                var html = await File.ReadAllTextAsync(tablePath);
                var entries = Services.GamesTableParser.Parse(html);
                await GamesStatusDialog.ShowAsync(entries, this.XamlRoot);
            }
            catch (Exception ex)
            {
                System.Diagnostics.Debug.WriteLine($"ShowStatusTable_Click error: {ex.Message}");
            }
        }
        
        private async void ShowPathIssues_Click(object sender, Microsoft.UI.Xaml.RoutedEventArgs e)
        {
            try
            {
                await ViewModel.ShowPathIssuesDialogAsync();
            }
            catch (Exception ex)
            {
                System.Diagnostics.Debug.WriteLine($"ShowPathIssues_Click error: {ex.Message}");
            }
        }
    }
}