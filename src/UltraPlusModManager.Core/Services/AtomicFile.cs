#nullable enable
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using System.Threading;
using System.Threading.Tasks;

namespace UltraPlusModManager.Services
{
    /// <summary>
    /// Shared file-safety, atomic-write, URL-allowlist, and SHA-256 verification helpers.
    /// </summary>
    public static class AtomicFile
    {
        private const int BufferSize = 81920;
        private const int MoveMaxAttempts = 5;

        /// <summary>
        /// Reads a UTF-8 text file allowing concurrent readers, writers, and atomic replacement
        /// (<see cref="FileShare.Delete"/>) so reads never cause sharing violations during <see cref="File.Move"/>.
        /// </summary>
        public static async Task<string> ReadAllTextSharedAsync(string path, CancellationToken cancellationToken = default)
        {
            await using var stream = new FileStream(
                path,
                FileMode.Open,
                FileAccess.Read,
                FileShare.ReadWrite | FileShare.Delete,
                BufferSize,
                useAsync: true);
            using var reader = new StreamReader(stream, Encoding.UTF8, detectEncodingFromByteOrderMarks: true);
            return await reader.ReadToEndAsync(cancellationToken).ConfigureAwait(false);
        }

        private static void MoveWithRetry(string sourcePath, string destinationPath)
        {
            for (var attempt = 1; ; attempt++)
            {
                try
                {
                    ClearReadOnly(destinationPath);
                    File.Move(sourcePath, destinationPath, overwrite: true);
                    return;
                }
                catch (Exception ex) when (attempt < MoveMaxAttempts && IsTransientMoveFailure(ex))
                {
                    Thread.Sleep(15 * attempt);
                }
            }
        }

        private static async Task MoveWithRetryAsync(string sourcePath, string destinationPath, CancellationToken cancellationToken)
        {
            for (var attempt = 1; ; attempt++)
            {
                try
                {
                    ClearReadOnly(destinationPath);
                    File.Move(sourcePath, destinationPath, overwrite: true);
                    return;
                }
                catch (Exception ex) when (attempt < MoveMaxAttempts && IsTransientMoveFailure(ex))
                {
                    await Task.Delay(15 * attempt, cancellationToken).ConfigureAwait(false);
                }
            }
        }

        private static bool IsTransientMoveFailure(Exception ex) =>
            ex is IOException || ex is UnauthorizedAccessException;

        public static void ClearReadOnly(string path)
        {
            if (string.IsNullOrEmpty(path)) return;
            try
            {
                if (!File.Exists(path)) return;
                var attrs = File.GetAttributes(path);
                if ((attrs & FileAttributes.ReadOnly) != 0)
                    File.SetAttributes(path, attrs & ~FileAttributes.ReadOnly);
            }
            catch
            {
                // Best effort — the following file operation will surface any real permission error.
            }
        }

        public static void SafeDelete(string? path)
        {
            if (string.IsNullOrEmpty(path)) return;
            try
            {
                if (!File.Exists(path)) return;
                ClearReadOnly(path);
                File.Delete(path);
            }
            catch
            {
                // Best effort cleanup so callers' primary exceptions are never masked.
            }
        }

        public static void WriteAllText(string path, string content, Encoding? encoding = null)
        {
            var directory = Path.GetDirectoryName(path);
            if (!string.IsNullOrEmpty(directory))
                Directory.CreateDirectory(directory);

            var tempPath = CreateTempSiblingPath(path);
            try
            {
                if (encoding != null)
                    File.WriteAllText(tempPath, content, encoding);
                else
                    File.WriteAllText(tempPath, content);

                MoveWithRetry(tempPath, path);
            }
            finally
            {
                SafeDelete(tempPath);
            }
        }

        public static async Task WriteAllTextAsync(string path, string content, Encoding? encoding = null, CancellationToken cancellationToken = default)
        {
            var directory = Path.GetDirectoryName(path);
            if (!string.IsNullOrEmpty(directory))
                Directory.CreateDirectory(directory);

            var tempPath = CreateTempSiblingPath(path);
            try
            {
                if (encoding != null)
                    await File.WriteAllTextAsync(tempPath, content, encoding, cancellationToken).ConfigureAwait(false);
                else
                    await File.WriteAllTextAsync(tempPath, content, cancellationToken).ConfigureAwait(false);

                await MoveWithRetryAsync(tempPath, path, cancellationToken).ConfigureAwait(false);
            }
            finally
            {
                SafeDelete(tempPath);
            }
        }

