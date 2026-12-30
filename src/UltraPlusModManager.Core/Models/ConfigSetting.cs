using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Globalization;
using System.Runtime.CompilerServices;
using System.Threading;
using System.Threading.Tasks;

namespace UltraPlusModManager.Models
{
    public class ConfigSetting : INotifyPropertyChanged
    {
        private const int MaxGeneratedNumericSteps = 2000;

        private string _value;
        private bool _showDefaults;
        private bool _showPerformanceCost;
        private bool _showKeybindIndicator;
        private bool _isHighlighted;
        private string _performanceCost;
        private string _friendlyName;
        private bool _useFriendlyName = true;
        private string _defaultValue;
        private string[] _options;
        private string _type;
        private string _valueType;
        private double? _min;
        private double? _max;
        private double? _step;
        private IReadOnlyList<string> _displayOptions;
        private int _highlightDurationSeconds = 30;
        private CancellationTokenSource _highlightCts;
        private SynchronizationContext _highlightSyncContext;
        private bool _highlightingEnabled;

        public void ConfigureHighlighting(int seconds)
        {
            _highlightingEnabled = true;
            _highlightSyncContext = SynchronizationContext.Current ?? _highlightSyncContext;
            _highlightDurationSeconds = Services.SettingHighlightPolicy.NormalizeDuration(seconds);
            CancelHighlightTimer();
            IsHighlighted = _highlightDurationSeconds == -1 &&
                Services.SettingHighlightPolicy.DiffersFromDefault(Value, NormalizeNumericValue(DefaultValue));
        }

        public void HighlightChange()
        {
            if (!_highlightingEnabled) return;
            CancelHighlightTimer();
            if (_highlightDurationSeconds == -1)
            {
                IsHighlighted = Services.SettingHighlightPolicy.DiffersFromDefault(Value, NormalizeNumericValue(DefaultValue));
                return;
            }
            IsHighlighted = true;
            var cts = new CancellationTokenSource();
            _highlightCts = cts;
            _ = ClearHighlightAfterDelayAsync(TimeSpan.FromSeconds(_highlightDurationSeconds), cts, SynchronizationContext.Current ?? _highlightSyncContext);
        }

        private void CancelHighlightTimer()
        {
            var cts = Interlocked.Exchange(ref _highlightCts, null);
            if (cts != null)
            {
                try { cts.Cancel(); } catch { }
                cts.Dispose();
            }
        }

        private async Task ClearHighlightAfterDelayAsync(TimeSpan delay, CancellationTokenSource cts, SynchronizationContext syncContext)
        {
            try
            {
                await Task.Delay(delay, cts.Token).ConfigureAwait(false);
                if (Interlocked.CompareExchange(ref _highlightCts, null, cts) == cts)
                {
                    if (syncContext != null)
                    {
                        syncContext.Post(_ => IsHighlighted = false, null);
                    }
                    else
                    {
                        IsHighlighted = false;
                    }
                    cts.Dispose();
                }
            }
            catch (OperationCanceledException)
            {
                // Replaced or cancelled before expiration.
            }
            catch (Exception)
            {
                // Ignore timer completion failures during shutdown.
            }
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
            
            if (step.HasValue && step.Value > 0 && !double.IsNaN(step.Value) && !double.IsInfinity(step.Value))
            {
                var decimalPlaces = Math.Clamp(Math.Max(0, -(int)Math.Floor(Math.Log10(step.Value))) + 1, 0, 15);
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
        public string[] Options
        {
            get => _options;
            set
            {
                _options = value;
                _displayOptions = null;
            }
        }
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
                _displayOptions = null;
                OnPropertyChanged();
                OnPropertyChanged(nameof(ShowDefaultValue));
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
                OnPropertyChanged(nameof(ShowPerformanceCostValue));
            } 
        }
        public string Type
        {
            get => _type;
            set
            {
                _type = value;
                _displayOptions = null;
            }
        }
        public string Category { get; set; }
        public bool IsAdvanced { get; set; }
        public string ValueType
        {
            get => _valueType;
            set
            {
                _valueType = value;
                _displayOptions = null;
            }
        }
        public double? Min
        {
            get => _min;
            set
            {
                _min = value;
                _displayOptions = null;
            }
        }
        public double? Max
        {
            get => _max;
            set
            {
                _max = value;
                _displayOptions = null;
            }
        }
        public double? Step
        {
            get => _step;
            set
            {
                _step = value;
                _displayOptions = null;
            }
        }
        public bool UseModDescription { get; set; }

