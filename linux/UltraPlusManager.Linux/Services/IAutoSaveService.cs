using System;
using System.Collections.Generic;
using UltraPlusManager.Linux.Models;

namespace UltraPlusManager.Linux.Services;

/// <summary>
/// Event arguments for auto-save operations.
/// </summary>
public class AutoSaveEventArgs : EventArgs
{
    /// <summary>
    /// Path to the configuration file that was saved.
    /// </summary>
    public string ConfigPath { get; set; } = string.Empty;

    /// <summary>
    /// Error that occurred during save, if any.
    /// </summary>
    public Exception? Error { get; set; }
}

/// <summary>
/// Service for automatically saving configuration changes with debounce.
/// </summary>
public interface IAutoSaveService
{
    /// <summary>
    /// Schedules a save operation with debounce (500ms delay).
    /// If a save is already pending, it will be cancelled and rescheduled.
    /// </summary>
    /// <param name="configPath">Path to the configuration file</param>
    /// <param name="settings">Settings to save</param>
    void ScheduleSave(string configPath, List<ConfigSetting> settings);

    /// <summary>
    /// Cancels any pending save operation.
    /// </summary>
    void CancelPendingSave();

    /// <summary>
    /// Raised when a save operation completes successfully.
    /// </summary>
    event EventHandler<AutoSaveEventArgs>? SaveCompleted;

    /// <summary>
    /// Raised when a save operation fails.
    /// </summary>
    event EventHandler<AutoSaveEventArgs>? SaveFailed;
}
