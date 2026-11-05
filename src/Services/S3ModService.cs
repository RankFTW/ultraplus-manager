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

        /// <summary>
        /// Downloads a mod or add-on archive to a temp file with progress reporting, streaming
        /// directly to disk. No overall timeout, so large files on slow connections finish.
        /// </summary>
        public async Task<string> DownloadModToFileAsync(
            ModVersion mod,
            IProgress<ArchiveTransferProgress> progress = null,
            System.Threading.CancellationToken cancellationToken = default)
        {
            // The archive format is detected from content, so the temp name carries no extension.
            var tempFile = Path.Combine(Path.GetTempPath(), $"umm_download_{Guid.NewGuid()}.tmp");
            try
            {
                using (var fileStream = new FileStream(tempFile, FileMode.Create, FileAccess.Write, FileShare.None, bufferSize: 81920))
                {
                    await ArchiveDownload.CopyToAsync(_httpClient, mod.DownloadUrl, fileStream, mod.Size, progress, cancellationToken);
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