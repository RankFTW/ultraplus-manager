using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Net.Http;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using UltraPlusModManager.Models;

namespace UltraPlusModManager.Services
{
    public class S3ModService
    {
        private readonly HttpClient _httpClient;
        private const string CloudFrontBase = "https://d25cpafae92g0h.cloudfront.net";
        private static readonly TimeSpan ManifestTimeout = TimeSpan.FromSeconds(15);

        public S3ModService(HttpClient httpClient = null)
        {
            _httpClient = httpClient ?? SharedHttpClient.Instance;
        }

        public async Task<List<ModVersion>> GetAvailableModsAsync(string gameKey, bool isAddon = false)
        {
            try
            {
                using var timeoutCts = new CancellationTokenSource(ManifestTimeout);
                var manifestType = isAddon ? "addons_manifest" : "mods_manifest";
                var manifestUrl = $"{CloudFrontBase}/{manifestType}.json";
                var response = await _httpClient.GetStringAsync(manifestUrl, timeoutCts.Token);
                using var doc = JsonDocument.Parse(response);
                var root = doc.RootElement;

                var mods = root.GetProperty("files").EnumerateArray()
                    .Where(file =>
                    {
                        var filename = file.GetProperty("filename").GetString() ?? "";
                        return filename.Contains(gameKey, StringComparison.OrdinalIgnoreCase) &&
                               filename.Contains("Ultra", StringComparison.OrdinalIgnoreCase);
                    })
                    .Select(file =>
                    {
                        var filename = file.GetProperty("filename").GetString() ?? "";
                        var updatedText = file.TryGetProperty("updated", out var u) ? u.GetString() : null;
                        DateTime.TryParse(updatedText, CultureInfo.InvariantCulture, DateTimeStyles.RoundtripKind, out var updated);
                        return new ModVersion
                        {
                            GameKey = gameKey,
                            FileName = filename,
                            DownloadUrl = file.GetProperty("url").GetString() ?? "",
                            LastModified = updated,
                            Size = file.GetProperty("size").GetInt64(),
                            Sha256 = file.TryGetProperty("sha256", out var h) ? h.GetString() : null,
                            Version = ExtractVersionFromFileName(filename)
                        };
                    })
                    .OrderByDescending(m => m.LastModified)
                    .ToList();

                return mods;
            }
            catch (Exception ex)
            {
                System.Diagnostics.Debug.WriteLine($"Failed to get mods from manifest: {ex.GetType().Name} - {ex.Message}");
                if (ex.InnerException != null)
                    System.Diagnostics.Debug.WriteLine($"Inner exception: {ex.InnerException.Message}");
                return new List<ModVersion>();
            }
        }

        /// <summary>
        /// Downloads a mod or add-on archive to a temp file with progress reporting, streaming
        /// directly to disk, then validates size and SHA-256 (when provided in the manifest).
        /// </summary>
        public async Task<string> DownloadModToFileAsync(
            ModVersion mod,
            IProgress<ArchiveTransferProgress> progress = null,
            CancellationToken cancellationToken = default)
        {
            if (mod == null || !AtomicFile.IsTrustedHttpsUrl(mod.DownloadUrl, SharedHttpClient.TrustedDownloadHosts))
            {
                throw new InvalidOperationException("Refusing to download mod from an untrusted or non-HTTPS URL.");
            }

            // The archive format is detected from content, so the temp name carries no extension.
            var tempFile = Path.Combine(Path.GetTempPath(), $"umm_download_{Guid.NewGuid():N}.tmp");
            try
            {
                await using (var fileStream = new FileStream(tempFile, FileMode.Create, FileAccess.Write, FileShare.None, bufferSize: 81920, useAsync: true))
                {
                    await ArchiveDownload.CopyToAsync(_httpClient, mod.DownloadUrl, fileStream, mod.Size, progress, cancellationToken);
                }

                if (mod.Size > 0)
                {
                    var actualSize = new FileInfo(tempFile).Length;
                    if (actualSize != mod.Size)
                    {
                        throw new InvalidDataException($"Downloaded archive size mismatch (expected {mod.Size} bytes, got {actualSize} bytes).");
                    }
                }

                if (!string.IsNullOrWhiteSpace(mod.Sha256))
                {
                    var validHash = await AtomicFile.VerifySha256Async(tempFile, mod.Sha256, cancellationToken);
                    if (!validHash)
                    {
                        throw new InvalidDataException("Downloaded archive failed SHA-256 integrity verification.");
                    }
                }

                return tempFile;
            }
            catch
            {
                AtomicFile.SafeDelete(tempFile);
                throw;
            }
        }

        private string ExtractVersionFromFileName(string fileName)
        {
            var baseName = Path.GetFileNameWithoutExtension(fileName);
            var vIndex = baseName.LastIndexOf(" v", StringComparison.OrdinalIgnoreCase);
            if (vIndex >= 0 && vIndex + 2 < baseName.Length)
                return baseName.Substring(vIndex + 2);

            var parts = baseName.Split('_', '-', ' ');
            foreach (var part in parts)
            {
                if (part.StartsWith("v", StringComparison.OrdinalIgnoreCase) && part.Length > 1 && char.IsDigit(part[1]))
                {
                    return part.Substring(1);
                }
            }
            return "Unknown";
        }
    }
}
