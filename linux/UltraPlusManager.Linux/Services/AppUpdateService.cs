using System;
using System.Diagnostics;
using System.Formats.Tar;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Net.Http;
using System.Reflection;
using System.Text;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using UltraPlusModManager.Models;
using UltraPlusModManager.Services;

namespace UltraPlusManager.Linux.Services;

/// <summary>
/// Linux app auto-update service backed by CloudFront version_linux.json and verified .tar.gz archives.
/// </summary>
public sealed class AppUpdateService : IAppUpdateService
{
    public const string DefaultVersionUrl = "https://d25cpafae92g0h.cloudfront.net/version_linux.json";
    public const string DefaultStableDownloadUrl = "https://d25cpafae92g0h.cloudfront.net/installers/UltraPlusManager-Linux.tar.gz";
    public const string LinuxExecutableName = "UltraPlusManager.Linux";

    private static readonly TimeSpan RequestTimeout = TimeSpan.FromSeconds(10);
    private static readonly TimeSpan DownloadTimeout = TimeSpan.FromMinutes(5);
    private static readonly JsonSerializerOptions CaseInsensitiveJsonOptions = new()
    {
        PropertyNameCaseInsensitive = true
    };

    private readonly IPathService _pathService;
    private readonly HttpClient _httpClient;
    private readonly string _versionUrl;
    private readonly Version? _currentVersionOverride;

    public string StableDownloadUrl => DefaultStableDownloadUrl;

    public AppUpdateService(
        IPathService pathService,
        HttpClient? httpClient = null,
        string? versionUrl = null,
        Version? currentVersionOverride = null)
    {
        _pathService = pathService ?? throw new ArgumentNullException(nameof(pathService));
        _httpClient = httpClient ?? SharedHttpClient.Instance;
        _versionUrl = string.IsNullOrWhiteSpace(versionUrl) ? DefaultVersionUrl : versionUrl;
        _currentVersionOverride = currentVersionOverride;
    }

    public Version? GetCurrentVersion() =>
        _currentVersionOverride ?? (Assembly.GetEntryAssembly() ?? Assembly.GetExecutingAssembly()).GetName().Version;

    public async Task<VersionInfo?> CheckForAppUpdateAsync(CancellationToken cancellationToken = default)
    {
        try
        {
            using var timeoutCts = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
            timeoutCts.CancelAfter(RequestTimeout);

            var separator = _versionUrl.Contains('?') ? "&" : "?";
            var url = $"{_versionUrl}{separator}t={DateTimeOffset.UtcNow.ToUnixTimeSeconds()}";
            using var request = SharedHttpClient.CreateNoCacheRequest(HttpMethod.Get, url);
            using var response = await _httpClient.SendAsync(request, HttpCompletionOption.ResponseContentRead, timeoutCts.Token);
            if (!response.IsSuccessStatusCode) return null;

            var json = await response.Content.ReadAsStringAsync(timeoutCts.Token);
            var remoteVersion = JsonSerializer.Deserialize<VersionInfo>(json, CaseInsensitiveJsonOptions);
            if (remoteVersion == null || string.IsNullOrWhiteSpace(remoteVersion.Version))
                return null;

            return IsNewerAppVersion(remoteVersion.Version, GetCurrentVersion()) ? remoteVersion : null;
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            throw;
        }
        catch (Exception ex)
        {
            Debug.WriteLine($"Linux app update check failed: {ex.Message}");
            return null;
        }
    }

    public static bool IsNewerAppVersion(string? remoteVersionText, Version? currentVersion)
    {
        if (string.IsNullOrWhiteSpace(remoteVersionText) || currentVersion == null)
            return false;

        var cleanRemote = remoteVersionText.Trim().TrimStart('v', 'V').Split('-', '_', '+')[0];
        if (!Version.TryParse(cleanRemote, out var remoteVer))
            return false;

        var normalizedRemote = new Version(
            remoteVer.Major,
            remoteVer.Minor,
            Math.Max(0, remoteVer.Build),
            Math.Max(0, remoteVer.Revision));
        var normalizedCurrent = new Version(
            currentVersion.Major,
            currentVersion.Minor,
            Math.Max(0, currentVersion.Build),
            Math.Max(0, currentVersion.Revision));

        return normalizedRemote > normalizedCurrent;
    }

