using Microsoft.UI.Xaml;
using System;
using System.IO;
using UltraPlusModManager.Models;
using UltraPlusModManager.Services;

namespace UltraPlusModManager.Views
{
    public sealed partial class ConfigTableWindow : Window
    {
        private readonly DataPersistenceService _dataService;
        private const string BoundsKey = "config_table_window_bounds.json";
        private static ConfigTableWindow _instance;

        public ConfigTableWindow()
        {
            InitializeComponent();
            _dataService = new DataPersistenceService();
            
            Title = "Configuration Table";
            
            AppWindow.SetIcon("Assets/Icon/U_LOGO_3.ico");
            
            var titleBar = AppWindow.TitleBar;
            titleBar.ForegroundColor = Windows.UI.Color.FromArgb(255, 255, 255, 255);
            titleBar.BackgroundColor = Windows.UI.Color.FromArgb(255, 32, 32, 32);
            titleBar.ButtonForegroundColor = Windows.UI.Color.FromArgb(255, 255, 255, 255);
            titleBar.ButtonBackgroundColor = Windows.UI.Color.FromArgb(255, 32, 32, 32);
            titleBar.ButtonHoverBackgroundColor = Windows.UI.Color.FromArgb(255, 64, 64, 64);
            titleBar.ButtonPressedBackgroundColor = Windows.UI.Color.FromArgb(255, 96, 96, 96);
            
            LoadWindowBounds();
            
            Closed += OnClosed;
        }

        public static ConfigTableWindow GetOrCreate()
        {
            if (_instance == null)
            {
                _instance = new ConfigTableWindow();
            }
            return _instance;
        }

        public async void LoadHtml(string html)
        {
            try
            {
                if (WebView.CoreWebView2 != null)
                {
                    WebView.NavigateToString(html);
                }
                else
                {
                    var dataFolder = Path.Combine(Path.GetTempPath(), "UltraPlusWebView2");
                    var env = await Microsoft.Web.WebView2.Core.CoreWebView2Environment.CreateWithOptionsAsync(null, dataFolder, new Microsoft.Web.WebView2.Core.CoreWebView2EnvironmentOptions());
                    await WebView.EnsureCoreWebView2Async(env);
                    WebView.NavigateToString(html);
                }
            }
            catch (Exception ex)
            {
                System.Diagnostics.Debug.WriteLine($"WebView2 error: {ex.Message}");
            }
        }

        private void LoadWindowBounds()
        {
            try
            {
                var bounds = _dataService.LoadData<WindowBounds>(BoundsKey);
                if (bounds.Width > 0 && bounds.Height > 0)
                {
                    AppWindow.MoveAndResize(new Windows.Graphics.RectInt32(bounds.X, bounds.Y, bounds.Width, bounds.Height));
                }
                else
                {
                    AppWindow.Resize(new Windows.Graphics.SizeInt32(1200, 900));
                }
            }
            catch
            {
                AppWindow.Resize(new Windows.Graphics.SizeInt32(1200, 900));
            }
        }

        private void OnClosed(object sender, WindowEventArgs args)
        {
            try
            {
                var position = AppWindow.Position;
                var size = AppWindow.Size;
                var bounds = new WindowBounds
                {
                    X = position.X,
                    Y = position.Y,
                    Width = size.Width,
                    Height = size.Height
                };
                _dataService.SaveData(BoundsKey, bounds);
            }
            catch (Exception ex)
            {
                System.Diagnostics.Debug.WriteLine($"Failed to save window bounds: {ex.Message}");
            }
            _instance = null;
        }

        private void CloseButton_Click(object sender, RoutedEventArgs e)
        {
            Close();
        }
    }
}
