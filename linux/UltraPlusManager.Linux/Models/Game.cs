using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Linq;
using System.Runtime.CompilerServices;
using UltraPlusModManager.Services;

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
    private string? _modSourceError;
    private string? _cachedExecutablePath;
    private string? _installedVersion;
    private string? _availableVersion;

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
    /// Platform where the game was detected (Steam, Lutris, Heroic, Manual).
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
        set
        {
            if (SetProperty(ref _hasUltraPlus, value))
            {
                OnPropertyChanged(nameof(HasUpdateAvailable));
            }
        }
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
    /// Updates <see cref="ThumbnailPath"/> and forces a binding refresh even when an existing
    /// cached file was replaced in-place at the same path.
    /// </summary>
    public void RefreshThumbnailPath(string? newPath)
    {
        if (string.Equals(_thumbnailPath, newPath, StringComparison.Ordinal))
        {
            if (!string.IsNullOrEmpty(newPath))
            {
                _thumbnailPath = null;
                OnPropertyChanged(nameof(ThumbnailPath));
                _thumbnailPath = newPath;
                OnPropertyChanged(nameof(ThumbnailPath));
            }
            return;
        }

        ThumbnailPath = newPath;
    }

    /// <summary>
    /// Game configuration metadata from gamedata.json.
    /// </summary>
    public GameConfig? Config
    {
        get => _config;
        set
        {
            if (SetProperty(ref _config, value))
            {
                OnPropertyChanged(nameof(ModSourceDisplay));
                OnPropertyChanged(nameof(IsUsingGenericMod));
                OnPropertyChanged(nameof(HasNote));
                OnPropertyChanged(nameof(NexusUrl));
                OnPropertyChanged(nameof(WikiUrl));
                OnPropertyChanged(nameof(HasNexusUrl));
                OnPropertyChanged(nameof(HasWikiUrl));
                OnPropertyChanged(nameof(IsRootOnlyMod));
            }
        }
    }

    /// <summary>
    /// Cached path to the resolved game executable, if known.
    /// </summary>
    public string? CachedExecutablePath
    {
        get => _cachedExecutablePath;
        set => SetProperty(ref _cachedExecutablePath, value);
    }

    /// <summary>
    /// Error message when an explicit generic mod source override could not be resolved.
    /// When set, installation must be blocked until corrected via Change Mod Source.
    /// </summary>
    public string? ModSourceError
    {
        get => _modSourceError;
        set
        {
            if (SetProperty(ref _modSourceError, value))
            {
                OnPropertyChanged(nameof(HasModSourceError));
            }
        }
    }

    public bool HasModSourceError => !string.IsNullOrWhiteSpace(ModSourceError);

    /// <summary>
    /// Human-readable mod source indicator matching the Windows app.
    /// </summary>
    public string ModSourceDisplay =>
        Config?.mod_filename_prefixes?.FirstOrDefault() is string prefix &&
        (string.Equals(prefix, UnsupportedGameLayout.ModPrefix, StringComparison.OrdinalIgnoreCase) ||
         string.Equals(prefix, UnsupportedGameLayout.UE4ModPrefix, StringComparison.OrdinalIgnoreCase))
            ? prefix
            : "Automatic (game-specific)";

    public bool IsUsingGenericMod =>
        Config?.mod_filename_prefixes?.FirstOrDefault() is string prefix &&
        (string.Equals(prefix, UnsupportedGameLayout.ModPrefix, StringComparison.OrdinalIgnoreCase) ||
         string.Equals(prefix, UnsupportedGameLayout.UE4ModPrefix, StringComparison.OrdinalIgnoreCase));

    public bool HasNote => !string.IsNullOrWhiteSpace(Config?.note);
    public string? NexusUrl => string.IsNullOrWhiteSpace(Config?.nexus_url) ? null : Config.nexus_url;
    public string? WikiUrl => string.IsNullOrWhiteSpace(Config?.wiki_url) ? null : Config.wiki_url;
    public bool HasNexusUrl => !string.IsNullOrEmpty(NexusUrl);
    public bool HasWikiUrl => !string.IsNullOrEmpty(WikiUrl);
    public bool IsRootOnlyMod => Config?.install_root_only == true;

    public string? InstalledVersion
    {
        get => _installedVersion;
        set
        {
            if (SetProperty(ref _installedVersion, value))
            {
                OnPropertyChanged(nameof(HasUpdateAvailable));
            }
        }
    }

    public string? AvailableVersion
    {
        get => _availableVersion;
        set
        {
            if (SetProperty(ref _availableVersion, value))
            {
                OnPropertyChanged(nameof(HasUpdateAvailable));
            }
        }
    }

    public bool HasUpdateAvailable =>
        HasUltraPlus &&
        !string.IsNullOrWhiteSpace(AvailableVersion) &&
        !string.IsNullOrWhiteSpace(InstalledVersion) &&
        IsNewerModVersion(AvailableVersion, InstalledVersion);

    /// <summary>
    /// Steam AppID, resolved from the library's appmanifest_&lt;appid&gt;.acf by install
    /// directory name. Null for games not detected via Steam or without a matching manifest.
    /// </summary>
    public string? SteamAppId
    {
        get => _steamAppId;
        set
        {
            if (SetProperty(ref _steamAppId, value))
            {
                OnPropertyChanged(nameof(HasSteamAppId));
            }
        }
    }

    public bool HasSteamAppId => !string.IsNullOrWhiteSpace(SteamAppId);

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

    public static bool IsNewerModVersion(string? available, string? installed)
    {
        if (string.IsNullOrWhiteSpace(available) || string.IsNullOrWhiteSpace(installed))
            return false;
        if (installed.Equals("Unknown", StringComparison.OrdinalIgnoreCase) ||
            installed.Equals("Not Installed", StringComparison.OrdinalIgnoreCase) ||
            installed.Equals("Local File", StringComparison.OrdinalIgnoreCase))
            return false;

        available = available.Replace("-gamepass", "", StringComparison.OrdinalIgnoreCase);
        installed = installed.Replace("-gamepass", "", StringComparison.OrdinalIgnoreCase);

        var availableClean = available.TrimStart('v', 'V').Split('_')[0];
        var installedClean = installed.TrimStart('v', 'V').Split('_')[0];

        if (Version.TryParse(availableClean, out var availableVer) &&
            Version.TryParse(installedClean, out var installedVer))
        {
            var cmp = CompareNormalizedVersion(availableVer, installedVer);
            if (cmp != 0) return cmp > 0;

            var availableSuffix = available.Contains('_') ? available.Split('_', 2)[1] : "";
            var installedSuffix = installed.Contains('_') ? installed.Split('_', 2)[1] : "";

            if (string.Equals(availableSuffix, installedSuffix, StringComparison.OrdinalIgnoreCase)) return false;
            if (string.IsNullOrEmpty(installedSuffix)) return false;
            if (string.IsNullOrEmpty(availableSuffix)) return true;
            return string.Compare(availableSuffix, installedSuffix, StringComparison.OrdinalIgnoreCase) > 0;
        }

        return !string.Equals(available, installed, StringComparison.OrdinalIgnoreCase);
    }

    private static int CompareNormalizedVersion(Version a, Version b)
    {
        var cmp = a.Major.CompareTo(b.Major);
        if (cmp != 0) return cmp;
        cmp = a.Minor.CompareTo(b.Minor);
        if (cmp != 0) return cmp;
        cmp = Math.Max(0, a.Build).CompareTo(Math.Max(0, b.Build));
        if (cmp != 0) return cmp;
        return Math.Max(0, a.Revision).CompareTo(Math.Max(0, b.Revision));
    }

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
