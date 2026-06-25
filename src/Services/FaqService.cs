using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Text.Json;
using UltraPlusModManager.Models;

namespace UltraPlusModManager.Services
{
    /// <summary>
    /// Loads the frequently-asked-questions content for the FAQ dialog.
    /// Loads entries from the local cache (priority 1) or the embedded resource (priority 2/fallback),
    /// mirroring how description overrides and UI categories are sourced so the file can be updated
    /// over the air without shipping a new build.
    /// </summary>
    public class FaqService
    {
        private const string CacheFileName = "faq.json";
        private const string EmbeddedResourceName = "UltraPlusModManager.src.Data.UltraPlusSettings_FAQ.json";

        private static readonly JsonSerializerOptions SerializerOptions = new()
        {
            AllowTrailingCommas = true,
            PropertyNameCaseInsensitive = true
        };

        private List<FaqEntry> _entries;
        private string _dataSource;

        public FaqService()
        {
            _entries = new List<FaqEntry>();
            _dataSource = "Empty";
            LoadEntries();
        }

        /// <summary>
        /// Indicates where the current entries came from ("Cache", "Embedded", or "Empty").
        /// </summary>
        public string DataSource => _dataSource;

        /// <summary>
        /// Returns the FAQ entries in display order. Never returns null.
        /// </summary>
        public IReadOnlyList<FaqEntry> GetEntries() => _entries;

        /// <summary>
        /// Reloads entries from cache or embedded resource. Call after downloading an updated faq.json.
        /// </summary>
        public void Reload() => LoadEntries();

        /// <summary>
        /// Returns the first FAQ entry whose question contains the given keyword (case-insensitive),
        /// or null when none match. Used to surface a specific FAQ answer in context elsewhere.
        /// </summary>
        public FaqEntry FindByQuestionContains(string keyword)
        {
            if (string.IsNullOrWhiteSpace(keyword))
                return null;

            return _entries.FirstOrDefault(e =>
                e.Question != null &&
                e.Question.Contains(keyword, StringComparison.OrdinalIgnoreCase));
        }

        private void LoadEntries()
        {
            // Priority 1: Local cache
            var cachePath = Path.Combine(PathService.GetDataPath(), CacheFileName);
            if (File.Exists(cachePath) && TryLoadFromFile(cachePath))
            {
                _dataSource = "Cache";
                Debug.WriteLine($"FaqService: Loaded {_entries.Count} entries from cache");
                return;
            }

            if (File.Exists(cachePath))
                Debug.WriteLine("FaqService: Cache file invalid, falling back to embedded resource");

            // Priority 2: Embedded resource
            if (LoadFromEmbeddedResource())
            {
                _dataSource = "Embedded";
                Debug.WriteLine($"FaqService: Loaded {_entries.Count} entries from embedded resource");
                return;
            }

            _dataSource = "Empty";
            _entries = new List<FaqEntry>();
            Debug.WriteLine("FaqService: No entries loaded, using empty list");
        }

        private bool TryLoadFromFile(string path)
        {
            try
            {
                var json = File.ReadAllText(path);
                var loaded = JsonSerializer.Deserialize<List<FaqEntry>>(json, SerializerOptions);
                return AssignIfValid(loaded);
            }
            catch (Exception ex)
            {
                Debug.WriteLine($"FaqService: Failed to load from file '{path}': {ex.Message}");
                return false;
            }
        }

        private bool LoadFromEmbeddedResource()
        {
            try
            {
                var assembly = Assembly.GetExecutingAssembly();
                using var stream = assembly.GetManifestResourceStream(EmbeddedResourceName);

                if (stream == null)
                {
                    Debug.WriteLine($"FaqService: Embedded resource '{EmbeddedResourceName}' not found");
                    return false;
                }

                var loaded = JsonSerializer.Deserialize<List<FaqEntry>>(stream, SerializerOptions);
                return AssignIfValid(loaded);
            }
            catch (Exception ex)
            {
                Debug.WriteLine($"FaqService: Failed to load from embedded resource: {ex.Message}");
                return false;
            }
        }

        /// <summary>
        /// Accepts the deserialized list only if it is non-null and contains usable entries
        /// (skipping any with an empty question or answer).
        /// </summary>
        private bool AssignIfValid(List<FaqEntry> loaded)
        {
            if (loaded == null)
                return false;

            var valid = new List<FaqEntry>();
            foreach (var entry in loaded)
            {
                if (entry != null && !string.IsNullOrWhiteSpace(entry.Question) && !string.IsNullOrWhiteSpace(entry.Answer))
                    valid.Add(entry);
            }

            if (valid.Count == 0)
                return false;

            _entries = valid;
            return true;
        }
    }
}
