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
        private bool _showKeybindIndicator;
        private bool _isHighlighted;
        private string _performanceCost;
        private string _friendlyName;
        private bool _useFriendlyName = true;
        private string _defaultValue;
        private int _highlightDurationSeconds = 30;
        private DispatcherTimer _highlightTimer;
        private bool _highlightingEnabled;

        public void ConfigureHighlighting(int seconds)
        {
            _highlightingEnabled = true;
            _highlightDurationSeconds = Services.SettingHighlightPolicy.NormalizeDuration(seconds);
            _highlightTimer?.Stop();
            IsHighlighted = _highlightDurationSeconds == -1 &&
                Services.SettingHighlightPolicy.DiffersFromDefault(Value, NormalizeNumericValue(DefaultValue));
        }

        public void HighlightChange()
        {
            if (!_highlightingEnabled) return;
            _highlightTimer?.Stop();
            if (_highlightDurationSeconds == -1)
            {
                IsHighlighted = Services.SettingHighlightPolicy.DiffersFromDefault(Value, NormalizeNumericValue(DefaultValue));
                return;
            }
            IsHighlighted = true;
            if (_highlightTimer == null)
            {
                _highlightTimer = new DispatcherTimer();
                _highlightTimer.Tick += (_, _) =>
                {
                    _highlightTimer.Stop();
                    IsHighlighted = false;
                };
            }
            _highlightTimer.Interval = TimeSpan.FromSeconds(_highlightDurationSeconds);
            _highlightTimer.Start();
        }
        
        public string Key { get; set; }
        public string FriendlyName
        {
            get => _friendlyName;
            set
            {
                if (_friendlyName == value) return;
                _friendlyName = value;
                OnPropertyChanged();
                OnPropertyChanged(nameof(DisplayName));
            }
        }
        public bool UseFriendlyName
        {
            get => _useFriendlyName;
            set
            {
                if (_useFriendlyName == value) return;
                _useFriendlyName = value;
                OnPropertyChanged();
                OnPropertyChanged(nameof(DisplayName));
            }
        }
        public string DisplayName => UseFriendlyName && !string.IsNullOrWhiteSpace(FriendlyName)
            ? FriendlyName
            : Key;
        public string Value 
        { 
            get => _value; 
            set 
            { 
                var normalizedValue = NormalizeNumericValue(value);
                var changed = _value != normalizedValue;
                _value = normalizedValue;
                if (changed) HighlightChange();
                OnPropertyChanged(); 
            } 
        }
        
        /// <summary>
        /// Normalizes a numeric string value by rounding and trimming trailing zeros.
        /// Used by both the Value setter and for comparison purposes.
        /// </summary>
        public static string NormalizeNumericString(string value, double? step = null)
        {
            if (!double.TryParse(value, NumberStyles.Float, CultureInfo.InvariantCulture, out var numValue))
                return value;
            
            if (step.HasValue)
            {
                var decimalPlaces = Math.Max(0, -(int)Math.Floor(Math.Log10(step.Value))) + 1;
                var rounded = Math.Round(numValue, decimalPlaces);
                var str = rounded.ToString(CultureInfo.InvariantCulture);
                if (str.Contains(".")) str = str.TrimEnd('0').TrimEnd('.');
                return str;
            }
            else
            {
                var rounded = Math.Round(numValue, 6);
                var str = rounded.ToString(CultureInfo.InvariantCulture);
                if (str.Contains(".")) str = str.TrimEnd('0').TrimEnd('.');
                return str;
            }
        }
        
        private string NormalizeNumericValue(string value)
        {
            if (Type == "numeric" && double.TryParse(value, NumberStyles.Float, CultureInfo.InvariantCulture, out _))
                return NormalizeNumericString(value, Step);
            return value;
        }
        public string[] Options { get; set; }
        public string Description { get; set; }
        public string Keybind { get; set; }
        public bool ShowKeybindIndicator
        {
            get => _showKeybindIndicator;
            set
            {
                if (_showKeybindIndicator == value) return;
                _showKeybindIndicator = value;
                OnPropertyChanged();
            }
        }
        public string DefaultValue
        {
            get => _defaultValue;
            set
            {
                _defaultValue = value;
                OnPropertyChanged();
                OnPropertyChanged(nameof(DefaultValueVisibility));
                if (_highlightingEnabled && _highlightDurationSeconds == -1) HighlightChange();
            }
        }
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

        /// <summary>
        /// Creates a detached copy carrying the data needed to edit this setting (no display state
        /// such as highlight, and no change subscribers). Used to stage edits in the configuration
        /// wizard without mutating the live setting until the user applies.
        /// </summary>
        public ConfigSetting Clone()
        {
            return new ConfigSetting
            {
                Key = Key,
                FriendlyName = FriendlyName,
                UseFriendlyName = UseFriendlyName,
                Options = Options,
                Description = Description,
                Keybind = Keybind,
                DefaultValue = DefaultValue,
                Type = Type,
                Category = Category,
                IsAdvanced = IsAdvanced,
                ValueType = ValueType,
                Min = Min,
                Max = Max,
                Step = Step,
                UseModDescription = UseModDescription,
                Value = Value
            };
        }

        public event PropertyChangedEventHandler PropertyChanged;
        
        public virtual void OnPropertyChanged([CallerMemberName] string propertyName = null)
        {
            PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(propertyName));
        }
    }
}