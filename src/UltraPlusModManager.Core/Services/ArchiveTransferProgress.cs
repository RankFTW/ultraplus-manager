#nullable enable
using System;
using System.Buffers;
using System.IO;
using System.Net.Http;
using System.Threading;
using System.Threading.Tasks;

namespace UltraPlusModManager.Services
{
    public enum ArchiveTransferStage
    {
        Downloading,
        Extracting
    }

    /// <summary>
    /// Progress of downloading or extracting a mod/add-on archive. <see cref="TotalBytes"/> is 0
    /// when the size is unknown (a download without Content-Length or manifest size).
    /// </summary>
    public readonly record struct ArchiveTransferProgress(ArchiveTransferStage Stage, long CompletedBytes, long TotalBytes)
    {
        public bool IsDeterminate => TotalBytes > 0;

        public double Percent => IsDeterminate ? Math.Min(100.0, CompletedBytes * 100.0 / TotalBytes) : 0;

        public string Describe()
        {
            var verb = Stage == ArchiveTransferStage.Downloading ? "Downloading" : "Extracting";
            var completed = CompletedBytes / (1024.0 * 1024.0);
            if (!IsDeterminate)
            {
                return $"{verb}: {completed:F1} MB";
            }

            var total = TotalBytes / (1024.0 * 1024.0);
            // Floor, not round: "100%" must only appear once the transfer is actually done.
            return $"{verb}: {completed:F1} MB / {total:F1} MB ({Math.Floor(Percent):F0}%)";
        }
    }

    /// <summary>
    /// Forwards progress at most every 0.5% (and never under 256 KiB) so large transfers do not
    /// flood the UI thread, while always delivering the first and final values.
    /// </summary>
    internal sealed class ArchiveTransferProgressReporter
    {
        private const long MinimumStep = 256 * 1024;

        private readonly ArchiveTransferStage _stage;
        private readonly long _totalBytes;
        private readonly IProgress<ArchiveTransferProgress>? _progress;
        private readonly long _step;
        private long _lastReported = -1;

        public ArchiveTransferProgressReporter(ArchiveTransferStage stage, long totalBytes, IProgress<ArchiveTransferProgress>? progress)
        {
            _stage = stage;
            _totalBytes = Math.Max(0, totalBytes);
            _progress = progress;
            _step = Math.Max(_totalBytes / 200, MinimumStep);
        }

        public void Report(long completedBytes)
        {
            if (_progress == null) return;

            var isFirst = _lastReported < 0;
            var isFinal = _totalBytes > 0 && completedBytes >= _totalBytes && _lastReported < _totalBytes;
            if (!isFirst && !isFinal && completedBytes - _lastReported < _step) return;

            _lastReported = completedBytes;
            _progress.Report(new ArchiveTransferProgress(_stage, completedBytes, _totalBytes));
        }

        /// <summary>Delivers the final value even when it fell inside the last throttle window.</summary>
        public void Complete(long completedBytes)
        {
            if (_progress == null || completedBytes == _lastReported) return;

            _lastReported = completedBytes;
            _progress.Report(new ArchiveTransferProgress(_stage, completedBytes, _totalBytes));
        }
    }

    public static class ArchiveDownload
    {
        private const int BufferSize = 81920;

        /// <summary>
        /// Downloads <paramref name="url"/> into memory with progress; see <see cref="CopyToAsync"/>.
        /// </summary>
        public static async Task<byte[]> DownloadBytesAsync(
            HttpClient client,
            string url,
            long expectedBytes,
            IProgress<ArchiveTransferProgress>? progress,
            CancellationToken cancellationToken = default)
        {
            using var data = new MemoryStream(expectedBytes is > 0 and <= int.MaxValue ? (int)expectedBytes : 0);
            await CopyToAsync(client, url, data, expectedBytes, progress, cancellationToken);

            // The manifest size usually matches exactly, so the buffer can be handed out uncopied.
            return data.Length == data.Capacity ? data.GetBuffer() : data.ToArray();
        }

        /// <summary>
        /// Streams <paramref name="url"/> into <paramref name="destination"/>, reporting progress.
        /// The response's Content-Length is the total; <paramref name="expectedBytes"/> (the
        /// manifest size) is used when the server omits it. The client's Timeout bounds the whole
        /// transfer, as it would for a buffered GetByteArrayAsync; an infinite Timeout means none.
        /// </summary>
        public static async Task CopyToAsync(
            HttpClient client,
            string url,
            Stream destination,
            long expectedBytes,
            IProgress<ArchiveTransferProgress>? progress,
            CancellationToken cancellationToken = default)
        {
            // HttpClient.Timeout stops applying once headers arrive when streaming the body.
            using var transfer = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
            if (client.Timeout != Timeout.InfiniteTimeSpan)
            {
                transfer.CancelAfter(client.Timeout);
            }

            var token = transfer.Token;
            using var response = await client.GetAsync(url, HttpCompletionOption.ResponseHeadersRead, token);
            response.EnsureSuccessStatusCode();

            var reporter = new ArchiveTransferProgressReporter(
                ArchiveTransferStage.Downloading,
                response.Content.Headers.ContentLength ?? expectedBytes,
                progress);

            using var content = await response.Content.ReadAsStreamAsync(token);
            var buffer = ArrayPool<byte>.Shared.Rent(BufferSize);
            try
            {
                long downloaded = 0;
                reporter.Report(downloaded);

                int read;
                while ((read = await content.ReadAsync(buffer.AsMemory(0, BufferSize), token)) > 0)
                {
                    await destination.WriteAsync(buffer.AsMemory(0, read), token);
                    downloaded += read;
                    reporter.Report(downloaded);
                }

                reporter.Complete(downloaded);
            }
            finally
            {
                ArrayPool<byte>.Shared.Return(buffer);
            }
        }
    }
}
