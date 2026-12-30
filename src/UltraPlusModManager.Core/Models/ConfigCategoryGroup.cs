using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Runtime.CompilerServices;

namespace UltraPlusModManager.Models
{
    /// <summary>
    /// A display group for configuration settings that can be expanded or collapsed as one unit.
    /// </summary>
    public class ConfigCategoryGroup : INotifyPropertyChanged
    {
        private bool _isCollapsed;

        public string Name { get; set; }
        public bool ShowHeader { get; set; } = true;
        public object Layout { get; set; }
        public ObservableCollection<ConfigSetting> Settings { get; } = new();
        public int Count => Settings.Count;

        public bool IsCollapsed
        {
            get => _isCollapsed;
            set
            {
                if (_isCollapsed == value) return;
                _isCollapsed = value;
                OnPropertyChanged();
                OnPropertyChanged(nameof(IsExpanded));
                OnPropertyChanged(nameof(ChevronGlyph));
            }
        }

        public bool IsExpanded => !IsCollapsed;
        public string ChevronGlyph => IsCollapsed ? "\uE76C" : "\uE70D";

        public event PropertyChangedEventHandler PropertyChanged;

        private void OnPropertyChanged([CallerMemberName] string propertyName = null)
        {
            PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(propertyName));
        }
    }
}
