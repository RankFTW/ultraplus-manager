#nullable enable

namespace UltraPlusModManager.Services
{
    /// <summary>
    /// Selects the installed Ultra+ version from detected installation data.
    /// UE4SS packages provide a version file; packages without it fall back to
    /// the manager's internal install registry.
    /// </summary>
    public static class UltraPlusVersionResolver
    {
        public static string Resolve(
            string? versionFileVersion,
            string? installRegistryVersion)
        {
            return Normalize(versionFileVersion) ??
                   Normalize(installRegistryVersion) ??
                   "Unknown";
        }

        private static string? Normalize(string? version)
        {
            return string.IsNullOrWhiteSpace(version) ? null : version.Trim();
        }
    }
}