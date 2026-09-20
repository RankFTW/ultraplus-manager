using System;
using System.IO;
using System.Net.Http;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;

namespace UltraPlusModManager.Services
{
    public sealed class SteamArtworkService
    {
        private const int MaximumImageBytes = 5 * 1024 * 1024;
        private static readonly string[] ArtworkPriority =
        {
            "library_600x900.jpg", "library_capsule.jpg", "library_hero.jpg", "header.jpg"
        };
        private readonly HttpClient _client;
        private readonly SemaphoreSlim _downloadLock = new(1, 1);

        public SteamArtworkService(HttpClient client) => _client = client;

        public async Task<bool> DownloadMissingAsync(string appId, string destination, CancellationToken cancellationToken = default)
        {
            if (!SteamManifestIndex.IsValidAppId(appId)) return false;
            await _downloadLock.WaitAsync(cancellationToken);
            string temporaryPath = null;
            try
            {
                if (File.Exists(destination)) return false;
                using var timeout = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
                timeout.CancelAfter(TimeSpan.FromSeconds(30));
                for (var index = 0; index <= ArtworkPriority.Length; index++)
                {
                    var imageUrl = index < ArtworkPriority.Length
                        ? $"https://shared.akamai.steamstatic.com/store_item_assets/steam/apps/{appId}/{ArtworkPriority[index]}"
                        : await GetHeaderUrlAsync(appId, timeout.Token);
                    if (imageUrl == null) continue;
                    var bytes = await TryDownloadImageAsync(imageUrl, timeout.Token);
                    if (bytes == null) continue;

                    Directory.CreateDirectory(Path.GetDirectoryName(destination));
                    temporaryPath = destination + "." + Guid.NewGuid().ToString("N") + ".tmp";
                    await File.WriteAllBytesAsync(temporaryPath, bytes, timeout.Token);
                    File.Move(temporaryPath, destination, overwrite: false);
                    return true;
                }
                return false;
            }
            catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
            {
                throw;
            }
            catch (Exception ex) when (ex is HttpRequestException or IOException or UnauthorizedAccessException or OperationCanceledException)
            {
                System.Diagnostics.Debug.WriteLine($"Steam artwork unavailable for {appId}: {ex.Message}");
                return false;
            }
            finally
            {
                if (temporaryPath != null)
                {
                    try { File.Delete(temporaryPath); }
                    catch (Exception ex) { System.Diagnostics.Debug.WriteLine($"Steam artwork cleanup: {ex.Message}"); }
                }
                _downloadLock.Release();
            }
        }

        private async Task<string> GetHeaderUrlAsync(string appId, CancellationToken cancellationToken)
        {
            try
            {
                var json = await _client.GetStringAsync(
                    $"https://store.steampowered.com/api/appdetails?appids={appId}&filters=basic", cancellationToken);
                using var document = JsonDocument.Parse(json);
                if (!document.RootElement.TryGetProperty(appId, out var app) ||
                    !app.TryGetProperty("success", out var success) || success.ValueKind != JsonValueKind.True ||
                    !app.TryGetProperty("data", out var data) ||
                    !data.TryGetProperty("header_image", out var header) || header.ValueKind != JsonValueKind.String)
                    return null;
                if (!Uri.TryCreate(header.GetString(), UriKind.Absolute, out var uri) || uri.Scheme != "https" ||
                    !(uri.Host.Equals("steamstatic.com", StringComparison.OrdinalIgnoreCase) ||
                      uri.Host.EndsWith(".steamstatic.com", StringComparison.OrdinalIgnoreCase))) return null;
                return uri.AbsoluteUri;
            }
            catch (Exception ex) when (ex is HttpRequestException or JsonException)
            {
                System.Diagnostics.Debug.WriteLine($"Steam artwork metadata unavailable for {appId}: {ex.Message}");
                return null;
            }
        }

        private async Task<byte[]> TryDownloadImageAsync(string imageUrl, CancellationToken cancellationToken)
        {
            try
            {
                using var timeout = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
                timeout.CancelAfter(TimeSpan.FromSeconds(7));
                using var response = await _client.GetAsync(
                    imageUrl,
                    HttpCompletionOption.ResponseHeadersRead, timeout.Token);
                if (!response.IsSuccessStatusCode ||
                    !string.Equals(response.Content.Headers.ContentType?.MediaType, "image/jpeg", StringComparison.OrdinalIgnoreCase) ||
                    response.Content.Headers.ContentLength > MaximumImageBytes)
                    return null;

                using var image = new MemoryStream();
                using var source = await response.Content.ReadAsStreamAsync(timeout.Token);
                var buffer = new byte[8192];
                int read;
                while ((read = await source.ReadAsync(buffer.AsMemory(), timeout.Token)) > 0)
                {
                    if (image.Length + read > MaximumImageBytes) return null;
                    image.Write(buffer, 0, read);
                }
                var bytes = image.ToArray();
                return bytes.Length >= 4 && bytes[0] == 0xff && bytes[1] == 0xd8 &&
                    bytes[^2] == 0xff && bytes[^1] == 0xd9 ? bytes : null;
            }
            catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested)
            {
                return null;
            }
            catch (Exception ex) when (ex is HttpRequestException or IOException)
            {
                System.Diagnostics.Debug.WriteLine($"Steam artwork candidate {imageUrl}: {ex.Message}");
                return null;
            }
        }
    }
}