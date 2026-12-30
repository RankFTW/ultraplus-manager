using System;
using System.Collections.Generic;
using System.Linq;

namespace UltraPlusModManager.Services
{
    public sealed class NewSettingsTracker
    {
        public Dictionary<string, HashSet<string>> KnownSettings { get; }
        private readonly Dictionary<string, HashSet<string>> _sessionNewSettings = new(StringComparer.OrdinalIgnoreCase);

        public NewSettingsTracker(Dictionary<string, HashSet<string>> knownSettings)
        {
            KnownSettings = new Dictionary<string, HashSet<string>>(StringComparer.OrdinalIgnoreCase);
            foreach (var pair in knownSettings)
                KnownSettings[pair.Key] = new HashSet<string>(pair.Value ?? new HashSet<string>(), StringComparer.OrdinalIgnoreCase);
        }

        public bool Observe(string gameKey, IEnumerable<string> keys)
        {
            var current = new HashSet<string>(keys.Where(key => !string.IsNullOrWhiteSpace(key)), StringComparer.OrdinalIgnoreCase);
            // An unavailable/empty configuration must not erase the last valid baseline.
            if (current.Count == 0) return false;
            if (!KnownSettings.TryGetValue(gameKey, out var previous))
            {
                KnownSettings[gameKey] = current;
                return true;
            }
            if (!_sessionNewSettings.TryGetValue(gameKey, out var added))
                _sessionNewSettings[gameKey] = added = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            added.UnionWith(current.Except(previous, StringComparer.OrdinalIgnoreCase));
            added.IntersectWith(current);
            if (previous.SetEquals(current)) return false;
            KnownSettings[gameKey] = current;
            return true;
        }

        public bool IsNew(string gameKey, string settingKey) =>
            gameKey != null && _sessionNewSettings.TryGetValue(gameKey, out var keys) && keys.Contains(settingKey);

        public void Dismiss(string gameKey) => _sessionNewSettings.Remove(gameKey);
    }
}