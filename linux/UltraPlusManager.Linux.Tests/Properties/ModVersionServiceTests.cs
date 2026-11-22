using System;
using System.Collections.Generic;
using System.Linq;
using System.Net;
using System.Net.Http;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using FsCheck;
using FsCheck.Xunit;
using UltraPlusManager.Linux.Models;
using UltraPlusManager.Linux.Services;
using Xunit;

namespace UltraPlusManager.Linux.Tests.Properties;

/// <summary>
/// Property-based tests for ModVersionService.
/// Feature: avalonia-linux-port
/// </summary>
public class ModVersionServiceTests
{
    private readonly ModVersionService _service;

    public ModVersionServiceTests()
    {
        // Create a mock path service for testing
        _service = new ModVersionService(new TestPathService());
    }

    /// <summary>
    /// Property 18: Mod Version Extraction
    /// For any filename containing a version pattern (e.g., "GameName Ultra v1.2.3.zip"),
    /// extracting the version should return the correct version string ("1.2.3").
    /// Validates: Requirements 10.4
    /// </summary>
    [Property(MaxTest = 100)]
    public bool ExtractVersion_ValidPattern_ReturnsCorrectVersion(
        NonEmptyString gameName,
        PositiveInt major,
        PositiveInt minor,
        PositiveInt patch)
    {
        // Constrain version numbers to reasonable values
        var majorNum = major.Get % 100;
        var minorNum = minor.Get % 100;
        var patchNum = patch.Get % 100;
        
        // Sanitize game name to avoid special characters that could break the pattern
        var sanitizedGameName = SanitizeGameName(gameName.Get);
        if (string.IsNullOrWhiteSpace(sanitizedGameName))
        {
            return true; // Skip invalid game names
        }
        
        var expectedVersion = $"{majorNum}.{minorNum}.{patchNum}";
        var fileName = $"{sanitizedGameName} Ultra v{expectedVersion}.zip";
        
        var extractedVersion = _service.ExtractVersionFromFileName(fileName);
        
        return extractedVersion == expectedVersion;
    }

    /// <summary>
    /// Property: For any filename without the " v" pattern, extraction returns "Unknown".
    /// </summary>
    [Property(MaxTest = 100)]
    public bool ExtractVersion_NoVersionPattern_Property_ReturnsUnknown(NonEmptyString fileName)
    {
        // Ensure the filename doesn't contain " v" followed by a version
        var sanitizedName = fileName.Get.Replace(" v", "_").Replace(" V", "_");
        
        // Add .zip extension if not present
        if (!sanitizedName.EndsWith(".zip", StringComparison.OrdinalIgnoreCase))
        {
            sanitizedName += ".zip";
        }
        
        var extractedVersion = _service.ExtractVersionFromFileName(sanitizedName);
        
        return extractedVersion == "Unknown";
    }

    /// <summary>
    /// Property: Version extraction handles two-part versions (e.g., "v1.2").
    /// </summary>
    [Property(MaxTest = 100)]
    public bool ExtractVersion_TwoPartVersion_ReturnsCorrectVersion(
        NonEmptyString gameName,
        PositiveInt major,
        PositiveInt minor)
    {
        var majorNum = major.Get % 100;
        var minorNum = minor.Get % 100;
        
        var sanitizedGameName = SanitizeGameName(gameName.Get);
        if (string.IsNullOrWhiteSpace(sanitizedGameName))
        {
            return true;
        }
        
        var expectedVersion = $"{majorNum}.{minorNum}";
        var fileName = $"{sanitizedGameName} Ultra v{expectedVersion}.zip";
        
        var extractedVersion = _service.ExtractVersionFromFileName(fileName);
        
        return extractedVersion == expectedVersion;
    }

