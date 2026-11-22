using System;
using Microsoft.UI.Xaml;
using UltraPlusModManager.Models;
using UltraPlusModManager.Services;
using UltraPlusModManager.ViewModels;
using System.Runtime.InteropServices;
using WinRT.Interop;

namespace UltraPlusModManager.Views
{
    public sealed partial class MainWindow : Window
    {
        private const int HOTKEY_ID = 9000;
        private const uint MOD_CONTROL = 0x0002;
        private const uint MOD_SHIFT = 0x0004;
        private const uint VK_F12 = 0x7B;
        private const int WM_HOTKEY = 0x0312;
        
        [DllImport("user32.dll")]
        private static extern bool RegisterHotKey(IntPtr hWnd, int id, uint fsModifiers, uint vk);
        
        [DllImport("user32.dll")]
        private static extern bool UnregisterHotKey(IntPtr hWnd, int id);
        
        [DllImport("comctl32.dll")]
        private static extern bool SetWindowSubclass(IntPtr hWnd, SUBCLASSPROC pfnSubclass, IntPtr uIdSubclass, IntPtr dwRefData);
        
        private delegate IntPtr SUBCLASSPROC(IntPtr hWnd, uint uMsg, IntPtr wParam, IntPtr lParam, IntPtr uIdSubclass, IntPtr dwRefData);
        
        [DllImport("comctl32.dll")]
        private static extern IntPtr DefSubclassProc(IntPtr hWnd, uint uMsg, IntPtr wParam, IntPtr lParam);
        
        private readonly DataPersistenceService _dataService = new();
        private SUBCLASSPROC _subclassProc;
        private IntPtr _hwnd;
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
            SetWindowSubclass(_hwnd, _subclassProc, IntPtr.Zero, IntPtr.Zero);
            RegisterHotkeyIfEnabled();
            _presetHotkeys = new PresetHotkeyService(_hwnd);
            RefreshPresetHotkeys();
            
            // Force dark theme for entire application
            // Application.Current.RequestedTheme = ApplicationTheme.Dark;
            
            this.Content = new MainPage();
            
            // Handle window activation for config refresh
            this.Activated += MainWindow_Activated;
            this.Closed += MainWindow_Closed;
            
            // Force system titlebar
            this.ExtendsContentIntoTitleBar = false;
            
            try
            {
                // Set window icon
                this.AppWindow.SetIcon("Assets/Icon/U_LOGO_3.ico");
                
                // Apply dark theme to titlebar
                var titleBar = this.AppWindow.TitleBar;
                titleBar.ForegroundColor = Windows.UI.Color.FromArgb(255, 255, 255, 255);
                titleBar.BackgroundColor = Windows.UI.Color.FromArgb(255, 32, 32, 32);
                titleBar.ButtonForegroundColor = Windows.UI.Color.FromArgb(255, 255, 255, 255);
                titleBar.ButtonBackgroundColor = Windows.UI.Color.FromArgb(255, 32, 32, 32);
                titleBar.ButtonHoverBackgroundColor = Windows.UI.Color.FromArgb(255, 64, 64, 64);
                titleBar.ButtonPressedBackgroundColor = Windows.UI.Color.FromArgb(255, 96, 96, 96);
                
                // Restore saved window bounds or use defaults
                var savedBounds = _dataService.LoadData<WindowBounds>("window_bounds.json");
                
                if (savedBounds.Width > 0 && savedBounds.Height > 0)
                {
                    this.AppWindow.MoveAndResize(new Windows.Graphics.RectInt32(savedBounds.X, savedBounds.Y, savedBounds.Width, savedBounds.Height));
                }
                else
                {
                    var displayArea = Microsoft.UI.Windowing.DisplayArea.GetFromWindowId(this.AppWindow.Id, Microsoft.UI.Windowing.DisplayAreaFallback.Primary);
                    var workArea = displayArea.WorkArea;
                    var width = (int)(workArea.Width * 0.4);
                    var height = (int)(workArea.Height * 0.8);
                    this.AppWindow.Resize(new Windows.Graphics.SizeInt32(width, height));
                }
            }
            catch
            {
                // Continue without window customization if AppWindow operations fail
            }
        }
        
        private void RegisterHotkeyIfEnabled()
        {
            var preferences = _dataService.LoadData<Models.UserPreferences>("preferences.json");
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

            var replacementPage = new MainPage();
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
            (this.Content as MainPage)?.ViewModel?.StopStatusTimer();
            UnregisterHotKey(_hwnd, HOTKEY_ID);
            SaveWindowBounds();
            _presetHotkeys.Dispose();
            OverlayWindow.CloseInstance();
        }
        
        private IntPtr HotkeySubclassCallback(IntPtr hWnd, uint uMsg, IntPtr wParam, IntPtr lParam, IntPtr uIdSubclass, IntPtr dwRefData)
        {
            if (uMsg == WM_HOTKEY && wParam.ToInt32() == HOTKEY_ID)
            {
                var mainPage = this.Content as MainPage;
                mainPage?.ViewModel?.SelectRunningGame();
                OverlayWindow.ShowOrCreate(mainPage?.ViewModel);
                return IntPtr.Zero;
            }
            if (uMsg == WM_HOTKEY && Content is MainPage page)
            {
                _ = _presetHotkeys.HandleAsync(wParam.ToInt32(), page.ViewModel.ApplyPresetHotkey);
                return IntPtr.Zero;
            }
            return DefSubclassProc(hWnd, uMsg, wParam, lParam);
        }
        
        private void MainWindow_Activated(object sender, WindowActivatedEventArgs e)
        {
            try
            {
                var mainPage = this.Content as MainPage;
                var viewModel = mainPage?.ViewModel;
                
                if (e.WindowActivationState != WindowActivationState.Deactivated)
                {
                    viewModel?.RefreshConfigCommand?.Execute(null);
                    viewModel?.StartStatusTimer();
                }
                else
                {
                    // Keep detecting extensions while the user is playing the game.
                    // The status timer is stopped when the window closes, not on focus loss.
                    SaveWindowBounds();
                }
            }
            catch (System.Runtime.InteropServices.COMException)
            {
                // Window is closed, ignore activation events
            }
        }
        
        private void SaveWindowBounds()
        {
            try
            {
                var bounds = this.AppWindow.Position;
                var size = this.AppWindow.Size;
                
                // Don't save if window is minimized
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