using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using UltraPlusModManager.Models;

namespace UltraPlusModManager.Services
{
    // Discord substitutes underscores for spaces. Match the complete game portion so
    // a build for Code Vein 2 can never fall back to Code Vein.
    public sealed class DroppedMod : IDisposable
    {
        public string FileName { get; }
        public string LocalPath { get; }
        public Uri Attachment { get; }
        internal string DownloadedPath { get; set; }
        internal string ArchivePath => DownloadedPath ?? LocalPath;
        internal bool CanInspectStandalone => _normalizedName.Contains("ultraplus") || _normalizedName.Contains("ultra+");
        internal string StandaloneName { get; private set; }

        public void Dispose()
        {
            AtomicFile.SafeDelete(DownloadedPath);
            DownloadedPath = null;
        }

        internal bool DetectStandalone()
        {
            if (!CanInspectStandalone) return false;
            using var archive = ModArchive.Open(ArchivePath);
            StandaloneName = Ue4ssAddonLayout.Detect(archive.Files)?.Name;
            return StandaloneName != null;
        }

        internal static string Ue4ssDirectory(Game game)
        {
            var dir = GamePathService.GetUE4SSPath(game);
            return dir != null && File.Exists(Path.Combine(dir, "UE4SS.dll")) ? dir : null;
        }

        private readonly string _gameKey;
        private readonly string _normalizedName;

        public DroppedMod(string path, Uri attachment = null)
        {
            LocalPath = path;
            Attachment = attachment;
            FileName = attachment == null ? Path.GetFileName(path) : DiscordArchive.FileName(attachment);
            if (!ModArchive.HasSupportedExtension(FileName))
                throw new InvalidDataException("Drop a ZIP or 7z Ultra+ archive.");

            _normalizedName = Normalize(Path.GetFileNameWithoutExtension(FileName));
            var match = Regex.Match(Path.GetFileNameWithoutExtension(FileName),
                @"^(.+?)(?:ultra[\s._-]*(?:plus|\+)|u\+)(?=$|[\s._(+-]|v?\d)", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);
            _gameKey = match.Success ? Normalize(match.Groups[1].Value) : "";
            // Older releases used the prefix from game_configs/games/Cyberpunk2077.
            if (_gameKey == "cyberpunk") _gameKey = "cyberpunk2077";
        }

        private static string Normalize(string value) =>
            Regex.Replace(value ?? "", @"[\s._-]+", "").ToLowerInvariant();

        internal static bool ContainsUltraPlusFiles(IEnumerable<ModArchiveFile> files) =>
            files.Any(file =>
            {
                var path = file.FullName.Replace('\\', '/');
                // A readme or changelog alone is not a mod, even when named UltraPlus.
                var extension = Path.GetExtension(path).ToLowerInvariant();
                if (extension is "" or ".txt" or ".md" or ".rst" or ".pdf" or ".url") return false;
                return path.StartsWith("UltraPlusExtensions/", StringComparison.OrdinalIgnoreCase)
                    || path.Contains("/UltraPlusExtensions/", StringComparison.OrdinalIgnoreCase)
                    || Normalize(Path.GetFileNameWithoutExtension(path)).Contains("ultraplus");
            });

        // Only route named add-ons explicitly listed for this game to the add-on installer.
        public GameAddon FindAddon(Game game) => game.Config?.addons?.FirstOrDefault(addon =>
            !string.IsNullOrWhiteSpace(addon?.FileName) && _gameKey == Normalize(game.Name + addon.FileName));

        public bool Matches(Game game) => Matches(game, platformRequired: true);

        internal bool Matches(Game game, bool platformRequired)
        {
            if (StandaloneName != null)
                return !platformRequired || !_normalizedName.Contains("gamepass") || game.Platform == "GamePass";
            if (string.IsNullOrEmpty(_gameKey) || game.Config == null) return false;
            if (FindAddon(game) != null)
                return !platformRequired || !_normalizedName.Contains("gamepass") || game.Platform == "GamePass";
            var prefixes = game.Config.mod_filename_prefixes;
            if (prefixes?.Count > 0)
            {
                return prefixes.Any(prefix =>
                {
                    var key = Normalize(prefix);
                    if (key.EndsWith("ultraplus", StringComparison.Ordinal)) key = key[..^"ultraplus".Length];
                    return key == _gameKey && (!platformRequired || ModDownloadPlatformPolicy.Matches(_normalizedName, game.Platform, prefix));
                });
            }

            return (_gameKey == Normalize(game.Name) || _gameKey == Normalize(game.Config.game_name)
                || _gameKey == Normalize(game.Config.full_name))
                && (!platformRequired || ModDownloadPlatformPolicy.Matches(_normalizedName, game.Platform, null));
        }
    }
}
