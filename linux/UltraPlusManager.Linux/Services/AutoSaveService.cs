using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using UltraPlusManager.Linux.Models;

namespace UltraPlusManager.Linux.Services;

/// <summary>
/// Service for automatically saving configuration changes with debounce.
/// Implements a 500ms debounce delay to prevent excessive disk writes.
/// </summary>
public class AutoSaveService : IAutoSaveService, IDisposable
{
    private readonly IConfigService _configService;
    private Timer? _debounceTimer;
    private readonly object _lock = new();
    private string? _pendingConfigPath;
    private List<ConfigSetting>? _pendingSettings;
    private bool _disposed;

    /// <summary>
    /// Debounce delay in milliseconds.
    /// </summary>
    public const int DebounceDelayMs = 500;

    /// <inheritdoc/>
    public event EventHandler<AutoSaveEventArgs>? SaveCompleted;

    /// <inheritdoc/>
    public event EventHandler<AutoSaveEventArgs>? SaveFailed;

    public AutoSaveService(IConfigService configService)
    {
        _configService = configService ?? throw new ArgumentNullException(nameof(configService));
    }

    /// <inheritdoc/>
    public void ScheduleSave(string configPath, List<ConfigSetting> settings)
    {
        if (string.IsNullOrEmpty(configPath))
            throw new ArgumentException("Config path cannot be empty", nameof(configPath));
        if (settings == null)
            throw new ArgumentNullException(nameof(settings));

        lock (_lock)
        {
            if (_disposed)
                return;

            // Cancel any existing pending save
            _debounceTimer?.Dispose();

            // Store the pending save data
            _pendingConfigPath = configPath;
            // Create a copy of settings to avoid issues if the list is modified
            _pendingSettings = new List<ConfigSetting>(settings);

            // Start new debounce timer
            _debounceTimer = new Timer(
                OnDebounceTimerElapsed,
                null,
                DebounceDelayMs,
                Timeout.Infinite);
        }
    }

    /// <inheritdoc/>
    public void CancelPendingSave()
    {
        lock (_lock)
        {
            _debounceTimer?.Dispose();
            _debounceTimer = null;
            _pendingConfigPath = null;
            _pendingSettings = null;
        }
    }

    private async void OnDebounceTimerElapsed(object? state)
    {
        string? configPath;
        List<ConfigSetting>? settings;

        lock (_lock)
        {
            if (_disposed)
                return;

            configPath = _pendingConfigPath;
            settings = _pendingSettings;

            // Clear pending data
            _pendingConfigPath = null;
            _pendingSettings = null;
            _debounceTimer?.Dispose();
            _debounceTimer = null;
        }

        if (string.IsNullOrEmpty(configPath) || settings == null)
            return;

        await ExecuteSaveAsync(configPath, settings);
    }

    private async Task ExecuteSaveAsync(string configPath, List<ConfigSetting> settings)
    {
        try
        {
            await _configService.SaveConfigAsync(configPath, settings);

            SaveCompleted?.Invoke(this, new AutoSaveEventArgs
            {
                ConfigPath = configPath
            });
        }
        catch (Exception ex)
        {
            Console.WriteLine($"Auto-save failed: {ex.Message}");

            SaveFailed?.Invoke(this, new AutoSaveEventArgs
            {
                ConfigPath = configPath,
                Error = ex
            });
        }
    }

    public void Dispose()
    {
        lock (_lock)
        {
            if (_disposed)
                return;

            _disposed = true;
            _debounceTimer?.Dispose();
            _debounceTimer = null;
            _pendingConfigPath = null;
            _pendingSettings = null;
        }
    }
}
