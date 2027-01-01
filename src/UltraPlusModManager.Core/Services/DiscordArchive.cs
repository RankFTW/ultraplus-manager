#nullable enable
using System;
using System.IO;
using System.Linq;
using System.Net.Http;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;

namespace UltraPlusModManager.Services
{
    internal static class DiscordArchive
    {
        // A signed attachment must never redirect to an arbitrary download host.
        private static readonly HttpClient Client = new(new SocketsHttpHandler
        {
            AllowAutoRedirect = false,
            UseCookies = false,
            ConnectTimeout = TimeSpan.FromSeconds(15),
            PooledConnectionLifetime = TimeSpan.FromMinutes(2)
        }) { Timeout = TimeSpan.FromMinutes(10) };

        public static Uri? Parse(string? text)
        {
            if (string.IsNullOrWhiteSpace(text)) return null;
            text = text.Trim().TrimStart('\uFEFF');
            if (text.StartsWith('['))
            {
                using var lines = new StringReader(text);
                bool shortcut = false;
                while (lines.ReadLine() is { } line)
                {
                    line = line.Trim();
                    if (line.StartsWith('['))
                        shortcut = line.Equals("[InternetShortcut]", StringComparison.OrdinalIgnoreCase);
                    else if (shortcut && line.StartsWith("URL=", StringComparison.OrdinalIgnoreCase))
                    {
                        text = line[4..].Trim();
                        break;
                    }
                }
            }

            if (text.Any(char.IsControl) || !Uri.TryCreate(text, UriKind.Absolute, out var uri)
                || !IsAttachment(uri)) return null;
            return uri;
        }

        private static bool IsAttachment(Uri uri)
        {
            if (!uri.IsAbsoluteUri || uri.Scheme != Uri.UriSchemeHttps || !uri.IsDefaultPort
                || uri.UserInfo.Length != 0 || uri.Host is not ("cdn.discordapp.com" or "media.discordapp.net")
                || !Regex.IsMatch(uri.AbsolutePath, @"^/attachments/[0-9]+/[0-9]+/[^/]+$")) return false;

            var name = Uri.UnescapeDataString(uri.Segments[^1]);
            return name.Length <= 255 && !name.Any(char.IsControl)
                && name.IndexOfAny("<>:\"/\\|?*".ToCharArray()) < 0 && ModArchive.HasSupportedExtension(name)
                && !string.IsNullOrWhiteSpace(Path.GetFileNameWithoutExtension(name))
                && !Regex.IsMatch(name, @"^(CON|PRN|AUX|NUL|COM[1-9¹²³]|LPT[1-9¹²³]) *\.", RegexOptions.IgnoreCase);
        }

        public static string FileName(Uri uri) => IsAttachment(uri)
            ? Uri.UnescapeDataString(uri.Segments[^1])
            : throw new InvalidDataException("Drop a Discord attachment link to a ZIP or 7z archive.");

        public static Task DownloadAsync(Uri uri, string destination, CancellationToken token,
            IProgress<ArchiveTransferProgress>? progress = null)
            => DownloadAsync(Client, uri, destination, token, progress);

        internal static async Task DownloadAsync(HttpClient client, Uri uri, string destination,
            CancellationToken token, IProgress<ArchiveTransferProgress>? progress = null)
        {
            _ = FileName(uri);
            token.ThrowIfCancellationRequested();
            bool created = false;
            try
            {
                await using var output = new AttachmentFile(destination);
                created = true;
                await ArchiveDownload.CopyToAsync(client, uri.AbsoluteUri, output, 0, progress, token).ConfigureAwait(false);
                if (output.Length == 0) throw new InvalidDataException("The Discord attachment is empty.");
            }
            catch (Exception ex)
            {
                if (created) File.Delete(destination);
                // Signed query parameters must not appear in a dialog or log.
                if (ex is HttpRequestException)
                    throw new InvalidDataException("Could not download the Discord attachment. Try a fresh attachment link.");
                if (ex is OperationCanceledException && !token.IsCancellationRequested)
                    throw new TimeoutException("The Discord download timed out. Try again or drop the downloaded file.");
                throw;
            }
        }

        // Enforce the limit as bytes arrive, including chunked responses with no Content-Length.
        private sealed class AttachmentFile(string path)
            : FileStream(path, FileMode.CreateNew, FileAccess.Write, FileShare.None, 81920, useAsync: true)
        {
            public override ValueTask WriteAsync(ReadOnlyMemory<byte> buffer, CancellationToken cancellationToken = default)
            {
                if (Position + buffer.Length > 1024L * 1024 * 1024)
                    throw new InvalidDataException("Discord downloads are limited to 1 GiB. Drop the local archive instead.");
                return base.WriteAsync(buffer, cancellationToken);
            }
        }
    }
}
