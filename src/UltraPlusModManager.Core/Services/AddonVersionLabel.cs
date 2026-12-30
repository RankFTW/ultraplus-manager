#nullable enable
using System.IO;
using System.Text.RegularExpressions;

namespace UltraPlusModManager.Services
{
    /// <summary>
    /// Turns the archive file name stored as an add-on's registry version
    /// ("Game AddonName Ultra Plus v1.0.0.7z") into the label shown in the UI ("v1.0.0").
    /// </summary>
    public static class AddonVersionLabel
    {
        private static readonly Regex VersionPattern = new(@"v([\d\.]+(?:[-_][\w\d]+)?)", RegexOptions.Compiled);

        public static string? FromRegistryVersion(string? registryVersion)
        {
            if (string.IsNullOrEmpty(registryVersion)) return null;

            // Drop the archive extension first: the "7" of ".7z" would otherwise read as a version digit.
            var name = ModArchive.HasSupportedExtension(registryVersion)
                ? Path.GetFileNameWithoutExtension(registryVersion)
                : registryVersion;

            var match = VersionPattern.Match(name);
            return match.Success ? "v" + match.Groups[1].Value.TrimEnd('.') : null;
        }
    }
}
