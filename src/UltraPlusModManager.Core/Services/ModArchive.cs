#nullable enable
using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Threading;
using SharpCompress.Archives;
using SharpCompress.Archives.SevenZip;

namespace UltraPlusModManager.Services
{
    /// <summary>
    /// A file stored in a <see cref="ModArchive"/>. <see cref="FullName"/> is the archive's own
    /// entry path; destination mapping and path-safety checks stay with the installer.
    /// </summary>
    public sealed record ModArchiveFile(string FullName, long Length);

    /// <summary>
    /// Read-only view of a mod or add-on package in either supported format (ZIP or 7z).
    /// The format is detected from the file signature, not the name, so downloaded temp files and
    /// renamed packages install the same way. Directory entries are never exposed.
    /// </summary>
    public sealed class ModArchive : IDisposable
    {
        /// <summary>File extensions offered for download and accepted by local-file pickers.</summary>
        public static readonly IReadOnlyList<string> SupportedExtensions = new[] { ".zip", ".7z" };

        private const int FileBufferSize = 81920;

        private readonly Stream _stream;
        private readonly ZipArchive? _zip;
        private readonly IArchive? _sevenZip;
        private readonly List<ZipArchiveEntry> _zipFiles = new();

        public static bool HasSupportedExtension(string fileName) =>
            !string.IsNullOrEmpty(fileName) &&
            SupportedExtensions.Any(extension => fileName.EndsWith(extension, StringComparison.OrdinalIgnoreCase));

        public static ModArchive Open(string path) =>
            new(new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read, FileBufferSize));

        public static ModArchive Open(byte[] data) => new(new MemoryStream(data, writable: false));

        private ModArchive(Stream stream)
        {
            _stream = stream;
            try
            {
                var isSevenZip = SevenZipArchive.IsSevenZipFile(stream);
                stream.Position = 0;

                if (isSevenZip)
                {
                    _sevenZip = SevenZipArchive.OpenArchive(stream);
                    Files = _sevenZip.Entries
                        .Where(entry => !entry.IsDirectory)
                        .Select(entry => new ModArchiveFile(entry.Key ?? string.Empty, entry.Size))
                        .ToList();
                }
                else
                {
                    _zip = new ZipArchive(stream, ZipArchiveMode.Read);
                    _zipFiles.AddRange(_zip.Entries.Where(entry => !IsZipDirectory(entry)));
                    Files = _zipFiles.Select(entry => new ModArchiveFile(entry.FullName, entry.Length)).ToList();
                }

                long totalLength = 0;
                foreach (var file in Files)
                {
                    if (file.Length < 0)
                        throw new InvalidDataException($"Archive entry '{file.FullName}' has a negative size.");
                    totalLength = checked(totalLength + file.Length);
                }
                TotalLength = totalLength;
            }
            catch
            {
                Dispose();
                throw;
            }
        }

        /// <summary>Every file in archive order. Reading this never decompresses anything.</summary>
        public IReadOnlyList<ModArchiveFile> Files { get; } = Array.Empty<ModArchiveFile>();

        /// <summary>Sum of the uncompressed sizes of <see cref="Files"/>.</summary>
        public long TotalLength { get; }

