using Microsoft.UI.Xaml;
using UltraPlusModManager.ViewModels;

namespace UltraPlusModManager.Views
{
    public sealed partial class MainWindow : Window
    {
        public MainWindow()
        {
            this.InitializeComponent();
            
            // Force dark theme for entire application
            // Application.Current.RequestedTheme = ApplicationTheme.Dark;
            
            this.Content = new MainPage();
            
            // Handle window activation for config refresh
            this.Activated += MainWindow_Activated;
            
            // Force system titlebar
            this.ExtendsContentIntoTitleBar = false;
            
            try
            {
                // Set window icon
                this.AppWindow.SetIcon("Assets/Icon/UMM_Dark.ico");
                
                // Apply dark theme to titlebar
                var titleBar = this.AppWindow.TitleBar;
                titleBar.ForegroundColor = Windows.UI.Color.FromArgb(255, 255, 255, 255);
                titleBar.BackgroundColor = Windows.UI.Color.FromArgb(255, 32, 32, 32);
                titleBar.ButtonForegroundColor = Windows.UI.Color.FromArgb(255, 255, 255, 255);
                titleBar.ButtonBackgroundColor = Windows.UI.Color.FromArgb(255, 32, 32, 32);
                titleBar.ButtonHoverBackgroundColor = Windows.UI.Color.FromArgb(255, 64, 64, 64);
                titleBar.ButtonPressedBackgroundColor = Windows.UI.Color.FromArgb(255, 96, 96, 96);
                
                var displayArea = Microsoft.UI.Windowing.DisplayArea.GetFromWindowId(this.AppWindow.Id, Microsoft.UI.Windowing.DisplayAreaFallback.Primary);
                var workArea = displayArea.WorkArea;
                
                var width = (int)(workArea.Width * 0.4);
                var height = (int)(workArea.Height * 0.8);
                
                this.AppWindow.Resize(new Windows.Graphics.SizeInt32(width, height));
            }
            catch
            {
                // Continue without window customization if AppWindow operations fail
            }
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
                    viewModel?.StopStatusTimer();
                }
            }
            catch (System.Runtime.InteropServices.COMException)
            {
                // Window is closed, ignore activation events
            }
        }
    }
}