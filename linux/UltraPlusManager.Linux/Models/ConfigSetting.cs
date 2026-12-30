using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Globalization;
using System.Runtime.CompilerServices;
using System.Threading;
using System.Threading.Tasks;
using UltraPlusModManager.Services;

namespace UltraPlusManager.Linux.Models;

/// <summary>
/// Represents a single configuration setting.
/// Platform-agnostic model without Windows-specific types.
/// </summary>
public class ConfigSetting : INotifyPropertyChanged
{
    private string _key = string.Empty;
    private string _value = string.Empty;
    private string[]? _options;
    private string? _description;
    private string? _defaultValue;
    private string? _type;
    private string? _category;
    private double? _min;
    private double? _max;
    private double? _step;
    private string? _friendlyName;
    private bool _useFriendlyName = true;
    private bool _showDefault;
    private bool _isHighlighted;
    private int _highlightDurationSeconds = 30;
    private CancellationTokenSource? _highlightCts;

    /// <summary>
    /// Setting key/name.
    /// </summary>
    public string Key
    {
        get => _key;
        set => SetProperty(ref _key, value);
    }

    /// <summary>
    /// Friendlier display name from the setting name overrides data, if any.
    /// </summary>
    public string? FriendlyName
    {
        get => _friendlyName;
        set
        {
            if (SetProperty(ref _friendlyName, value))
                OnPropertyChanged(nameof(DisplayName));
        }
    }

    /// <summary>
    /// Whether to show FriendlyName instead of the raw Key.
    /// </summary>
    public bool UseFriendlyName
    {
        get => _useFriendlyName;
        set
        {
            if (SetProperty(ref _useFriendlyName, value))
                OnPropertyChanged(nameof(DisplayName));
        }
    }

    /// <summary>
    /// The name to show in the UI: FriendlyName when available and enabled, else Key.
    /// </summary>
    public string DisplayName => UseFriendlyName && !string.IsNullOrWhiteSpace(FriendlyName) ? FriendlyName! : Key;

    /// <summary>
    /// Current value of the setting.
    /// </summary>
    public string Value
    {
        get => _value;
        set
        {
            // Handle numeric rounding if applicable
            bool changed;
            if (Type == "numeric" && double.TryParse(value, NumberStyles.Float, CultureInfo.InvariantCulture, out var numValue))
            {
                var decimalPlaces = Step.HasValue 
                    ? Math.Max(0, -(int)Math.Floor(Math.Log10(Step.Value))) + 1 
                    : 6;
                var rounded = Math.Round(numValue, decimalPlaces);
                var str = rounded.ToString(CultureInfo.InvariantCulture);
                if (str.Contains('.')) str = str.TrimEnd('0').TrimEnd('.');
                changed = SetProperty(ref _value, str);
            }
            else
            {
                changed = SetProperty(ref _value, value);
            }

            if (changed && _highlightDurationSeconds == -1)
            {
                IsHighlighted = SettingHighlightPolicy.DiffersFromDefault(_value, DefaultValue);
            }
        }
    }

    /// <summary>
    /// Available options for dropdown-type settings.
    /// </summary>
    public string[]? Options
    {
        get => _options;
        set => SetProperty(ref _options, value);
    }

    /// <summary>
    /// Description of what the setting does.
    /// </summary>
    public string? Description
    {
        get => _description;
        set => SetProperty(ref _description, value);
    }

    /// <summary>
    /// Default value for the setting.
    /// </summary>
    public string? DefaultValue
    {
        get => _defaultValue;
        set
        {
            if (SetProperty(ref _defaultValue, value))
            {
                OnPropertyChanged(nameof(DefaultDisplay));
                OnPropertyChanged(nameof(HasDefaultDisplay));
                if (_highlightDurationSeconds == -1)
                    IsHighlighted = SettingHighlightPolicy.DiffersFromDefault(_value, _defaultValue);
            }
        }
    }

    public bool ShowDefault
    {
        get => _showDefault;
        set
        {
            if (SetProperty(ref _showDefault, value))
            {
                OnPropertyChanged(nameof(DefaultDisplay));
                OnPropertyChanged(nameof(HasDefaultDisplay));
            }
        }
    }

    public string DefaultDisplay => ShowDefault && !string.IsNullOrWhiteSpace(DefaultValue)
        ? $"Default: {DefaultValue}"
        : string.Empty;

    public bool HasDefaultDisplay => ShowDefault && !string.IsNullOrWhiteSpace(DefaultValue);

    public bool IsHighlighted
    {
        get => _isHighlighted;
        private set => SetProperty(ref _isHighlighted, value);
    }

    public void ConfigureHighlighting(int durationSeconds)
    {
        _highlightDurationSeconds = SettingHighlightPolicy.NormalizeDuration(durationSeconds);
        CancelPendingHighlightClear();
        if (_highlightDurationSeconds == -1)
        {
            IsHighlighted = SettingHighlightPolicy.DiffersFromDefault(_value, DefaultValue);
        }
        else
        {
            IsHighlighted = false;
        }
    }

    public void HighlightChange()
    {
        if (_highlightDurationSeconds == -1)
        {
            IsHighlighted = SettingHighlightPolicy.DiffersFromDefault(_value, DefaultValue);
            return;
        }

        CancelPendingHighlightClear();
        IsHighlighted = true;
        var cts = new CancellationTokenSource();
        _highlightCts = cts;
        var delaySeconds = _highlightDurationSeconds;
        _ = ClearHighlightAfterDelayAsync(delaySeconds, cts.Token);
    }

