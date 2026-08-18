using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Runtime.CompilerServices;

namespace UltraPlusManager.Linux.Models;

/// <summary>
/// Represents a detected game instance.
/// Platform-agnostic model without Windows-specific types.
/// </summary>
public class Game : INotifyPropertyChanged
{
    private string _name = string.Empty;
    private string _displayName = string.Empty;
    private string _path = string.Empty;
    private string _platform = string.Empty;
    private bool _isInstalled;
    private bool _hasUltraPlus;
    private bool _hasManualOverride;
    private string? _thumbnailPath;
    private GameConfig? _config;
    private string? _steamAppId;
    private string? _protonDbTier;

    /// <summary>
    /// Internal game identifier (key from gamedata.json).
    /// </summary>
    public string Name
    {
        get => _name;
        set => SetProperty(ref _name, value);
    }

    /// <summary>
    /// Display name shown in the UI (full_name or game_name).
    /// </summary>
    public string DisplayName
    {
        get => _displayName;
        set => SetProperty(ref _displayName, value);
    }

    /// <summary>
    /// Full path to the game installation directory.
    /// </summary>
    public string Path
    {
        get => _path;
        set => SetProperty(ref _path, value);
    }

    /// <summary>
    /// Platform where the game was detected (Steam for Linux).
    /// </summary>
    public string Platform
    {
        get => _platform;
        set => SetProperty(ref _platform, value);
    }

    /// <summary>
    /// Whether the game is detected as installed on the system.
    /// </summary>
    public bool IsInstalled
    {
        get => _isInstalled;
        set => SetProperty(ref _isInstalled, value);
    }

    /// <summary>
    /// Whether UltraPlus mod is installed for this game.
    /// </summary>
    public bool HasUltraPlus
    {
        get => _hasUltraPlus;
        set => SetProperty(ref _hasUltraPlus, value);
    }

    /// <summary>
    /// Whether this game's path was set via manual override.
    /// </summary>
    public bool HasManualOverride
    {
        get => _hasManualOverride;
        set => SetProperty(ref _hasManualOverride, value);
    }

    /// <summary>
    /// Path to the game's thumbnail image.
    /// </summary>
    public string? ThumbnailPath
    {
        get => _thumbnailPath;
        set => SetProperty(ref _thumbnailPath, value);
    }

    /// <summary>
    /// Game configuration metadata from gamedata.json.
    /// </summary>
    public GameConfig? Config
    {
        get => _config;
        set => SetProperty(ref _config, value);
    }

    /// <summary>
    /// Steam AppID, resolved from the library's appmanifest_&lt;appid&gt;.acf by install
    /// directory name. Null for games not detected via Steam or without a matching manifest.
    /// </summary>
    public string? SteamAppId
    {
        get => _steamAppId;
        set => SetProperty(ref _steamAppId, value);
    }

    /// <summary>
    /// ProtonDB compatibility tier ("native", "platinum", "gold", "silver", "bronze",
    /// "borked"), fetched lazily from ProtonDB's summary API. Null until fetched, or if
    /// the game has no Steam AppID or no ProtonDB reports.
    /// </summary>
    public string? ProtonDbTier
    {
        get => _protonDbTier;
        set
        {
            if (SetProperty(ref _protonDbTier, value))
            {
                OnPropertyChanged(nameof(HasProtonDbRating));
            }
        }
    }

    /// <summary>
    /// Whether a ProtonDB rating badge should be shown for this game.
    /// </summary>
    public bool HasProtonDbRating => !string.IsNullOrEmpty(ProtonDbTier);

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
