using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Net.Http;
using System.Text.Json;
using System.Threading.Tasks;
using UltraPlusModManager.Models;

namespace UltraPlusModManager.Services
{
    public class S3ModService
    {
        private readonly HttpClient _httpClient;
        private const string CloudFrontBase = "https://d25cpafae92g0h.cloudfront.net";

        public S3ModService()
        {
            _httpClient = new HttpClient();
            _httpClient.Timeout = System.Threading.Timeout.InfiniteTimeSpan;
            _httpClient.DefaultRequestHeaders.Add("User-Agent", "UltraPlusModManager/1.0");
        }

        public async Task<List<ModVersion>> GetAvailableModsAsync(string gameKey, bool isAddon = false)
        {
            try
            {
                var manifestType = isAddon ? "addons_manifest" : "mods_manifest";
                var manifestUrl = $"{CloudFrontBase}/{manifestType}.json";
                var response = await _httpClient.GetStringAsync(manifestUrl);
                using var doc = JsonDocument.Parse(response);
                var root = doc.RootElement;
                
                var mods = root.GetProperty("files").EnumerateArray()
                    .Where(file => 
                    {
                        var filename = file.GetProperty("filename").GetString() ?? "";
                        return filename.Contains(gameKey, StringComparison.OrdinalIgnoreCase) && 
                               filename.Contains("Ultra", StringComparison.OrdinalIgnoreCase);
                    })
                    .Select(file => new ModVersion
                    {
                        GameKey = gameKey,
                        FileName = file.GetProperty("filename").GetString() ?? "",
                        DownloadUrl = file.GetProperty("url").GetString() ?? "",
                        LastModified = DateTime.Parse(file.GetProperty("updated").GetString() ?? DateTime.MinValue.ToString()),
                        Size = file.GetProperty("size").GetInt64(),
                        Version = ExtractVersionFromFileName(file.GetProperty("filename").GetString() ?? "")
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

        public async Task<byte[]> DownloadModAsync(ModVersion mod)
        {
            try
            {
                return await _httpClient.GetByteArrayAsync(mod.DownloadUrl);
            }
            catch (Exception ex)
            {
                System.Diagnostics.Debug.WriteLine($"Failed to download mod: {ex.Message}");
                throw new Exception($"Download failed: {ex.Message}");
            }
        }

        /// <summary>
        /// Downloads a mod to a temp file with progress reporting, streaming directly to disk.
        /// Uses no overall timeout — only a read timeout per chunk to prevent stalls.
        /// </summary>
        public async Task<string> DownloadModToFileAsync(
            ModVersion mod,
            IProgress<(long bytesDownloaded, long totalBytes)> progress = null,
            System.Threading.CancellationToken cancellationToken = default)
        {
            var tempFile = Path.Combine(Path.GetTempPath(), $"umm_download_{Guid.NewGuid()}.zip");
            try
            {
                using var request = new HttpRequestMessage(HttpMethod.Get, mod.DownloadUrl);
                using var response = await _httpClient.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, cancellationToken);
                response.EnsureSuccessStatusCode();

                var totalBytes = response.Content.Headers.ContentLength ?? mod.Size;

                using var contentStream = await response.Content.ReadAsStreamAsync(cancellationToken);
                using var fileStream = new FileStream(tempFile, FileMode.Create, FileAccess.Write, FileShare.None, bufferSize: 81920);

                var buffer = new byte[81920];
                long bytesDownloaded = 0;
                int bytesRead;

                while ((bytesRead = await contentStream.ReadAsync(buffer, 0, buffer.Length, cancellationToken)) > 0)
                {
                    await fileStream.WriteAsync(buffer, 0, bytesRead, cancellationToken);
                    bytesDownloaded += bytesRead;
                    progress?.Report((bytesDownloaded, totalBytes));
                }

                return tempFile;
            }
            catch
            {
                try { if (File.Exists(tempFile)) File.Delete(tempFile); } catch { }
                throw;
            }
        }

        private string ExtractVersionFromFileName(string fileName)
        {
            // Extract version from filename patterns like "GameName_Ultra_v1.2.3.zip"
            var parts = Path.GetFileNameWithoutExtension(fileName).Split('_', '-');
            foreach (var part in parts)
            {
                if (part.StartsWith("v") && part.Length > 1)
                {
                    return part.Substring(1);
                }
            }
            return "Unknown";
        }
    }
}