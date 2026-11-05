#nullable enable
using System;
using System.Collections.Generic;
using System.IO;
using System.Threading;

namespace UltraPlusModManager.Services
{
    /// <summary>
    /// Writes extracted archive files so a cancelled or failed install can be undone: a file that
    /// already exists is renamed aside before it is replaced, and <see cref="Rollback"/> deletes
    /// everything written and puts those files back. <see cref="Commit"/> discards the backups.
    /// Disposing without committing rolls back, so a <c>using</c> scope is safe on any exit.
    /// The rename stays on the same volume, so backups cost no extra disk space.
    /// </summary>
    public sealed class ArchiveInstallTransaction : IDisposable
    {
        private const string BackupSuffix = ".umm-backup";

        private static readonly StringComparer PathComparer =
            OperatingSystem.IsWindows() ? StringComparer.OrdinalIgnoreCase : StringComparer.Ordinal;

        private readonly List<string> _writtenFiles = new();
        private readonly HashSet<string> _writtenSet = new(PathComparer);
        private readonly List<(string Original, string Backup)> _backups = new();
        private bool _finished;

        /// <summary>Destination paths written so far, in order, each listed once.</summary>
        public IReadOnlyList<string> WrittenFiles => _writtenFiles;

        /// <summary>
        /// Writes <paramref name="content"/> to <paramref name="destinationPath"/>, creating its
        /// directory. Cancellation is checked before the file is touched; streams from
        /// <see cref="ModArchive.ReadFiles"/> also honour it while being read.
        /// </summary>
        public void WriteFile(string destinationPath, Stream content, CancellationToken cancellationToken = default)
        {
            if (_finished) throw new InvalidOperationException("The install transaction has already finished.");
            cancellationToken.ThrowIfCancellationRequested();

            var directory = Path.GetDirectoryName(destinationPath);
            if (!string.IsNullOrEmpty(directory))
            {
                Directory.CreateDirectory(directory);
            }

            // An archive can map two entries to one path; only the original file is backed up.
            if (_writtenSet.Add(destinationPath))
            {
                if (File.Exists(destinationPath))
                {
                    var backupPath = destinationPath + BackupSuffix;
                    File.Move(destinationPath, backupPath, overwrite: true);
                    _backups.Add((destinationPath, backupPath));
                }

                _writtenFiles.Add(destinationPath);
            }

            using var output = new FileStream(destinationPath, FileMode.Create, FileAccess.Write, FileShare.None, bufferSize: 81920);
            content.CopyTo(output);
        }

        public void Commit()
        {
            if (_finished) return;
            _finished = true;

            foreach (var (_, backupPath) in _backups)
            {
                try { File.Delete(backupPath); } catch { }
            }
        }

        /// <summary>Best effort: every file is attempted even if an earlier one fails.</summary>
        public void Rollback()
        {
            if (_finished) return;
            _finished = true;

            for (var i = _writtenFiles.Count - 1; i >= 0; i--)
            {
                try { if (File.Exists(_writtenFiles[i])) File.Delete(_writtenFiles[i]); } catch { }
            }

            foreach (var (originalPath, backupPath) in _backups)
            {
                try { File.Move(backupPath, originalPath, overwrite: true); } catch { }
            }
        }

        public void Dispose() => Rollback();
    }
}