        /// <summary>
        /// Optional UI-layer shared layout context so row templates can bind directly without
        /// ElementName visual-tree walks while keeping Core UI-framework agnostic.
        /// </summary>
        public object Layout { get; set; }

        /// <summary>
        /// Cached selectable option list for both enum and numeric settings so a single ComboBox
        /// template can bind without recomputing ranges on every layout pass.
        /// </summary>
        public IReadOnlyList<string> DisplayOptions => _displayOptions ??= BuildDisplayOptions();

        private IReadOnlyList<string> BuildDisplayOptions()
        {
            if (string.Equals(_type, "numeric", StringComparison.OrdinalIgnoreCase))
            {
                return BuildNumericOptions();
            }

            return _options ?? Array.Empty<string>();
        }

        private IReadOnlyList<string> BuildNumericOptions()
        {
            if (!_min.HasValue ||
                !_max.HasValue ||
                !_step.HasValue ||
                _step.Value <= 0 ||
                double.IsNaN(_step.Value) ||
                double.IsInfinity(_step.Value) ||
                _max.Value < _min.Value)
            {
                return Array.Empty<string>();
            }

            var values = new List<string>();
            var seen = new HashSet<string>(StringComparer.Ordinal);

            void AddUnique(string item)
            {
                if (seen.Add(item))
                    values.Add(item);
            }

            if (_min.Value == -1 || _defaultValue == "-1" ||
                (Description?.Contains("-1", StringComparison.Ordinal) == true))
            {
                AddUnique("-1");
            }

            if (_defaultValue == "game")
            {
                AddUnique("game");
            }

            var startValue = _min.Value;
            var rawSteps = Math.Round((_max.Value - startValue) / _step.Value) + 1;
            var steps = (int)Math.Clamp(rawSteps, 1, MaxGeneratedNumericSteps);
            var decimalPlaces = Math.Clamp(
                Math.Max(0, -(int)Math.Floor(Math.Log10(_step.Value))) + 1,
                0,
                15);

            for (int idx = 0; idx < steps; idx++)
            {
                var val = startValue + (idx * _step.Value);
                if (string.Equals(_valueType, "int", StringComparison.OrdinalIgnoreCase))
                {
                    AddUnique(((int)Math.Round(val)).ToString(CultureInfo.InvariantCulture));
                }
                else
                {
                    var rounded = Math.Round(val, decimalPlaces);
                    var str = rounded.ToString(CultureInfo.InvariantCulture);
                    if (str.Contains('.')) str = str.TrimEnd('0').TrimEnd('.');
                    AddUnique(str);
                }
            }

            return values;
        }
        
        public bool ShowDefaults 
        { 
            get => _showDefaults; 
            set 
            { 
                if (_showDefaults == value) return;
                _showDefaults = value; 
                OnPropertyChanged();
                OnPropertyChanged(nameof(ShowDefaultValue));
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
                OnPropertyChanged(nameof(ShowPerformanceCostValue));
            } 
        }
        

        
        public bool ShowCategoryHeader { get; set; }
        
        public bool ShowDefaultValue =>
            ShowDefaults && !string.IsNullOrEmpty(DefaultValue);
        
        public bool ShowPerformanceCostValue =>
            ShowPerformanceCost && !string.IsNullOrEmpty(PerformanceCost) && PerformanceCost != "none";
        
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