    /// <summary>
    /// Property: Version extraction handles single-part versions (e.g., "v1").
    /// </summary>
    [Property(MaxTest = 100)]
    public bool ExtractVersion_SinglePartVersion_ReturnsCorrectVersion(
        NonEmptyString gameName,
        PositiveInt major)
    {
        var majorNum = major.Get % 100;
        
        var sanitizedGameName = SanitizeGameName(gameName.Get);
        if (string.IsNullOrWhiteSpace(sanitizedGameName))
        {
            return true;
        }
        
        var expectedVersion = $"{majorNum}";
        var fileName = $"{sanitizedGameName} Ultra v{expectedVersion}.zip";
        
        var extractedVersion = _service.ExtractVersionFromFileName(fileName);
        
        return extractedVersion == expectedVersion;
    }

    // Unit tests for specific edge cases

    /// <summary>
    /// Standard version pattern extraction.
    /// </summary>
    [Fact]
    public void ExtractVersion_StandardPattern_ReturnsVersion()
    {
        var fileName = "GameName Ultra v1.2.3.zip";
        
        var version = _service.ExtractVersionFromFileName(fileName);
        
        Assert.Equal("1.2.3", version);
    }

    /// <summary>
    /// Version with GamePass suffix is cleaned.
    /// </summary>
    [Fact]
    public void ExtractVersion_GamePassSuffix_RemovesSuffix()
    {
        var fileName = "GameName Ultra v1.2.3-gamepass.zip";
        
        var version = _service.ExtractVersionFromFileName(fileName);
        
        Assert.Equal("1.2.3", version);
    }

    /// <summary>
    /// Version with underscore GamePass suffix is cleaned.
    /// </summary>
    [Fact]
    public void ExtractVersion_UnderscoreGamePassSuffix_RemovesSuffix()
    {
        var fileName = "GameName Ultra v1.2.3_gamepass.zip";
        
        var version = _service.ExtractVersionFromFileName(fileName);
        
        Assert.Equal("1.2.3", version);
    }

    /// <summary>
    /// Empty filename returns Unknown.
    /// </summary>
    [Fact]
    public void ExtractVersion_EmptyFileName_ReturnsUnknown()
    {
        var version = _service.ExtractVersionFromFileName("");
        
        Assert.Equal("Unknown", version);
    }

    /// <summary>
    /// Null filename returns Unknown.
    /// </summary>
    [Fact]
    public void ExtractVersion_NullFileName_ReturnsUnknown()
    {
        var version = _service.ExtractVersionFromFileName(null!);
        
        Assert.Equal("Unknown", version);
    }

    /// <summary>
    /// Filename without version pattern returns Unknown.
    /// </summary>
    [Fact]
    public void ExtractVersion_NoVersionPattern_ReturnsUnknown()
    {
        var fileName = "GameName Ultra.zip";
        
        var version = _service.ExtractVersionFromFileName(fileName);
        
        Assert.Equal("Unknown", version);
    }

    /// <summary>
    /// Filename with lowercase 'v' is handled.
    /// </summary>
    [Fact]
    public void ExtractVersion_LowercaseV_ReturnsVersion()
    {
        var fileName = "GameName Ultra v2.0.0.zip";
        
        var version = _service.ExtractVersionFromFileName(fileName);
        
        Assert.Equal("2.0.0", version);
    }

    /// <summary>
    /// Filename with uppercase 'V' is handled.
    /// </summary>
    [Fact]
    public void ExtractVersion_UppercaseV_ReturnsVersion()
    {
        var fileName = "GameName Ultra V2.0.0.zip";
        
        var version = _service.ExtractVersionFromFileName(fileName);
        
        Assert.Equal("2.0.0", version);
    }

    /// <summary>
    /// Real-world filename example.
    /// </summary>
    [Fact]
    public void ExtractVersion_RealWorldExample_ReturnsVersion()
    {
        var fileName = "Cyberpunk 2077 Ultra v3.1.5.zip";
        
        var version = _service.ExtractVersionFromFileName(fileName);
        
        Assert.Equal("3.1.5", version);
    }