        /// <summary>
        /// Visits every file once, in archive order. The callback receives an opener for that file's
        /// content, valid only until the callback returns; not calling it skips the file. 7z archives
        /// are often solid, so their files are decoded in one sequential pass instead of re-decoding
        /// the block for each file.
        /// Progress counts uncompressed bytes read through the opened streams against
        /// <see cref="TotalLength"/>; a skipped file counts as complete once its callback returns.
        /// Cancellation throws <see cref="OperationCanceledException"/> between files and between
        /// reads of an opened stream, so a large file stops promptly.
        /// </summary>
        public void ReadFiles(
            Action<ModArchiveFile, Func<Stream>> read,
            IProgress<ArchiveTransferProgress>? progress = null,
            CancellationToken cancellationToken = default)
        {
            var reporter = new ArchiveTransferProgressReporter(ArchiveTransferStage.Extracting, TotalLength, progress);
            var tracked = progress != null || cancellationToken.CanBeCanceled;
            long completed = 0;
            reporter.Report(completed);

            void Visit(ModArchiveFile file, Func<Stream> open)
            {
                cancellationToken.ThrowIfCancellationRequested();
                var fileStart = completed;
                read(file, !tracked
                    ? open
                    : () => new TrackedReadStream(open(), bytesRead => reporter.Report(fileStart + bytesRead), cancellationToken));
                completed = fileStart + file.Length;
                reporter.Report(completed);
            }

            if (_sevenZip != null)
            {
                using var reader = _sevenZip.ExtractAllEntries();

                // Disposing a partly read SharpCompress entry stream decodes the rest of the entry
                // to reach the next one, unless the reader is cancelled. For a multi-GB file that
                // kept a cancelled install busy for minutes, so abandon the reader immediately.
                using var abandonOnCancel = cancellationToken.Register(reader.Cancel);
                try
                {
                    while (reader.MoveToNextEntry())
                    {
                        var entry = reader.Entry;
                        if (entry.IsDirectory) continue;
                        Visit(new ModArchiveFile(entry.Key ?? string.Empty, entry.Size), reader.OpenEntryStream);
                    }
                }
                catch (SharpCompress.Common.ReaderCancelledException)
                {
                    // Cancelled between files: MoveToNextEntry refuses an abandoned reader.
                    cancellationToken.ThrowIfCancellationRequested();
                    throw;
                }
            }
            else
            {
                foreach (var entry in _zipFiles)
                {
                    Visit(new ModArchiveFile(entry.FullName, entry.Length), entry.Open);
                }
            }

            reporter.Complete(completed);
        }

        public void Dispose()
        {
            _zip?.Dispose();
            _sevenZip?.Dispose();
            _stream.Dispose();
        }

        private static bool IsZipDirectory(ZipArchiveEntry entry) =>
            entry.FullName.EndsWith("/", StringComparison.Ordinal) ||
            entry.FullName.EndsWith("\\", StringComparison.Ordinal);

        /// <summary>
        /// Read-only pass-through that reports the running count of bytes read and stops with
        /// <see cref="OperationCanceledException"/> once cancellation is requested.
        /// </summary>
        private sealed class TrackedReadStream : Stream
        {
            private readonly Stream _inner;
            private readonly Action<long> _onRead;
            private readonly CancellationToken _cancellationToken;
            private long _bytesRead;

            public TrackedReadStream(Stream inner, Action<long> onRead, CancellationToken cancellationToken)
            {
                _inner = inner;
                _onRead = onRead;
                _cancellationToken = cancellationToken;
            }

            public override bool CanRead => true;
            public override bool CanSeek => false;
            public override bool CanWrite => false;
            public override long Length => _inner.Length;

            public override long Position
            {
                get => _bytesRead;
                set => throw new NotSupportedException();
            }

            public override int Read(byte[] buffer, int offset, int count)
            {
                _cancellationToken.ThrowIfCancellationRequested();
                return Advance(_inner.Read(buffer, offset, count));
            }

            public override int Read(Span<byte> buffer)
            {
                _cancellationToken.ThrowIfCancellationRequested();
                return Advance(_inner.Read(buffer));
            }

            public override async System.Threading.Tasks.ValueTask<int> ReadAsync(
                Memory<byte> buffer,
                CancellationToken cancellationToken = default)
            {
                _cancellationToken.ThrowIfCancellationRequested();
                cancellationToken.ThrowIfCancellationRequested();
                if (!cancellationToken.CanBeCanceled)
                {
                    return Advance(await _inner.ReadAsync(buffer, _cancellationToken));
                }
                if (!_cancellationToken.CanBeCanceled)
                {
                    return Advance(await _inner.ReadAsync(buffer, cancellationToken));
                }

                using var linked = CancellationTokenSource.CreateLinkedTokenSource(_cancellationToken, cancellationToken);
                return Advance(await _inner.ReadAsync(buffer, linked.Token));
            }

            public override void Flush()
            {
            }

            public override long Seek(long offset, SeekOrigin origin) => throw new NotSupportedException();
            public override void SetLength(long value) => throw new NotSupportedException();
            public override void Write(byte[] buffer, int offset, int count) => throw new NotSupportedException();

            protected override void Dispose(bool disposing)
            {
                if (disposing) _inner.Dispose();
                base.Dispose(disposing);
            }

            private int Advance(int read)
            {
                if (read > 0)
                {
                    _bytesRead += read;
                    _onRead(_bytesRead);
                }

                return read;
            }
        }
    }
}
