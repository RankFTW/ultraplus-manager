using System.Threading.Tasks;

namespace UltraPlusManager.Linux.Services;

/// <summary>
/// Looks up a game's ProtonDB compatibility rating and links to its ProtonDB page.
/// </summary>
public interface IProtonDbService
{
    /// <summary>
    /// Fetches the ProtonDB compatibility tier for a Steam AppID (e.g. "platinum",
    /// "gold", "silver", "bronze", "borked", "native"). Returns null if the app has no
    /// AppID, no ProtonDB reports, or the request fails.
    /// </summary>
    Task<string?> GetTierAsync(string appId);

    /// <summary>
    /// Builds the ProtonDB page URL for a Steam AppID, where users can read
    /// compatibility reports and tips for running the game under Proton.
    /// </summary>
    string GetProtonDbUrl(string appId);
}