    /// <summary>
    /// Version with four parts is handled.
    /// </summary>
    [Fact]
    public void ExtractVersion_FourPartVersion_ReturnsVersion()
    {
        var fileName = "GameName Ultra v1.2.3.4.zip";
        
        var version = _service.ExtractVersionFromFileName(fileName);
        
        Assert.Equal("1.2.3.4", version);
    }

    /// <summary>
    /// Multiple 'v' patterns - uses last occurrence.
    /// </summary>
    [Fact]
    public void ExtractVersion_MultipleVPatterns_UsesLastOccurrence()
    {
        var fileName = "Game v1 Ultra v2.0.0.zip";
        
        var version = _service.ExtractVersionFromFileName(fileName);
        
        Assert.Equal("2.0.0", version);
    }

    // Helper methods

    /// <summary>
    /// Sanitizes game name to avoid characters that could break the version pattern.
    /// </summary>
    private static string SanitizeGameName(string name)
    {
        if (string.IsNullOrWhiteSpace(name))
        {
            return "TestGame";
        }
        
        // Remove characters that could interfere with version pattern matching
        var sanitized = name
            .Replace(" v", " ")
            .Replace(" V", " ")
            .Replace("\n", " ")
            .Replace("\r", " ")
            .Replace("\t", " ")
            .Replace("/", "")
            .Replace("\\", "")
            .Replace(".", "")
            .Trim();
        
        // Remove any remaining control characters
        sanitized = new string(sanitized.Where(c => !char.IsControl(c)).ToArray());
        
        // Ensure we have a valid name with at least one alphanumeric character
        if (string.IsNullOrWhiteSpace(sanitized) || !sanitized.Any(char.IsLetterOrDigit))
        {
            return "TestGame";
        }
        
        return sanitized;
    }

    /// <summary>
    /// Test implementation of IPathService for unit testing.
    /// </summary>
    private class TestPathService : IPathService
    {
        public string GetDataPath() => "/tmp/ultraplus-test";
        public string GetGameDatabasePath() => "/tmp/ultraplus-test/gamedata.json";
        public string CombinePath(params string[] paths) => string.Join("/", paths);
        public bool DirectoryExists(string path) => false;
        public bool FileExists(string path) => false;
        public string ExpandPath(string path) => path.Replace("~", "/home/testuser");
    }

    #region Property 19: Manifest Filtering and Sorting Tests

    /// <summary>
    /// Property 19: Manifest Filtering and Sorting
    /// For any mod manifest containing N files for a specific game key, filtering should return
    /// at most 5 files sorted by date descending, and all returned files should match the game key.
    /// Validates: Requirements 10.2, 10.3
    /// </summary>
    [Property(MaxTest = 100)]
    public bool ManifestFiltering_ReturnsAtMost5Files(PositiveInt fileCount)
    {
        // Limit to reasonable count
        var count = Math.Min(fileCount.Get, 20);
        var gameKey = "TestGame";
        var baseDate = new DateTime(2024, 1, 1, 0, 0, 0, DateTimeKind.Utc);
        
        // Create N files for the target game
        var files = Enumerable.Range(0, count)
            .Select(i => new ModFileEntry
            {
                filename = $"{gameKey} Ultra v1.{i}.0.zip",
                url = $"https://example.com/{gameKey}_v1.{i}.0.zip",
                size = 1000 + i,
                updated = baseDate.AddDays(i).ToString("O")
            })
            .ToList();
        
        var manifest = new ModManifest { files = files };
        var manifestJson = JsonSerializer.Serialize(manifest);
        
        var mockHandler = new MockHttpMessageHandler(manifestJson);
        var httpClient = new HttpClient(mockHandler);
        var service = new ModVersionService(new TestPathService(), httpClient);
        
        var result = service.GetLast5VersionsAsync(gameKey).GetAwaiter().GetResult();
        
        // Property: Result should have at most 5 files
        return result.Count <= 5;
    }

