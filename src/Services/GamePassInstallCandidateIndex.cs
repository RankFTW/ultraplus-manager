#nullable enable

using System;
using System.Collections.Generic;

namespace UltraPlusModManager.Services
{
    /// <summary>
    /// Correlates mutable Xbox install directories with package identities so optional
    /// packages can be excluded without disabling filesystem-based detection.
    /// </summary>
    public sealed class GamePassInstallCandidateIndex
    {
        private readonly Dictionary<string, string> _directoriesByIdentity = new(
            StringComparer.OrdinalIgnoreCase);
        private readonly List<(string DirectoryPath, string? IdentityName)> _candidates = new();
        private readonly HashSet<string> _optionalContentDirectories = new(
            StringComparer.OrdinalIgnoreCase);

        public void Add(string directoryPath, string? identityName)
        {
            if (string.IsNullOrWhiteSpace(directoryPath)) return;

            _candidates.Add((directoryPath, identityName));
            if (!string.IsNullOrWhiteSpace(identityName))
                _directoriesByIdentity[identityName] = directoryPath;
        }

        public bool TryGetDirectory(string? identityName, out string? directoryPath)
        {
            if (string.IsNullOrWhiteSpace(identityName))
            {
                directoryPath = null;
                return false;
            }

            return _directoriesByIdentity.TryGetValue(identityName, out directoryPath);
        }

        public void MarkOptionalPackage(string? identityName)
        {
            if (TryGetDirectory(identityName, out var directoryPath) && directoryPath != null)
                _optionalContentDirectories.Add(directoryPath);
        }

        public IEnumerable<(string DirectoryPath, string? IdentityName)> EnumerateBaseGameCandidates()
        {
            foreach (var candidate in _candidates)
            {
                if (!_optionalContentDirectories.Contains(candidate.DirectoryPath))
                    yield return candidate;
            }
        }
    }
}
