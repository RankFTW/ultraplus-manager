using System.Threading;
using System.Threading.Tasks;
using UltraPlusManager.Linux.Models;

namespace UltraPlusManager.Linux.Services;

/// <summary>
/// Updates UE4SS.dll for a game that already has UltraPlus + UE4SS installed,
/// pulling the latest build from the UE4SS "experimental-latest" GitHub release.
/// </summary>
public interface IUE4SSUpdateService
{
    /// <summary>
    /// Downloads the latest UE4SS build (or reuses the cached one) and replaces
    /// only UE4SS.dll in the game's UE4SS folder.
    /// </summary>
    Task<UE4SSUpdateResult> UpdateGameAsync(Game game, CancellationToken cancellationToken = default);
}
