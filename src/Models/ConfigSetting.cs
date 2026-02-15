using System;
using System.ComponentModel;
using System.Globalization;
using System.Runtime.CompilerServices;
using Microsoft.UI.Xaml;

namespace UltraPlusModManager.Models
{
    public class ConfigSetting : INotifyPropertyChanged
    {
        private string _value;
        private bool _showDefaults;
        private bool _showPerformanceCost;
        private bool _isHighlighted;
        private string _performanceCost;
        
        public string Key { get; set; }
        public string Value 
        { 
            get => _value; 
            set 
            { 
                if (Type == "numeric" && double.TryParse(value, NumberStyles.Float, CultureInfo.InvariantCulture, out var numValue) && Step.HasValue)
                {
                    var decimalPlaces = Math.Max(0, -(int)Math.Floor(Math.Log10(Step.Value))) + 1;
                    var rounded = Math.Round(numValue, decimalPlaces);
                    var str = rounded.ToString(CultureInfo.InvariantCulture);
                    if (str.Contains(".")) str = str.TrimEnd('0').TrimEnd('.');
                    _value = str;
                }
                else if (Type == "numeric" && double.TryParse(value, NumberStyles.Float, CultureInfo.InvariantCulture, out numValue))
                {
                    var rounded = Math.Round(numValue, 6);
                    var str = rounded.ToString(CultureInfo.InvariantCulture);
                    if (str.Contains(".")) str = str.TrimEnd('0').TrimEnd('.');
                    _value = str;
                }
                else
                {
                    _value = value;
                }
                OnPropertyChanged(); 
            } 
        }
        public string[] Options { get; set; }
        public string Description { get; set; }
        public string Keybind { get; set; }
        public string DefaultValue { get; set; }
        public string PerformanceCost 
        { 
            get => _performanceCost; 
            set 
            { 
                if (_performanceCost == value) return;
                _performanceCost = value; 
                OnPropertyChanged();
                OnPropertyChanged(nameof(PerformanceCostVisibility));
            } 
        }
        public string Type { get; set; }
        public string Category { get; set; }
        public bool IsAdvanced { get; set; }
        public string ValueType { get; set; }
        public double? Min { get; set; }
        public double? Max { get; set; }
        public double? Step { get; set; }
        public bool UseModDescription { get; set; }
        
        public bool ShowDefaults 
        { 
            get => _showDefaults; 
            set 
            { 
                if (_showDefaults == value) return;
                _showDefaults = value; 
                OnPropertyChanged();
                OnPropertyChanged(nameof(DefaultValueVisibility));
            } 
        }
        
        public bool ShowPerformanceCost 
        { 
            get => _showPerformanceCost; 
            set 
            { 
                if (_showPerformanceCost == value) return;
                _showPerformanceCost = value; 
                OnPropertyChanged();
                OnPropertyChanged(nameof(PerformanceCostVisibility));
            } 
        }
        

        
        public bool ShowCategoryHeader { get; set; }
        
        public Visibility DefaultValueVisibility => 
            ShowDefaults && !string.IsNullOrEmpty(DefaultValue) ? Visibility.Visible : Visibility.Collapsed;
        
        public Visibility PerformanceCostVisibility => 
            ShowPerformanceCost && !string.IsNullOrEmpty(PerformanceCost) && PerformanceCost != "none" ? Visibility.Visible : Visibility.Collapsed;
        
        public bool IsHighlighted
        {
            get => _isHighlighted;
            set
            {
                _isHighlighted = value;
                OnPropertyChanged();
            }
        }

        public event PropertyChangedEventHandler PropertyChanged;
        
        public virtual void OnPropertyChanged([CallerMemberName] string propertyName = null)
        {
            PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(propertyName));
        }
    }
}