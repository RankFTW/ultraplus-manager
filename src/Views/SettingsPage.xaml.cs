using Microsoft.UI.Xaml.Controls;
using UltraPlusModManager.ViewModels;

namespace UltraPlusModManager.Views
{
    public sealed partial class SettingsPage : Page
    {
        public SettingsPage()
        {
            this.InitializeComponent();
            this.DataContext = new SettingsViewModel();
        }
    }
}