    /// <summary>
    /// Property 19: All returned files should match the game key pattern.
    /// Validates: Requirements 10.2, 10.3
    /// </summary>
    [Property(MaxTest = 100)]
    public bool ManifestFiltering_AllReturnedFilesMatchGameKey(PositiveInt fileCount, PositiveInt gameIndex)
    {
        var gameKeys = new[] { "TestGame", "Cyberpunk2077", "EldenRing", "Starfield", "GameA", "GameB" };
        var targetGameKey = gameKeys[gameIndex.Get % gameKeys.Length];
        var count = Math.Min(fileCount.Get, 15);
        var baseDate = new DateTime(2024, 1, 1, 0, 0, 0, DateTimeKind.Utc);
        
        // Create files for multiple games
        var files = new List<ModFileEntry>();
        for (int i = 0; i < count; i++)
        {
            var gameKey = gameKeys[i % gameKeys.Length];
            files.Add(new ModFileEntry
            {
                filename = $"{gameKey} Ultra v1.{i}.0.zip",
                url = $"https://example.com/{gameKey}_v1.{i}.0.zip",
                size = 1000 + i,
                updated = baseDate.AddDays(i).ToString("O")
            });
        }
        
        var manifest = new ModManifest { files = files };
        var manifestJson = JsonSerializer.Serialize(manifest);
        
        var mockHandler = new MockHttpMessageHandler(manifestJson);
        var httpClient = new HttpClient(mockHandler);
        var service = new ModVersionService(new TestPathService(), httpClient);
        
        var result = service.GetLast5VersionsAsync(targetGameKey).GetAwaiter().GetResult();
        
        // Property: All returned files should start with "GameKey Ultra"
        var expectedPrefix = targetGameKey + " Ultra";
        return result.All(v => v.FileName.StartsWith(expectedPrefix, StringComparison.OrdinalIgnoreCase));
    }

    /// <summary>
    /// Property 19: Results should be sorted by date descending.
    /// Validates: Requirements 10.2, 10.3
    /// </summary>
    [Property(MaxTest = 100)]
    public bool ManifestFiltering_ResultsSortedByDateDescending(PositiveInt fileCount)
    {
        var count = Math.Min(fileCount.Get, 15);
        var gameKey = "TestGame";
        var baseDate = new DateTime(2024, 1, 1, 0, 0, 0, DateTimeKind.Utc);
        
        // Create files with varying dates (not in order)
        var random = new Random(fileCount.Get); // Deterministic based on input
        var files = Enumerable.Range(0, count)
            .Select(i => new ModFileEntry
            {
                filename = $"{gameKey} Ultra v1.{i}.0.zip",
                url = $"https://example.com/{gameKey}_v1.{i}.0.zip",
                size = 1000 + i,
                updated = baseDate.AddDays(random.Next(0, 100)).ToString("O")
            })
            .ToList();
        
        var manifest = new ModManifest { files = files };
        var manifestJson = JsonSerializer.Serialize(manifest);
        
        var mockHandler = new MockHttpMessageHandler(manifestJson);
        var httpClient = new HttpClient(mockHandler);
        var service = new ModVersionService(new TestPathService(), httpClient);
        
        var result = service.GetLast5VersionsAsync(gameKey).GetAwaiter().GetResult();
        
        // Property: Results should be sorted by date descending
        if (result.Count <= 1)
        {
            return true; // Trivially sorted
        }
        
        for (int i = 0; i < result.Count - 1; i++)
        {
            if (result[i].LastModified < result[i + 1].LastModified)
            {
                return false; // Not sorted descending
            }
        }
        
        return true;
    }

