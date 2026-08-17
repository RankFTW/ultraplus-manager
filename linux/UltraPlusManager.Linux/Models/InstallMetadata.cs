using System;
using System.Collections.Generic;

namespace UltraPlusManager.Linux.Models
{
    /// <summary>
    /// Metadata about an installed mod for a specific game.
    /// Used to track installed files for uninstallation.
    /// </summary>
    public class InstallMetadata
    {
        /// <summary>
        /// The version of the installed mod (e.g., "1.2.3").
        /// </summary>
        public string? Version { get; set; }

        /// <summary>
        /// The date and time when the mod was installed.
        /// </summary>
        public DateTime InstalledDate { get; set; }

        /// <summary>
        /// List of file paths that were installed as part of this mod.
        /// Used for uninstallation to remove all tracked files.
        /// </summary>
        public List<string> InstalledFiles { get; set; } = new();
    }
}
