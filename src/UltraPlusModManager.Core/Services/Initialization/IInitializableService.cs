using System.Threading;
using System.Threading.Tasks;

namespace UltraPlusModManager.Services.Initialization;

/// <summary>
/// Interface for services that require asynchronous initialization.
/// Services implementing this interface can be orchestrated by the AppInitializer
/// to ensure proper initialization order and dependency management.
/// </summary>
public interface IInitializableService
{
    /// <summary>
    /// Asynchronously initializes the service.
    /// This method should be called once during application startup.
    /// </summary>
    /// <param name="cancellationToken">Token to cancel the initialization operation.</param>
    /// <returns>A task representing the asynchronous initialization operation.</returns>
    Task InitializeAsync(CancellationToken cancellationToken = default);

    /// <summary>
    /// Gets a value indicating whether the service has been successfully initialized.
    /// </summary>
    bool IsInitialized { get; }
}
