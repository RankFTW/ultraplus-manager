using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Runtime.CompilerServices;

namespace UltraPlusManager.Linux.Models;

/// <summary>
/// A display group of configuration settings that can be expanded/collapsed as one unit.
/// </summary>
public class ConfigCategoryGroup : INotifyPropertyChanged
{
    private bool _isExpanded;

    public string Name { get; init; } = string.Empty;
    public ObservableCollection<ConfigSetting> Settings { get; } = new();
    public int Count => Settings.Count;
    public string HeaderText => $"{Name} ({Count})";

    public bool IsExpanded
    {
        get => _isExpanded;
        set
        {
            if (_isExpanded == value) return;
            _isExpanded = value;
            OnPropertyChanged();
        }
    }

    public event PropertyChangedEventHandler? PropertyChanged;

    private void OnPropertyChanged([CallerMemberName] string? propertyName = null)
    {
        PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(propertyName));
    }
}