    /// <summary>
    /// Property 19: Files from other games should not be included.
    /// Validates: Requirements 10.2, 10.3
    /// </summary>
    [Property(MaxTest = 100)]
    public bool ManifestFiltering_ExcludesOtherGameFiles(PositiveInt fileCount)
    {
        var targetGameKey = "TargetGame";
        var otherGameKey = "OtherGame";
        var count = Math.Min(fileCount.Get, 20);
        var baseDate = new DateTime(2024, 1, 1, 0, 0, 0, DateTimeKind.Utc);
        
        // Create files only for the "other" game
        var otherGameFiles = Enumerable.Range(0, count)
            .Select(i => new ModFileEntry
            {
                filename = $"{otherGameKey} Ultra v1.{i}.0.zip",
                url = $"https://example.com/{otherGameKey}_v1.{i}.0.zip",
                size = 1000 + i,
                updated = baseDate.AddDays(i).ToString("O")
            })
            .ToList();
        
        var manifest = new ModManifest { files = otherGameFiles };
        var manifestJson = JsonSerializer.Serialize(manifest);
        
        var mockHandler = new MockHttpMessageHandler(manifestJson);
        var httpClient = new HttpClient(mockHandler);
        var service = new ModVersionService(new TestPathService(), httpClient);
        
        // Query for the target game (which has no files)
        var result = service.GetLast5VersionsAsync(targetGameKey).GetAwaiter().GetResult();
        
        // Property: Should return empty list since no files match target game
        return result.Count == 0;
    }

    /// <summary>
    /// Property 19: When more than 5 files exist for a game, only the 5 most recent are returned.
    /// Validates: Requirements 10.2, 10.3
    /// </summary>
    [Property(MaxTest = 100)]
    public bool ManifestFiltering_ReturnsOnly5MostRecent(PositiveInt extraFiles)
    {
        // Ensure we have more than 5 files (6 to 20)
        var fileCount = 6 + (extraFiles.Get % 15);
        var gameKey = "TestGame";
        var baseDate = new DateTime(2024, 1, 1, 0, 0, 0, DateTimeKind.Utc);
        
        // Create more than 5 files for the game with distinct dates
        var files = Enumerable.Range(0, fileCount)
            .Select(i => new ModFileEntry
            {
                filename = $"{gameKey} Ultra v1.{i}.0.zip",
                url = $"https://example.com/{gameKey}_v1.{i}.0.zip",
                size = 1000 + i,
                updated = baseDate.AddDays(i).ToString("O") // Older files have lower index
            })
            .ToList();
        
        var manifest = new ModManifest { files = files };
        var manifestJson = JsonSerializer.Serialize(manifest);
        
        var mockHandler = new MockHttpMessageHandler(manifestJson);
        var httpClient = new HttpClient(mockHandler);
        var service = new ModVersionService(new TestPathService(), httpClient);
        
        var result = service.GetLast5VersionsAsync(gameKey).GetAwaiter().GetResult();
        
        // Property: Should return exactly 5 files
        if (result.Count != 5)
        {
            return false;
        }
        
        // Property: The returned files should be the 5 most recent (highest indices)
        var expectedVersions = Enumerable.Range(fileCount - 5, 5)
            .Select(i => $"1.{i}.0")
            .Reverse() // Most recent first
            .ToList();
        
        var actualVersions = result.Select(v => v.Version).ToList();
        
        return expectedVersions.SequenceEqual(actualVersions);
    }

    // Unit tests for manifest filtering edge cases

    /// <summary>
    /// Empty manifest returns empty list.
    /// </summary>
    [Fact]
    public async Task ManifestFiltering_EmptyManifest_ReturnsEmptyList()
    {
        var manifest = new ModManifest { files = new List<ModFileEntry>() };
        var manifestJson = JsonSerializer.Serialize(manifest);
        
        var mockHandler = new MockHttpMessageHandler(manifestJson);
        var httpClient = new HttpClient(mockHandler);
        var service = new ModVersionService(new TestPathService(), httpClient);
        
        var result = await service.GetLast5VersionsAsync("TestGame");
        
        Assert.Empty(result);
    }