    public async Task<AppUpdateDownloadResult> DownloadAndStageUpdateAsync(
        VersionInfo version,
        IProgress<ArchiveTransferProgress>? progress = null,
        CancellationToken cancellationToken = default)
    {
        if (version == null || string.IsNullOrWhiteSpace(version.InstallerUrl))
            return new AppUpdateDownloadResult(false, ErrorMessage: "Update metadata did not include a download URL.");

        if (!AtomicFile.IsTrustedHttpsUrl(version.InstallerUrl, SharedHttpClient.TrustedDownloadHosts))
            return new AppUpdateDownloadResult(false, ErrorMessage: $"Refused to download update from untrusted URL: {version.InstallerUrl}");

        var updatesDir = Path.Combine(_pathService.GetDataPath(), "Updates");
        Directory.CreateDirectory(updatesDir);

        var runId = Guid.NewGuid().ToString("N");
        var archivePath = Path.Combine(updatesDir, $"UltraPlusManager-Linux-{runId}.tar.gz");
        var tempDownloadPath = archivePath + ".downloading";
        var stagingContainer = Path.Combine(updatesDir, $"staging-{runId}");

        try
        {
            // 1. Download archive with streaming progress
            using var timeoutCts = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
            timeoutCts.CancelAfter(DownloadTimeout);

            using var request = SharedHttpClient.CreateNoCacheRequest(HttpMethod.Get, version.InstallerUrl);
            using var response = await _httpClient.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, timeoutCts.Token);
            response.EnsureSuccessStatusCode();

            var totalBytes = response.Content.Headers.ContentLength ?? (version.InstallerSize > 0 ? version.InstallerSize : 0);
            progress?.Report(new ArchiveTransferProgress(ArchiveTransferStage.Downloading, 0, totalBytes));

            await using (var remoteStream = await response.Content.ReadAsStreamAsync(timeoutCts.Token))
            await using (var fileStream = new FileStream(tempDownloadPath, FileMode.Create, FileAccess.Write, FileShare.None, 81920, useAsync: true))
            {
                var buffer = new byte[81920];
                long downloaded = 0;
                int read;
                while ((read = await remoteStream.ReadAsync(buffer, timeoutCts.Token)) > 0)
                {
                    await fileStream.WriteAsync(buffer.AsMemory(0, read), timeoutCts.Token);
                    downloaded += read;
                    progress?.Report(new ArchiveTransferProgress(ArchiveTransferStage.Downloading, downloaded, totalBytes));
                }
            }

            // 2. Verify size and SHA-256
            if (version.InstallerSize > 0)
            {
                var actualSize = new FileInfo(tempDownloadPath).Length;
                if (actualSize != version.InstallerSize)
                    return new AppUpdateDownloadResult(false, ErrorMessage: $"Downloaded file size mismatch (expected {version.InstallerSize} bytes, got {actualSize}).");
            }

            if (!string.IsNullOrWhiteSpace(version.Sha256))
            {
                var valid = await AtomicFile.VerifySha256Async(tempDownloadPath, version.Sha256, cancellationToken);
                if (!valid)
                    return new AppUpdateDownloadResult(false, ErrorMessage: "Downloaded archive failed SHA-256 verification.");
            }

            File.Move(tempDownloadPath, archivePath, overwrite: true);

            // 3. Extract safely to staging directory if self-update is possible
            var canSelfUpdate = CanSelfUpdateInPlace();
            string? stagingRoot = null;
            if (canSelfUpdate)
            {
                progress?.Report(new ArchiveTransferProgress(ArchiveTransferStage.Extracting, 0, 0));
                stagingRoot = await Task.Run(() => ExtractTarGzSafely(archivePath, stagingContainer, cancellationToken), cancellationToken);
                progress?.Report(new ArchiveTransferProgress(ArchiveTransferStage.Extracting, 1, 1));
            }

            return new AppUpdateDownloadResult(true, archivePath, stagingRoot, canSelfUpdate);
        }
        catch (OperationCanceledException)
        {
            CleanupUpdateArtifacts(archivePath, stagingContainer);
            return new AppUpdateDownloadResult(false, ErrorMessage: "Update download was cancelled.");
        }
        catch (Exception ex)
        {
            CleanupUpdateArtifacts(archivePath, stagingContainer);
            return new AppUpdateDownloadResult(false, ErrorMessage: $"Update failed: {ex.Message}");
        }
        finally
        {
            AtomicFile.SafeDelete(tempDownloadPath);
        }
    }

    /// <summary>
    /// Extracts a .tar.gz release archive into <paramref name="destinationDirectory"/>, blocking
    /// path traversal, absolute paths, and symlink/hardlink entries, and returns the directory
    /// containing <see cref="LinuxExecutableName"/>.
    /// </summary>
    public static string ExtractTarGzSafely(string tarGzPath, string destinationDirectory, CancellationToken cancellationToken = default)
    {
        Directory.CreateDirectory(destinationDirectory);
        var fullDestRoot = Path.GetFullPath(destinationDirectory);

        using var fileStream = File.OpenRead(tarGzPath);
        using var gzipStream = new GZipStream(fileStream, CompressionMode.Decompress);
        using var tarReader = new TarReader(gzipStream);

        TarEntry? entry;
        while ((entry = tarReader.GetNextEntry()) != null)
        {
            cancellationToken.ThrowIfCancellationRequested();

            if (entry.EntryType is TarEntryType.SymbolicLink or TarEntryType.HardLink)
                throw new InvalidDataException($"Update archive contains a disallowed link entry: {entry.Name}");

            var trimmed = entry.Name.TrimEnd('/', '\\');
            if (string.IsNullOrEmpty(trimmed) || trimmed == ".")
                continue;

            var safeRelative = ArchivePathSafety.ValidateEntryPath(trimmed);
            var targetPath = Path.GetFullPath(Path.Combine(fullDestRoot, safeRelative));
            ArchivePathSafety.EnsureWithinRoot(fullDestRoot, targetPath);

            if (entry.EntryType == TarEntryType.Directory)
            {
                Directory.CreateDirectory(targetPath);
            }
            else if (entry.EntryType is TarEntryType.RegularFile or TarEntryType.V7RegularFile)
            {
                var parent = Path.GetDirectoryName(targetPath);
                if (!string.IsNullOrEmpty(parent))
                    Directory.CreateDirectory(parent);

                if (entry.DataStream != null)
                {
                    using var outStream = new FileStream(targetPath, FileMode.Create, FileAccess.Write, FileShare.None, 81920);
                    entry.DataStream.CopyTo(outStream);
                }
                else
                {
                    File.WriteAllBytes(targetPath, Array.Empty<byte>());
                }
            }
        }

        // Release tarballs wrap files in a top-level UltraPlusManager-Linux-vX.Y.Z/ folder.
        var directExe = Path.Combine(fullDestRoot, LinuxExecutableName);
        if (File.Exists(directExe))
            return fullDestRoot;

        var subDirs = Directory.GetDirectories(fullDestRoot);
        if (subDirs.Length == 1 && File.Exists(Path.Combine(subDirs[0], LinuxExecutableName)))
            return subDirs[0];

        throw new InvalidDataException($"Update archive did not contain {LinuxExecutableName}.");
    }

    public bool CanSelfUpdateInPlace(string? installDirectory = null)
    {
        if (!OperatingSystem.IsLinux() && installDirectory == null)
            return false;

        var targetDir = string.IsNullOrWhiteSpace(installDirectory)
            ? AppContext.BaseDirectory
            : installDirectory;

        if (string.IsNullOrWhiteSpace(targetDir) || !Directory.Exists(targetDir))
            return false;

        var binaryPath = Path.Combine(targetDir, LinuxExecutableName);
        if (!File.Exists(binaryPath))
            return false;

        try
        {
            var probe = Path.Combine(targetDir, $".update_probe_{Guid.NewGuid():N}");
            File.WriteAllText(probe, string.Empty);
            File.Delete(probe);
            return true;
        }
        catch
        {
            return false;
        }
    }

    public static string BuildUpdaterScript(
        string stagingRootDirectory,
        string targetInstallDirectory,
        string archivePath,
        string scriptPath,
        int currentPid)
    {
        var fullStagingRoot = Path.GetFullPath(stagingRootDirectory).TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);
        var fullTargetDir = Path.GetFullPath(targetInstallDirectory).TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);
        var stagingContainer = Path.GetDirectoryName(fullStagingRoot) ?? fullStagingRoot;
        var binaryPath = Path.Combine(fullTargetDir, LinuxExecutableName);

        var sb = new StringBuilder();
        sb.Append("#!/bin/sh\n");
        sb.Append("set -e\n");
        sb.Append($"PID={currentPid}\n");
        sb.Append("while kill -0 \"$PID\" 2>/dev/null; do\n");
        sb.Append("  sleep 0.2\n");
        sb.Append("done\n");
        sb.Append($"cp -a {ShellQuote(fullStagingRoot + "/.")} {ShellQuote(fullTargetDir + "/")}\n");
        sb.Append($"chmod +x {ShellQuote(binaryPath)}\n");
        sb.Append($"rm -rf {ShellQuote(stagingContainer)} {ShellQuote(archivePath)} {ShellQuote(scriptPath)}\n");
        sb.Append($"nohup {ShellQuote(binaryPath)} >/dev/null 2>&1 &\n");
        return sb.ToString();
    }

    private static string ShellQuote(string value) =>
        "'" + value.Replace("'", "'\\''") + "'";

    public bool LaunchSelfUpdate(
        string stagingRootDirectory,
        string archivePath,
        string? installDirectory = null,
        int? currentPid = null)
    {
        var targetDir = string.IsNullOrWhiteSpace(installDirectory)
            ? AppContext.BaseDirectory
            : installDirectory;

        if (!CanSelfUpdateInPlace(targetDir))
            return false;

        var updatesDir = Path.Combine(_pathService.GetDataPath(), "Updates");
        Directory.CreateDirectory(updatesDir);
        var scriptPath = Path.Combine(updatesDir, $"apply-update-{Guid.NewGuid():N}.sh");
        var script = BuildUpdaterScript(
            stagingRootDirectory,
            targetDir,
            archivePath,
            scriptPath,
            currentPid ?? Environment.ProcessId);

        File.WriteAllText(scriptPath, script, new UTF8Encoding(encoderShouldEmitUTF8Identifier: false));

        if (!OperatingSystem.IsWindows())
        {
            File.SetUnixFileMode(scriptPath,
                UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute);
        }

        var startInfo = new ProcessStartInfo
        {
            FileName = "/bin/sh",
            ArgumentList = { scriptPath },
            UseShellExecute = false,
            CreateNoWindow = true,
            RedirectStandardOutput = false,
            RedirectStandardError = false
        };
        Process.Start(startInfo);
        return true;
    }

    public void CleanupUpdateArtifacts(string? archivePath, string? stagingRootDirectory)
    {
        if (!string.IsNullOrWhiteSpace(archivePath))
            AtomicFile.SafeDelete(archivePath);

        if (!string.IsNullOrWhiteSpace(stagingRootDirectory))
        {
            try
            {
                var dir = stagingRootDirectory;
                var parent = Path.GetDirectoryName(dir);
                if (!string.IsNullOrEmpty(parent) && Path.GetFileName(parent).StartsWith("staging-", StringComparison.Ordinal))
                    dir = parent;
                if (Directory.Exists(dir))
                    Directory.Delete(dir, recursive: true);
            }
            catch { }
        }
    }
}
