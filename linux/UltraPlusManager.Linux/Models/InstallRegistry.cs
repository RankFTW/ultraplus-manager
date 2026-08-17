using System.Collections.Generic;

namespace UltraPlusManager.Linux.Models
{
    /// <summary>
    /// Registry that tracks all installed mods across games.
    /// Persisted to install_registry.json in the Data folder.
    /// </summary>
    public class InstallRegistry
    {
        /// <summary>
        /// Dictionary mapping game names to their installation metadata.
        /// Key: Game name (e.g., "GameName")
        /// Value: Installation metadata including version and installed files
        /// </summary>
        public Dictionary<string, InstallMetadata> Installations { get; set; } = new();
    }
}
