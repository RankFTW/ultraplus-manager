using UltraPlusManager.Linux.Models;

namespace UltraPlusManager.Linux.Services;

/// <summary>
/// Loads and saves app-level user preferences (font size, hide descriptions, overlay hotkey).
/// </summary>
public interface IUserPreferencesService
{
    UserPreferences Load();
    void Save(UserPreferences preferences);
}