    /// <summary>
    /// Manifest with exactly 5 matching files returns all 5.
    /// </summary>
    [Fact]
    public async Task ManifestFiltering_Exactly5Files_ReturnsAll5()
    {
        var baseDate = new DateTime(2024, 1, 1, 0, 0, 0, DateTimeKind.Utc);
        var files = Enumerable.Range(0, 5)
            .Select(i => new ModFileEntry
            {
                filename = $"TestGame Ultra v1.{i}.0.zip",
                url = $"https://example.com/TestGame_v1.{i}.0.zip",
                size = 1000 + i,
                updated = baseDate.AddDays(i).ToString("O")
            })
            .ToList();
        
        var manifest = new ModManifest { files = files };
        var manifestJson = JsonSerializer.Serialize(manifest);
        
        var mockHandler = new MockHttpMessageHandler(manifestJson);
        var httpClient = new HttpClient(mockHandler);
        var service = new ModVersionService(new TestPathService(), httpClient);
        
        var result = await service.GetLast5VersionsAsync("TestGame");
        
        Assert.Equal(5, result.Count);
    }

    /// <summary>
    /// Manifest with fewer than 5 matching files returns all matching files.
    /// </summary>
    [Fact]
    public async Task ManifestFiltering_FewerThan5Files_ReturnsAllMatching()
    {
        var baseDate = new DateTime(2024, 1, 1, 0, 0, 0, DateTimeKind.Utc);
        var files = Enumerable.Range(0, 3)
            .Select(i => new ModFileEntry
            {
                filename = $"TestGame Ultra v1.{i}.0.zip",
                url = $"https://example.com/TestGame_v1.{i}.0.zip",
                size = 1000 + i,
                updated = baseDate.AddDays(i).ToString("O")
            })
            .ToList();
        
        var manifest = new ModManifest { files = files };
        var manifestJson = JsonSerializer.Serialize(manifest);
        
        var mockHandler = new MockHttpMessageHandler(manifestJson);
        var httpClient = new HttpClient(mockHandler);
        var service = new ModVersionService(new TestPathService(), httpClient);
        
        var result = await service.GetLast5VersionsAsync("TestGame");
        
        Assert.Equal(3, result.Count);
    }

    /// <summary>
    /// Mixed manifest with multiple games filters correctly.
    /// </summary>
    [Fact]
    public async Task ManifestFiltering_MixedGames_FiltersCorrectly()
    {
        var baseDate = new DateTime(2024, 1, 1, 0, 0, 0, DateTimeKind.Utc);
        var files = new List<ModFileEntry>
        {
            new() { filename = "GameA Ultra v1.0.0.zip", url = "https://example.com/a1.zip", size = 1000, updated = baseDate.ToString("O") },
            new() { filename = "GameB Ultra v1.0.0.zip", url = "https://example.com/b1.zip", size = 1000, updated = baseDate.AddDays(1).ToString("O") },
            new() { filename = "GameA Ultra v1.1.0.zip", url = "https://example.com/a2.zip", size = 1000, updated = baseDate.AddDays(2).ToString("O") },
            new() { filename = "GameC Ultra v1.0.0.zip", url = "https://example.com/c1.zip", size = 1000, updated = baseDate.AddDays(3).ToString("O") },
            new() { filename = "GameA Ultra v1.2.0.zip", url = "https://example.com/a3.zip", size = 1000, updated = baseDate.AddDays(4).ToString("O") },
        };
        
        var manifest = new ModManifest { files = files };
        var manifestJson = JsonSerializer.Serialize(manifest);
        
        var mockHandler = new MockHttpMessageHandler(manifestJson);
        var httpClient = new HttpClient(mockHandler);
        var service = new ModVersionService(new TestPathService(), httpClient);
        
        var result = await service.GetLast5VersionsAsync("GameA");
        
        Assert.Equal(3, result.Count);
        Assert.All(result, v => Assert.StartsWith("GameA Ultra", v.FileName));
    }

