using System;
using System.Collections.Generic;
using System.IO;
using Microsoft.UI.Windowing;
using Microsoft.UI.Xaml;
using UltraPlusModManager.Models;
using UltraPlusModManager.Services;
using Windows.Graphics;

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

            Title = "Configuration Performance Costs";

            try
            {
                var iconPath = Path.Combine(AppContext.BaseDirectory, "Assets", "Icon", "U_LOGO_3.ico");
                if (File.Exists(iconPath))
                    AppWindow.SetIcon(iconPath);

                var titleBar = AppWindow.TitleBar;
                titleBar.ForegroundColor = Windows.UI.Color.FromArgb(255, 255, 255, 255);
                titleBar.BackgroundColor = Windows.UI.Color.FromArgb(255, 32, 32, 32);
                titleBar.ButtonForegroundColor = Windows.UI.Color.FromArgb(255, 255, 255, 255);
                titleBar.ButtonBackgroundColor = Windows.UI.Color.FromArgb(255, 32, 32, 32);
                titleBar.ButtonHoverBackgroundColor = Windows.UI.Color.FromArgb(255, 64, 64, 64);
                titleBar.ButtonPressedBackgroundColor = Windows.UI.Color.FromArgb(255, 96, 96, 96);
            }
            catch
            {
                // Ignore non-fatal titlebar/icon errors.
            }

            LoadWindowBounds();
            Closed += OnClosed;
        }

        public static ConfigTableWindow GetOrCreate()
        {
            _instance ??= new ConfigTableWindow();
            return _instance;
        }

        public static void CloseInstance()
        {
            try
            {
                _instance?.Close();
            }
            catch
            {
                // Ignore errors while closing during app shutdown.
            }
            _instance = null;
        }

        public void LoadRows(IReadOnlyList<PerformanceCostRow> rows)
        {
            CostListView.ItemsSource = rows ?? Array.Empty<PerformanceCostRow>();
        }

        private void LoadWindowBounds()
        {
            try
            {
                var bounds = _dataService.LoadData<WindowBounds>(BoundsKey);
                if (bounds.Width >= 400 && bounds.Height >= 300)
                {
                    AppWindow.MoveAndResize(MainWindow.ClampToVisibleDisplayArea(bounds));
                    return;
                }
            }
            catch
            {
                // Fall back to default size below.
            }

            try
            {
                var workArea = DisplayArea.GetFromWindowId(AppWindow.Id, DisplayAreaFallback.Primary).WorkArea;
                var width = Math.Min(1000, Math.Max(600, (int)(workArea.Width * 0.7)));
                var height = Math.Min(760, Math.Max(480, (int)(workArea.Height * 0.75)));
                AppWindow.Resize(new SizeInt32(width, height));
            }
            catch
            {
                AppWindow.Resize(new SizeInt32(960, 720));
            }
        }

        private void OnClosed(object sender, WindowEventArgs args)
        {
            Closed -= OnClosed;
            try
            {
                if (AppWindow.Presenter is OverlappedPresenter presenter &&
                    (presenter.State == OverlappedPresenterState.Minimized ||
                     presenter.State == OverlappedPresenterState.Maximized))
                {
                    return;
                }

                var position = AppWindow.Position;
                var size = AppWindow.Size;
                if (position.X <= -32000 || position.Y <= -32000)
                    return;

                var bounds = new WindowBounds
                {
                    X = position.X,
                    Y = position.Y,
                    Width = Math.Max(400, size.Width),
                    Height = Math.Max(300, size.Height)
                };
                _dataService.SaveData(BoundsKey, bounds);
            }
            catch (Exception ex)
            {
                System.Diagnostics.Debug.WriteLine($"Failed to save window bounds: {ex.Message}");
            }
            finally
            {
                _instance = null;
            }
        }

        private void CloseButton_Click(object sender, RoutedEventArgs e)
        {
            Close();
        }
    }
}
