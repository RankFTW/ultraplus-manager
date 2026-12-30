using System;
using System.IO;
using System.Runtime.InteropServices;
using Microsoft.UI.Windowing;
using Microsoft.UI.Xaml;
using UltraPlusModManager.Models;
using UltraPlusModManager.Services;
using UltraPlusModManager.ViewModels;
using Windows.Graphics;
using WinRT.Interop;

namespace UltraPlusModManager.Views
{
    public sealed partial class MainWindow : Window
    {
        private const int HOTKEY_ID = 9000;
        private const int WM_HOTKEY = 0x0312;

        [DllImport("user32.dll")]
        private static extern bool RegisterHotKey(IntPtr hWnd, int id, uint fsModifiers, uint vk);

        [DllImport("user32.dll")]
        private static extern bool UnregisterHotKey(IntPtr hWnd, int id);

        [DllImport("comctl32.dll")]
        private static extern bool SetWindowSubclass(IntPtr hWnd, SUBCLASSPROC pfnSubclass, IntPtr uIdSubclass, IntPtr dwRefData);

        [DllImport("comctl32.dll")]
        private static extern bool RemoveWindowSubclass(IntPtr hWnd, SUBCLASSPROC pfnSubclass, IntPtr uIdSubclass);

        private delegate IntPtr SUBCLASSPROC(IntPtr hWnd, uint uMsg, IntPtr wParam, IntPtr lParam, IntPtr uIdSubclass, IntPtr dwRefData);

        [DllImport("comctl32.dll")]
        private static extern IntPtr DefSubclassProc(IntPtr hWnd, uint uMsg, IntPtr wParam, IntPtr lParam);

        private readonly DataPersistenceService _dataService = new();
        private SUBCLASSPROC _subclassProc;
        private IntPtr _hwnd;
        private bool _isSubclassed;
        private bool _hasBeenDeactivated;
        private readonly PresetHotkeyService _presetHotkeys;
        public static string PresetHotkeyStatus => _instance?._presetHotkeyStatus;
        private string _presetHotkeyStatus;
        public static string AssignPresetHotkey(SavedGamePreset preset, uint modifiers, uint key) =>
            _instance?._presetHotkeys.Assign(preset, modifiers, key) ?? (_instance == null ? "Main window unavailable." : null);
        public static void RefreshPresetHotkeys()
        {
            if (_instance != null) _instance._presetHotkeyStatus = _instance._presetHotkeys.Refresh();
        }
        public static void SuspendPresetHotkeys(bool suspended)
        {
            if (_instance != null)
                _instance._presetHotkeyStatus = _instance._presetHotkeys.SetSuspended(suspended);
        }
        private static MainWindow _instance;

        public MainWindow()
        {
            _instance = this;
            this.InitializeComponent();

            _hwnd = WindowNative.GetWindowHandle(this);
            _subclassProc = HotkeySubclassCallback;
            _isSubclassed = SetWindowSubclass(_hwnd, _subclassProc, IntPtr.Zero, IntPtr.Zero);
            RegisterHotkeyIfEnabled();
            _presetHotkeys = new PresetHotkeyService(_hwnd);
            RefreshPresetHotkeys();

            var mainPage = new MainPage
            {
                RequestedTheme = ElementTheme.Dark
            };
            this.Content = mainPage;

            this.Activated += MainWindow_Activated;
            this.Closed += MainWindow_Closed;

            this.ExtendsContentIntoTitleBar = false;

            try
            {
                var iconPath = Path.Combine(AppContext.BaseDirectory, "Assets", "Icon", "U_LOGO_3.ico");
                if (File.Exists(iconPath))
                    this.AppWindow.SetIcon(iconPath);

                var titleBar = this.AppWindow.TitleBar;
                titleBar.ForegroundColor = Windows.UI.Color.FromArgb(255, 255, 255, 255);
                titleBar.BackgroundColor = Windows.UI.Color.FromArgb(255, 32, 32, 32);
                titleBar.ButtonForegroundColor = Windows.UI.Color.FromArgb(255, 255, 255, 255);
                titleBar.ButtonBackgroundColor = Windows.UI.Color.FromArgb(255, 32, 32, 32);
                titleBar.ButtonHoverBackgroundColor = Windows.UI.Color.FromArgb(255, 64, 64, 64);
                titleBar.ButtonPressedBackgroundColor = Windows.UI.Color.FromArgb(255, 96, 96, 96);

                RestoreWindowBounds();
            }
            catch
            {
                // Continue without window customization if AppWindow operations fail
            }
        }

        private void RestoreWindowBounds()
        {
            var savedBounds = _dataService.LoadData<WindowBounds>("window_bounds.json");
            if (savedBounds.Width >= 400 && savedBounds.Height >= 300)
            {
                var clamped = ClampToVisibleDisplayArea(savedBounds);
                this.AppWindow.MoveAndResize(clamped);
                return;
            }

            var displayArea = DisplayArea.GetFromWindowId(this.AppWindow.Id, DisplayAreaFallback.Primary);
            var workArea = displayArea.WorkArea;
            var width = Math.Max(800, (int)(workArea.Width * 0.45));
            var height = Math.Max(600, (int)(workArea.Height * 0.8));
            this.AppWindow.Resize(new SizeInt32(width, height));
        }

