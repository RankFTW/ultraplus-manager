using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using UltraPlusModManager.ViewModels;
using UltraPlusModManager.Models;
using Microsoft.UI.Windowing;
using System;
using System.Runtime.InteropServices;
using WinRT.Interop;
using Microsoft.UI.Composition.SystemBackdrops;
using Microsoft.UI.Xaml.Media;
using WinRT;

namespace UltraPlusModManager.Views
{
    public sealed partial class OverlayWindow : Window
    {
        private static OverlayWindow _instance;
        private static MainViewModel _sharedViewModel;
        
        private const int HOTKEY_ID = 9000;
        private const uint MOD_CONTROL = 0x0002;
        private const uint MOD_SHIFT = 0x0004;
        private const uint VK_F12 = 0x7B;

        [DllImport("user32.dll")]
        private static extern bool ShowWindow(IntPtr hWnd, int nCmdShow);

        [DllImport("user32.dll")]
        private static extern bool SetForegroundWindow(IntPtr hWnd);
        
        [DllImport("user32.dll")]
        private static extern bool BringWindowToTop(IntPtr hWnd);
        
        [DllImport("user32.dll")]
        private static extern bool SetFocus(IntPtr hWnd);

        private const int SW_HIDE = 0;
        private const int SW_SHOW = 5;

        [DllImport("dwmapi.dll")]
        private static extern int DwmSetWindowAttribute(IntPtr hwnd, int attr, ref int attrValue, int attrSize);

        private const int DWMWA_USE_IMMERSIVE_DARK_MODE = 20;
        private const int DWMWA_SYSTEMBACKDROP_TYPE = 38;
        private const int DWMWA_MICA_EFFECT = 1029;

        [DllImport("user32.dll")]
        private static extern bool RegisterHotKey(IntPtr hWnd, int id, uint fsModifiers, uint vk);

        [DllImport("user32.dll")]
        private static extern bool UnregisterHotKey(IntPtr hWnd, int id);

        private DesktopAcrylicController _acrylicController;

        public MainViewModel ViewModel { get; }

        public OverlayWindow(MainViewModel viewModel)
        {
            _instance = this;
            _sharedViewModel = viewModel;
            ViewModel = viewModel;
            InitializeComponent();
            
            if (DesktopAcrylicController.IsSupported())
            {
                _acrylicController = new DesktopAcrylicController();
                _acrylicController.TintOpacity = 0.8f;
                _acrylicController.LuminosityOpacity = 0.0f;
                _acrylicController.SetSystemBackdropConfiguration(new SystemBackdropConfiguration
                {
                    IsInputActive = true
                });
                _acrylicController.AddSystemBackdropTarget(this.As<Microsoft.UI.Composition.ICompositionSupportsSystemBackdrop>());
            }
            
            Closed += OverlayWindow_Closed;
            
            var displayArea = DisplayArea.Primary.WorkArea;
            AppWindow.MoveAndResize(new Windows.Graphics.RectInt32(
                displayArea.Width - 450, (int)(displayArea.Height*0.15), 450, (int)(displayArea.Height*0.7)));
            
            var presenter = AppWindow.Presenter as OverlappedPresenter;
            if (presenter != null)
            {
                presenter.IsAlwaysOnTop = true;
            }
            
            ExtendsContentIntoTitleBar = true;
            SetTitleBar(null);
        }

        private void OverlayWindow_Closed(object sender, WindowEventArgs args)
        {
            _acrylicController?.Dispose();
            _instance = null;
        }

        internal void ToggleVisibility()
        {
            var hwnd = WindowNative.GetWindowHandle(this);
            ShowWindow(hwnd, Visible ? SW_HIDE : SW_SHOW);
        }
        
        public static void ShowOrCreate(MainViewModel viewModel)
        {
            if (_instance == null)
            {
                _instance = new OverlayWindow(viewModel);
                var hwnd = WindowNative.GetWindowHandle(_instance);
                _instance.Activate();
                BringWindowToTop(hwnd);
                SetForegroundWindow(hwnd);
                SetFocus(hwnd);
            }
            else
            {
                var hwnd = WindowNative.GetWindowHandle(_instance);
                if (_instance.Visible)
                {
                    _instance.ToggleVisibility();
                }
                else
                {
                    _instance.ToggleVisibility();
                    BringWindowToTop(hwnd);
                    SetForegroundWindow(hwnd);
                    SetFocus(hwnd);
                    _instance.Activate();
                }
            }
        }
        
        public static void CloseInstance()
        {
            _instance?.Close();
            _instance = null;
        }

        private void PresetComboBox_SelectionChanged(object sender, SelectionChangedEventArgs e)
        {
            if (e.AddedItems.Count > 0 && e.AddedItems[0] is string preset)
            {
                if (!preset.StartsWith("💾") && !preset.StartsWith("📤") && !preset.StartsWith("📥"))
                {
                    ViewModel.ApplyPreset(preset);
                }
                ((ComboBox)sender).SelectedIndex = -1;
            }
        }
    }
}