    /// <summary>
    /// GamePass files are excluded when no platform is specified.
    /// </summary>
    [Fact]
    public async Task ManifestFiltering_ExcludesGamePassByDefault()
    {
        var baseDate = new DateTime(2024, 1, 1, 0, 0, 0, DateTimeKind.Utc);
        var files = new List<ModFileEntry>
        {
            new() { filename = "TestGame Ultra v1.0.0.zip", url = "https://example.com/1.zip", size = 1000, updated = baseDate.ToString("O") },
            new() { filename = "TestGame Ultra v1.1.0-gamepass.zip", url = "https://example.com/2.zip", size = 1000, updated = baseDate.AddDays(1).ToString("O") },
            new() { filename = "TestGame Ultra v1.2.0.zip", url = "https://example.com/3.zip", size = 1000, updated = baseDate.AddDays(2).ToString("O") },
        };
        
        var manifest = new ModManifest { files = files };
        var manifestJson = JsonSerializer.Serialize(manifest);
        
        var mockHandler = new MockHttpMessageHandler(manifestJson);
        var httpClient = new HttpClient(mockHandler);
        var service = new ModVersionService(new TestPathService(), httpClient);
        
        var result = await service.GetLast5VersionsAsync("TestGame");
        
        Assert.Equal(2, result.Count);
        Assert.All(result, v => Assert.DoesNotContain("gamepass", v.FileName, StringComparison.OrdinalIgnoreCase));
    }

    /// <summary>
    /// Only ZIP and 7z packages are offered for download.
    /// </summary>
    [Fact]
    public async Task ManifestFiltering_OffersOnlyZipAnd7zArchives()
    {
        var baseDate = new DateTime(2024, 1, 1, 0, 0, 0, DateTimeKind.Utc);
        var files = new List<ModFileEntry>
        {
            new() { filename = "TestGame Ultra v1.0.0.zip", url = "https://example.com/1.zip", size = 1000, updated = baseDate.ToString("O") },
            new() { filename = "TestGame Ultra v1.1.0.txt", url = "https://example.com/2.txt", size = 100, updated = baseDate.AddDays(1).ToString("O") },
            new() { filename = "TestGame Ultra v1.2.0.7Z", url = "https://example.com/3.7z", size = 1000, updated = baseDate.AddDays(2).ToString("O") },
            new() { filename = "TestGame Ultra v1.3.0.rar", url = "https://example.com/4.rar", size = 1000, updated = baseDate.AddDays(3).ToString("O") },
        };
        
        var manifest = new ModManifest { files = files };
        var manifestJson = JsonSerializer.Serialize(manifest);
        
        var mockHandler = new MockHttpMessageHandler(manifestJson);
        var httpClient = new HttpClient(mockHandler);
        var service = new ModVersionService(new TestPathService(), httpClient);
        
        var result = await service.GetLast5VersionsAsync("TestGame");
        
        Assert.Equal(new[] { "TestGame Ultra v1.2.0.7Z", "TestGame Ultra v1.0.0.zip" }, result.Select(v => v.FileName));
        Assert.Equal("1.2.0", result[0].Version);
    }

    #endregion

    /// <summary>
    /// Mock HTTP message handler for testing.
    /// </summary>
    private class MockHttpMessageHandler : HttpMessageHandler
    {
        private readonly string _responseContent;
        private readonly HttpStatusCode _statusCode;

        public MockHttpMessageHandler(string responseContent, HttpStatusCode statusCode = HttpStatusCode.OK)
        {
            _responseContent = responseContent;
            _statusCode = statusCode;
        }

        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            var response = new HttpResponseMessage(_statusCode)
            {
                Content = new StringContent(_responseContent)
            };
            return Task.FromResult(response);
        }
    }
}