        internal static RectInt32 ClampToVisibleDisplayArea(WindowBounds bounds)
        {
            var requested = new RectInt32(bounds.X, bounds.Y, Math.Max(400, bounds.Width), Math.Max(300, bounds.Height));
            var area = DisplayArea.GetFromRect(requested, DisplayAreaFallback.Primary)
                ?? DisplayArea.Primary;
            var work = area.WorkArea;

            var width = Math.Min(requested.Width, work.Width);
            var height = Math.Min(requested.Height, work.Height);
            var x = Math.Clamp(requested.X, work.X, Math.Max(work.X, work.X + work.Width - width));
            var y = Math.Clamp(requested.Y, work.Y, Math.Max(work.Y, work.Y + work.Height - height));
            return new RectInt32(x, y, width, height);
        }

        private void RegisterHotkeyIfEnabled()
        {
            var preferences = _dataService.LoadData<UserPreferences>("preferences.json");
            if (preferences.OverlayHotkeyEnabled)
            {
                RegisterHotKey(_hwnd, HOTKEY_ID, preferences.OverlayHotkeyModifiers, preferences.OverlayHotkeyKey);
            }
        }

        public static void UpdateHotkey()
        {
            _instance?.UpdateHotkeyInternal();
        }

        public void ReloadMainPage(bool reopenSettings)
        {
            if (Content is MainPage currentPage)
                App.SharedViewModel = currentPage.ViewModel;

            var replacementPage = new MainPage
            {
                RequestedTheme = ElementTheme.Dark
            };
            Content = replacementPage;

            if (reopenSettings)
                replacementPage.NavigateToSettings();
        }

        private void UpdateHotkeyInternal()
        {
            _presetHotkeys.Dispose();
            UnregisterHotKey(_hwnd, HOTKEY_ID);
            RegisterHotkeyIfEnabled();
            RefreshPresetHotkeys();
        }

        private void MainWindow_Closed(object sender, WindowEventArgs e)
        {
            this.Activated -= MainWindow_Activated;
            this.Closed -= MainWindow_Closed;
            var vm = (this.Content as MainPage)?.ViewModel;
            vm?.StopStatusTimer();
            vm?.StopBackgroundUpdateChecks();
            UnregisterHotKey(_hwnd, HOTKEY_ID);
            SaveWindowBounds();
            _presetHotkeys.Dispose();
            if (_isSubclassed && _hwnd != IntPtr.Zero)
            {
                RemoveWindowSubclass(_hwnd, _subclassProc, IntPtr.Zero);
                _isSubclassed = false;
            }
            OverlayWindow.CloseInstance();
            ConfigTableWindow.CloseInstance();
            if (ReferenceEquals(_instance, this))
                _instance = null;
        }

        private IntPtr HotkeySubclassCallback(IntPtr hWnd, uint uMsg, IntPtr wParam, IntPtr lParam, IntPtr uIdSubclass, IntPtr dwRefData)
        {
            try
            {
                if (uMsg == WM_HOTKEY)
                {
                    var id = wParam.ToInt32();
                    if (id == HOTKEY_ID)
                    {
                        if (this.Content is MainPage mainPage && mainPage.ViewModel != null)
                        {
                            mainPage.ViewModel.SelectRunningGame();
                            OverlayWindow.ShowOrCreate(mainPage.ViewModel);
                        }
                        return IntPtr.Zero;
                    }

                    if (_presetHotkeys.IsRegisteredHotkey(id) && Content is MainPage page && page.ViewModel != null)
                    {
                        _ = _presetHotkeys.HandleAsync(id, page.ViewModel.ApplyPresetHotkey);
                        return IntPtr.Zero;
                    }
                }
            }
            catch (Exception ex)
            {
                System.Diagnostics.Debug.WriteLine($"HotkeySubclassCallback error: {ex.Message}");
            }
            return DefSubclassProc(hWnd, uMsg, wParam, lParam);
        }

        private void MainWindow_Activated(object sender, WindowActivatedEventArgs e)
        {
            try
            {
                var mainPage = this.Content as MainPage;
                var viewModel = mainPage?.ViewModel;

                if (e.WindowActivationState == WindowActivationState.Deactivated)
                {
                    _hasBeenDeactivated = true;
                    return;
                }

                // Skip redundant config refresh on initial launch activation — RefreshGamesAsync handles startup load.
                if (_hasBeenDeactivated)
                {
                    viewModel?.RefreshConfigCommand?.Execute(null);
                    viewModel?.StartStatusTimer();
                    viewModel?.RefreshManifestsOnFocusIfStale();
                }
            }
            catch (COMException)
            {
                // Window is closed, ignore activation events
            }
        }

        private void SaveWindowBounds()
        {
            try
            {
                if (this.AppWindow.Presenter is OverlappedPresenter presenter &&
                    (presenter.State == OverlappedPresenterState.Minimized ||
                     presenter.State == OverlappedPresenterState.Maximized))
                {
                    return;
                }

                var bounds = this.AppWindow.Position;
                var size = this.AppWindow.Size;

                if (bounds.X <= -32000 || bounds.Y <= -32000) return;

                var windowBounds = new WindowBounds
                {
                    X = bounds.X,
                    Y = bounds.Y,
                    Width = Math.Max(400, size.Width),
                    Height = Math.Max(300, size.Height)
                };
                _dataService.SaveData("window_bounds.json", windowBounds);
            }
            catch
            {
                // Ignore save errors
            }
        }
    }
}