        public static void WriteAllLines(string path, IEnumerable<string> lines)
        {
            var directory = Path.GetDirectoryName(path);
            if (!string.IsNullOrEmpty(directory))
                Directory.CreateDirectory(directory);

            var tempPath = CreateTempSiblingPath(path);
            try
            {
                File.WriteAllLines(tempPath, lines);
                MoveWithRetry(tempPath, path);
            }
            finally
            {
                SafeDelete(tempPath);
            }
        }

        public static async Task WriteAllBytesAsync(string path, byte[] bytes, CancellationToken cancellationToken = default)
        {
            var directory = Path.GetDirectoryName(path);
            if (!string.IsNullOrEmpty(directory))
                Directory.CreateDirectory(directory);

            var tempPath = CreateTempSiblingPath(path);
            try
            {
                await File.WriteAllBytesAsync(tempPath, bytes, cancellationToken).ConfigureAwait(false);
                await MoveWithRetryAsync(tempPath, path, cancellationToken).ConfigureAwait(false);
            }
            finally
            {
                SafeDelete(tempPath);
            }
        }

        public static void WriteStream(string path, Stream source)
        {
            var directory = Path.GetDirectoryName(path);
            if (!string.IsNullOrEmpty(directory))
                Directory.CreateDirectory(directory);

            var tempPath = CreateTempSiblingPath(path);
            try
            {
                using (var output = new FileStream(tempPath, FileMode.Create, FileAccess.Write, FileShare.None, BufferSize))
                {
                    source.CopyTo(output);
                }

                MoveWithRetry(tempPath, path);
            }
            finally
            {
                SafeDelete(tempPath);
            }
        }

        public static void CopyFileAtomically(string sourcePath, string destinationPath)
        {
            var directory = Path.GetDirectoryName(destinationPath);
            if (!string.IsNullOrEmpty(directory))
                Directory.CreateDirectory(directory);

            var tempPath = CreateTempSiblingPath(destinationPath);
            try
            {
                File.Copy(sourcePath, tempPath, overwrite: true);
                ClearReadOnly(tempPath);
                MoveWithRetry(tempPath, destinationPath);
            }
            finally
            {
                SafeDelete(tempPath);
            }
        }

        public static async Task<string> ComputeSha256HexAsync(string filePath, CancellationToken cancellationToken = default)
        {
            await using var stream = new FileStream(
                filePath, FileMode.Open, FileAccess.Read, FileShare.Read, BufferSize, useAsync: true);
            var hash = await SHA256.HashDataAsync(stream, cancellationToken).ConfigureAwait(false);
            return Convert.ToHexString(hash);
        }

        public static async Task<bool> VerifySha256Async(string filePath, string expectedSha256, CancellationToken cancellationToken = default)
        {
            if (string.IsNullOrWhiteSpace(expectedSha256)) return true;
            var actual = await ComputeSha256HexAsync(filePath, cancellationToken).ConfigureAwait(false);
            return string.Equals(actual, expectedSha256.Trim(), StringComparison.OrdinalIgnoreCase);
        }

        public static bool IsTrustedHttpsUrl(string? url, params string[] allowedHosts)
        {
            if (string.IsNullOrWhiteSpace(url)) return false;
            if (!Uri.TryCreate(url, UriKind.Absolute, out var uri)) return false;
            if (!string.Equals(uri.Scheme, Uri.UriSchemeHttps, StringComparison.OrdinalIgnoreCase)) return false;
            if (allowedHosts == null || allowedHosts.Length == 0) return true;

            var host = uri.Host;
            return allowedHosts.Any(allowed =>
                host.Equals(allowed, StringComparison.OrdinalIgnoreCase) ||
                host.EndsWith("." + allowed, StringComparison.OrdinalIgnoreCase));
        }

        private static string CreateTempSiblingPath(string targetPath) =>
            $"{targetPath}.{Guid.NewGuid():N}.tmp";
    }
}
