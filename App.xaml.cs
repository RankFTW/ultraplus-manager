using Microsoft.UI.Xaml;

using UltraPlusModManager.Views;


namespace UltraPlusModManager
{
    public partial class App : Application
    {


        public App()
        {
            this.InitializeComponent();
        }

        protected override void OnLaunched(LaunchActivatedEventArgs args)
        {
            MainWindow = new MainWindow();
            
            // Apply saved theme
            var dataService = new Services.DataPersistenceService();
            var themeService = new Services.ThemeService(dataService);
            themeService.ApplyTheme();
            
            MainWindow.Activate();
        }

        public static Window MainWindow { get; private set; }
    }
}