    private async Task ClearHighlightAfterDelayAsync(int delaySeconds, CancellationToken token)
    {
        try
        {
            await Task.Delay(TimeSpan.FromSeconds(delaySeconds), token);
            if (!token.IsCancellationRequested && _highlightDurationSeconds != -1)
            {
                if (Avalonia.Application.Current != null)
                {
                    Avalonia.Threading.Dispatcher.UIThread.Post(() =>
                    {
                        if (!token.IsCancellationRequested && _highlightDurationSeconds != -1)
                            IsHighlighted = false;
                    });
                }
                else
                {
                    IsHighlighted = false;
                }
            }
        }
        catch (OperationCanceledException)
        {
        }
    }

    private void CancelPendingHighlightClear()
    {
        try
        {
            _highlightCts?.Cancel();
            _highlightCts?.Dispose();
        }
        catch { }
        _highlightCts = null;
    }

    /// <summary>
    /// Type of setting: "dropdown", "numeric", "toggle", or "text".
    /// </summary>
    public string? Type
    {
        get => _type;
        set
        {
            if (SetProperty(ref _type, value))
                UpdateNumericOptions();
        }
    }

    /// <summary>
    /// Category for grouping settings in the UI.
    /// </summary>
    public string? Category
    {
        get => _category;
        set => SetProperty(ref _category, value);
    }

    /// <summary>
    /// Minimum value for numeric settings.
    /// </summary>
    public double? Min
    {
        get => _min;
        set
        {
            if (SetProperty(ref _min, value))
                UpdateNumericOptions();
        }
    }

    /// <summary>
    /// Maximum value for numeric settings.
    /// </summary>
    public double? Max
    {
        get => _max;
        set
        {
            if (SetProperty(ref _max, value))
                UpdateNumericOptions();
        }
    }

    /// <summary>
    /// Step increment for numeric settings.
    /// </summary>
    public double? Step
    {
        get => _step;
        set
        {
            if (SetProperty(ref _step, value))
                UpdateNumericOptions();
        }
    }

    /// <summary>
    /// Updates the Options array for numeric settings based on Min/Max/Step.
    /// Only generates options if none are explicitly set.
    /// </summary>
    private void UpdateNumericOptions()
    {
        // Only generate numeric options if:
        // 1. Type is numeric
        // 2. Min/Max/Step are all set
        // 3. No explicit options were provided
        if (Type != "numeric" || !Min.HasValue || !Max.HasValue || !Step.HasValue)
            return;
            
        // If options were explicitly set (not empty), don't override
        if (_options != null && _options.Length > 0)
            return;
            
        var values = new List<string>();
        
        // Include special values if mentioned
        if (Min.Value == -1 || DefaultValue == "-1" || (Description?.Contains("-1") == true))
        {
            values.Add("-1");
        }
        
        if (DefaultValue == "game")
        {
            values.Add("game");
        }
        
        var startValue = Min.Value;
        var steps = (int)Math.Round((Max.Value - startValue) / Step.Value) + 1;
        
        for (int idx = 0; idx < steps; idx++)
        {
            var i = startValue + (idx * Step.Value);
            var decimalPlaces = Math.Max(0, -(int)Math.Floor(Math.Log10(Step.Value))) + 1;
            var rounded = Math.Round(i, decimalPlaces);
            var str = rounded.ToString(CultureInfo.InvariantCulture);
            if (str.Contains('.')) str = str.TrimEnd('0').TrimEnd('.');
            
            if (!values.Contains(str))
            {
                values.Add(str);
            }
        }
        
        _options = values.ToArray();
        OnPropertyChanged(nameof(Options));
    }
    
    /// <summary>
    /// Forces regeneration of numeric options. Call after all properties are set.
    /// </summary>
    public void EnsureOptionsPopulated()
    {
        if (Type == "numeric" && Min.HasValue && Max.HasValue && Step.HasValue && (_options == null || _options.Length == 0))
        {
            UpdateNumericOptions();
        }
    }

    /// <summary>
    /// Determines the appropriate control type for this setting.
    /// </summary>
    public string ControlType
    {
        get
        {
            if (Options != null && Options.Length > 0)
                return "dropdown";
            if (Min.HasValue && Max.HasValue)
                return "numeric";
            return "text";
        }
    }

    /// <summary>
    /// Returns an independent copy. Used by the Configuration Wizard to stage edits without
    /// touching the live settings until the wizard is confirmed.
    /// </summary>
    public ConfigSetting Clone() => new()
    {
        Key = Key,
        FriendlyName = FriendlyName,
        UseFriendlyName = UseFriendlyName,
        Value = Value,
        Options = Options,
        Description = Description,
        DefaultValue = DefaultValue,
        Type = Type,
        Category = Category,
        Min = Min,
        Max = Max,
        Step = Step,
    };

    public event PropertyChangedEventHandler? PropertyChanged;

    protected virtual void OnPropertyChanged([CallerMemberName] string? propertyName = null)
    {
        PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(propertyName));
    }

    protected bool SetProperty<T>(ref T field, T value, [CallerMemberName] string? propertyName = null)
    {
        if (EqualityComparer<T>.Default.Equals(field, value))
            return false;

        field = value;
        OnPropertyChanged(propertyName);
        return true;
    }
}
