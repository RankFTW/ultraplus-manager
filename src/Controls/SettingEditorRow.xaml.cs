using Microsoft.UI.Xaml.Controls;

namespace UltraPlusModManager.Controls
{
    /// <summary>
    /// Renders a single editable Ultra+ setting (enum or numeric) for use in lists such as the
    /// configuration wizard. The DataContext is expected to be a <c>ConfigSetting</c>.
    /// </summary>
    public sealed partial class SettingEditorRow : UserControl
    {
        public SettingEditorRow()
        {
            this.InitializeComponent();
        }
    }
}
