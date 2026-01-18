using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Json;
using FsCheck;
using FsCheck.Xunit;
using UltraPlusManager.Linux.Models;
using UltraPlusManager.Linux.Services;
using Xunit;

namespace UltraPlusManager.Linux.Tests.Properties;

/// <summary>
/// Property-based tests for ModService install registry functionality.
/// Feature: avalonia-linux-port
/// </summary>
public class ModServiceTests : IDisposable
{
    private readonly string _testDataPath;
    private readonly TestPathService _pathService;

    public ModServiceTests()
    {
        // Create a unique temp directory for each test run
        _testDataPath = Path.Combine(Path.GetTempPath(), $"ultraplus-test-{Guid.NewGuid():N}");
        Directory.CreateDirectory(_testDataPath);
        _pathService = new TestPathService(_testDataPath);
    }

    public void Dispose()
    {
        // Clean up test directory
        try
        {
            if (Directory.Exists(_testDataPath))
            {
                Directory.Delete(_testDataPath, recursive: true);
            }
        }
        catch
        {
            // Ignore cleanup errors
        }
    }

    #region Property 20: Install Registry Round-Trip

    /// <summary>
    /// Property 20: Install Registry Round-Trip
    /// For any mod installation that tracks N files, the install registry should contain exactly 
    /// those N file paths, and uninstalling should remove all tracked files.
    /// Validates: Requirements 11.4, 11.8
    /// </summary>
    [Property(MaxTest = 100)]
    public bool InstallRegistry_RoundTrip_PreservesFileCount(
        NonEmptyString gameName,
        PositiveInt fileCount)
    {
        // Constrain file count to reasonable values (1-50)
        var count = Math.Min(fileCount.Get, 50);
        
        // Sanitize game name to avoid invalid characters
        var sanitizedGameName = SanitizeGameName(gameName.Get);
        if (string.IsNullOrWhiteSpace(sanitizedGameName))
        {
            return true; // Skip invalid game names
        }

        // Create a list of file paths
        var filePaths = Enumerable.Range(0, count)
            .Select(i => $"/path/to/game/{sanitizedGameName}/file{i}.dll")
            .ToList();

        // Create an InstallRegistry with the files
        var original = new InstallRegistry
        {
            Installations = new Dictionary<string, InstallMetadata>
            {
                [sanitizedGameName] = new InstallMetadata
                {
                    Version = "1.0.0",
                    InstalledDate = DateTime.UtcNow,
                    InstalledFiles = filePaths
                }
            }
        };

        // Serialize and deserialize (simulating save/load)
        var json = JsonSerializer.Serialize(original, new JsonSerializerOptions { WriteIndented = true });
        var deserialized = JsonSerializer.Deserialize<InstallRegistry>(json);

        // Verify round-trip preserves file count
        if (deserialized == null)
            return false;

        if (!deserialized.Installations.TryGetValue(sanitizedGameName, out var metadata))
            return false;

        // Property: The number of tracked files should match exactly
        return metadata.InstalledFiles.Count == count;
    }

    /// <summary>
    /// Property 20: Install Registry Round-Trip - All file paths are preserved exactly.
    /// Validates: Requirements 11.4, 11.8
    /// </summary>
    [Property(MaxTest = 100)]
    public bool InstallRegistry_RoundTrip_PreservesAllFilePaths(
        NonEmptyString gameName,
        NonEmptyString[] filePaths)
    {
        // Sanitize game name
        var sanitizedGameName = SanitizeGameName(gameName.Get);
        if (string.IsNullOrWhiteSpace(sanitizedGameName))
        {
            return true;
        }

        // Sanitize and deduplicate file paths
        var sanitizedPaths = (filePaths ?? Array.Empty<NonEmptyString>())
            .Select(p => SanitizeFilePath(p.Get))
            .Where(p => !string.IsNullOrWhiteSpace(p))
            .Distinct()
            .ToList();

        if (sanitizedPaths.Count == 0)
        {
            return true; // Skip if no valid paths
        }

        // Create an InstallRegistry with the files
        var original = new InstallRegistry
        {
            Installations = new Dictionary<string, InstallMetadata>
            {
                [sanitizedGameName] = new InstallMetadata
                {
                    Version = "1.2.3",
                    InstalledDate = DateTime.UtcNow,
                    InstalledFiles = sanitizedPaths
                }
            }
        };

        // Serialize and deserialize
        var json = JsonSerializer.Serialize(original, new JsonSerializerOptions { WriteIndented = true });
        var deserialized = JsonSerializer.Deserialize<InstallRegistry>(json);

        if (deserialized == null)
            return false;

        if (!deserialized.Installations.TryGetValue(sanitizedGameName, out var metadata))
            return false;

        // Property: All file paths should be preserved exactly
        if (metadata.InstalledFiles.Count != sanitizedPaths.Count)
            return false;

        // Check that all paths are present and in the same order
        for (int i = 0; i < sanitizedPaths.Count; i++)
        {
            if (metadata.InstalledFiles[i] != sanitizedPaths[i])
                return false;
        }

        return true;
    }

    /// <summary>
    /// Property 20: Install Registry Round-Trip - Version is preserved.
    /// Validates: Requirements 11.4, 11.8
    /// </summary>
    [Property(MaxTest = 100)]
    public bool InstallRegistry_RoundTrip_PreservesVersion(
        NonEmptyString gameName,
        PositiveInt major,
        PositiveInt minor,
        PositiveInt patch)
    {
        var sanitizedGameName = SanitizeGameName(gameName.Get);
        if (string.IsNullOrWhiteSpace(sanitizedGameName))
        {
            return true;
        }

        var version = $"{major.Get % 100}.{minor.Get % 100}.{patch.Get % 100}";

        var original = new InstallRegistry
        {
            Installations = new Dictionary<string, InstallMetadata>
            {
                [sanitizedGameName] = new InstallMetadata
                {
                    Version = version,
                    InstalledDate = DateTime.UtcNow,
                    InstalledFiles = new List<string> { "/path/to/file.dll" }
                }
            }
        };

        var json = JsonSerializer.Serialize(original, new JsonSerializerOptions { WriteIndented = true });
        var deserialized = JsonSerializer.Deserialize<InstallRegistry>(json);

        if (deserialized == null)
            return false;

        if (!deserialized.Installations.TryGetValue(sanitizedGameName, out var metadata))
            return false;

        // Property: Version should be preserved exactly
        return metadata.Version == version;
    }

    /// <summary>
    /// Property 20: Install Registry Round-Trip - Multiple games are preserved.
    /// Validates: Requirements 11.4, 11.8
    /// </summary>
    [Property(MaxTest = 100)]
    public bool InstallRegistry_RoundTrip_PreservesMultipleGames(PositiveInt gameCount)
    {
        // Constrain game count to reasonable values (1-20)
        var count = Math.Min(gameCount.Get, 20);

        var original = new InstallRegistry
        {
            Installations = new Dictionary<string, InstallMetadata>()
        };

        // Add multiple games
        for (int i = 0; i < count; i++)
        {
            var gameName = $"Game{i}";
            original.Installations[gameName] = new InstallMetadata
            {
                Version = $"1.{i}.0",
                InstalledDate = DateTime.UtcNow.AddDays(-i),
                InstalledFiles = Enumerable.Range(0, i + 1)
                    .Select(j => $"/path/to/{gameName}/file{j}.dll")
                    .ToList()
            };
        }

        var json = JsonSerializer.Serialize(original, new JsonSerializerOptions { WriteIndented = true });
        var deserialized = JsonSerializer.Deserialize<InstallRegistry>(json);

        if (deserialized == null)
            return false;

        // Property: All games should be preserved
        if (deserialized.Installations.Count != count)
            return false;

        // Verify each game's data
        for (int i = 0; i < count; i++)
        {
            var gameName = $"Game{i}";
            if (!deserialized.Installations.TryGetValue(gameName, out var metadata))
                return false;

            if (metadata.Version != $"1.{i}.0")
                return false;

            if (metadata.InstalledFiles.Count != i + 1)
                return false;
        }

        return true;
    }

    /// <summary>
    /// Property 20: Install Registry Round-Trip - InstalledDate is preserved.
    /// Validates: Requirements 11.4, 11.8
    /// </summary>
    [Property(MaxTest = 100)]
    public bool InstallRegistry_RoundTrip_PreservesInstalledDate(
        NonEmptyString gameName,
        PositiveInt daysAgo)
    {
        var sanitizedGameName = SanitizeGameName(gameName.Get);
        if (string.IsNullOrWhiteSpace(sanitizedGameName))
        {
            return true;
        }

        // Create a date in the past (constrained to reasonable range)
        var installedDate = DateTime.UtcNow.AddDays(-(daysAgo.Get % 365));

        var original = new InstallRegistry
        {
            Installations = new Dictionary<string, InstallMetadata>
            {
                [sanitizedGameName] = new InstallMetadata
                {
                    Version = "1.0.0",
                    InstalledDate = installedDate,
                    InstalledFiles = new List<string> { "/path/to/file.dll" }
                }
            }
        };

        var json = JsonSerializer.Serialize(original, new JsonSerializerOptions { WriteIndented = true });
        var deserialized = JsonSerializer.Deserialize<InstallRegistry>(json);

        if (deserialized == null)
            return false;

        if (!deserialized.Installations.TryGetValue(sanitizedGameName, out var metadata))
            return false;

        // Property: InstalledDate should be preserved (within 1 second tolerance for serialization)
        var timeDiff = Math.Abs((metadata.InstalledDate - installedDate).TotalSeconds);
        return timeDiff < 1;
    }

    #endregion

    #region Unit Tests for Install Registry

    /// <summary>
    /// Empty registry serializes and deserializes correctly.
    /// </summary>
    [Fact]
    public void InstallRegistry_EmptyRegistry_RoundTrip()
    {
        var original = new InstallRegistry();

        var json = JsonSerializer.Serialize(original);
        var deserialized = JsonSerializer.Deserialize<InstallRegistry>(json);

        Assert.NotNull(deserialized);
        Assert.Empty(deserialized.Installations);
    }

    /// <summary>
    /// Single game with single file round-trips correctly.
    /// </summary>
    [Fact]
    public void InstallRegistry_SingleGameSingleFile_RoundTrip()
    {
        var original = new InstallRegistry
        {
            Installations = new Dictionary<string, InstallMetadata>
            {
                ["TestGame"] = new InstallMetadata
                {
                    Version = "1.0.0",
                    InstalledDate = new DateTime(2024, 1, 15, 10, 30, 0, DateTimeKind.Utc),
                    InstalledFiles = new List<string> { "/path/to/game/file.dll" }
                }
            }
        };

        var json = JsonSerializer.Serialize(original, new JsonSerializerOptions { WriteIndented = true });
        var deserialized = JsonSerializer.Deserialize<InstallRegistry>(json);

        Assert.NotNull(deserialized);
        Assert.Single(deserialized.Installations);
        Assert.True(deserialized.Installations.ContainsKey("TestGame"));

        var metadata = deserialized.Installations["TestGame"];
        Assert.Equal("1.0.0", metadata.Version);
        Assert.Single(metadata.InstalledFiles);
        Assert.Equal("/path/to/game/file.dll", metadata.InstalledFiles[0]);
    }

    /// <summary>
    /// Multiple files are preserved in order.
    /// </summary>
    [Fact]
    public void InstallRegistry_MultipleFiles_PreservesOrder()
    {
        var files = new List<string>
        {
            "/path/to/game/file1.dll",
            "/path/to/game/file2.ini",
            "/path/to/game/subdir/file3.pak",
            "/path/to/game/another/deep/path/file4.txt"
        };

        var original = new InstallRegistry
        {
            Installations = new Dictionary<string, InstallMetadata>
            {
                ["TestGame"] = new InstallMetadata
                {
                    Version = "2.0.0",
                    InstalledDate = DateTime.UtcNow,
                    InstalledFiles = files
                }
            }
        };

        var json = JsonSerializer.Serialize(original, new JsonSerializerOptions { WriteIndented = true });
        var deserialized = JsonSerializer.Deserialize<InstallRegistry>(json);

        Assert.NotNull(deserialized);
        var metadata = deserialized.Installations["TestGame"];
        Assert.Equal(4, metadata.InstalledFiles.Count);
        Assert.Equal(files, metadata.InstalledFiles);
    }

    /// <summary>
    /// File paths with special characters are preserved.
    /// </summary>
    [Fact]
    public void InstallRegistry_SpecialCharactersInPaths_Preserved()
    {
        var files = new List<string>
        {
            "/path/to/game/file with spaces.dll",
            "/path/to/game/file-with-dashes.ini",
            "/path/to/game/file_with_underscores.pak"
        };

        var original = new InstallRegistry
        {
            Installations = new Dictionary<string, InstallMetadata>
            {
                ["Test Game"] = new InstallMetadata
                {
                    Version = "1.0.0",
                    InstalledDate = DateTime.UtcNow,
                    InstalledFiles = files
                }
            }
        };

        var json = JsonSerializer.Serialize(original, new JsonSerializerOptions { WriteIndented = true });
        var deserialized = JsonSerializer.Deserialize<InstallRegistry>(json);

        Assert.NotNull(deserialized);
        Assert.True(deserialized.Installations.ContainsKey("Test Game"));
        Assert.Equal(files, deserialized.Installations["Test Game"].InstalledFiles);
    }

    /// <summary>
    /// Null version is handled correctly.
    /// </summary>
    [Fact]
    public void InstallRegistry_NullVersion_RoundTrip()
    {
        var original = new InstallRegistry
        {
            Installations = new Dictionary<string, InstallMetadata>
            {
                ["TestGame"] = new InstallMetadata
                {
                    Version = null,
                    InstalledDate = DateTime.UtcNow,
                    InstalledFiles = new List<string> { "/path/to/file.dll" }
                }
            }
        };

        var json = JsonSerializer.Serialize(original);
        var deserialized = JsonSerializer.Deserialize<InstallRegistry>(json);

        Assert.NotNull(deserialized);
        Assert.Null(deserialized.Installations["TestGame"].Version);
    }

    /// <summary>
    /// Empty file list is handled correctly.
    /// </summary>
    [Fact]
    public void InstallRegistry_EmptyFileList_RoundTrip()
    {
        var original = new InstallRegistry
        {
            Installations = new Dictionary<string, InstallMetadata>
            {
                ["TestGame"] = new InstallMetadata
                {
                    Version = "1.0.0",
                    InstalledDate = DateTime.UtcNow,
                    InstalledFiles = new List<string>()
                }
            }
        };

        var json = JsonSerializer.Serialize(original);
        var deserialized = JsonSerializer.Deserialize<InstallRegistry>(json);

        Assert.NotNull(deserialized);
        Assert.Empty(deserialized.Installations["TestGame"].InstalledFiles);
    }

    /// <summary>
    /// Real-world JSON format can be deserialized.
    /// </summary>
    [Fact]
    public void InstallRegistry_RealWorldFormat_Deserializes()
    {
        var json = """
        {
          "Installations": {
            "Cyberpunk2077": {
              "Version": "3.1.5",
              "InstalledDate": "2024-01-15T10:30:00Z",
              "InstalledFiles": [
                "/home/user/.steam/steam/steamapps/common/Cyberpunk 2077/bin/x64/plugins/cyber_engine_tweaks/mods/UltraPlus/init.lua",
                "/home/user/.steam/steam/steamapps/common/Cyberpunk 2077/bin/x64/plugins/cyber_engine_tweaks/mods/UltraPlus/config.json"
              ]
            }
          }
        }
        """;

        var registry = JsonSerializer.Deserialize<InstallRegistry>(json);

        Assert.NotNull(registry);
        Assert.Single(registry.Installations);
        Assert.True(registry.Installations.ContainsKey("Cyberpunk2077"));

        var metadata = registry.Installations["Cyberpunk2077"];
        Assert.Equal("3.1.5", metadata.Version);
        Assert.Equal(2, metadata.InstalledFiles.Count);
        Assert.Contains("init.lua", metadata.InstalledFiles[0]);
    }

    #endregion

    #region Property 21: Config Merge Preservation

    /// <summary>
    /// Property 21: Config Merge Preservation
    /// For any existing config file with user-modified values and a new config file, 
    /// merging should preserve all user values that exist in both configs.
    /// Validates: Requirements 11.5
    /// </summary>
    [Property(MaxTest = 100)]
    public bool ConfigMerge_PreservesUserValuesForCommonKeys(
        NonEmptyString[] commonKeys,
        NonEmptyString[] userValues,
        NonEmptyString[] newValues)
    {
        // Ensure we have matching arrays
        var keys = (commonKeys ?? Array.Empty<NonEmptyString>())
            .Select(k => SanitizeConfigKey(k.Get))
            .Where(k => !string.IsNullOrWhiteSpace(k))
            .Distinct()
            .Take(20)
            .ToArray();

        if (keys.Length == 0)
        {
            return true; // Skip if no valid keys
        }

        var userVals = (userValues ?? Array.Empty<NonEmptyString>())
            .Select(v => SanitizeConfigValue(v.Get))
            .ToArray();

        var newVals = (newValues ?? Array.Empty<NonEmptyString>())
            .Select(v => SanitizeConfigValue(v.Get))
            .ToArray();

        // Build backup content (user's existing config)
        var backupLines = new List<string>();
        for (int i = 0; i < keys.Length; i++)
        {
            var userVal = i < userVals.Length ? userVals[i] : "user_default";
            backupLines.Add($"{keys[i]}={userVal}");
        }
        var backupContent = string.Join("\n", backupLines);

        // Build new config content (from mod)
        var newConfigLines = new List<string>();
        for (int i = 0; i < keys.Length; i++)
        {
            var newVal = i < newVals.Length ? newVals[i] : "new_default";
            newConfigLines.Add($"{keys[i]}={newVal}");
        }
        var newConfigContent = string.Join("\n", newConfigLines);

        // Merge
        var mergedContent = ModService.MergeConfigContents(backupContent, newConfigContent);

        // Parse merged content
        var mergedValues = ParseConfigContent(mergedContent);

        // Property: All user values for common keys should be preserved
        for (int i = 0; i < keys.Length; i++)
        {
            var key = keys[i];
            var expectedUserValue = i < userVals.Length ? userVals[i] : "user_default";

            if (!mergedValues.TryGetValue(key, out var actualValue))
            {
                return false; // Key should exist in merged content
            }

            if (actualValue != expectedUserValue)
            {
                return false; // User value should be preserved
            }
        }

        return true;
    }

    /// <summary>
    /// Property 21: Config Merge Preservation - New keys from new config are kept.
    /// Validates: Requirements 11.5
    /// </summary>
    [Property(MaxTest = 100)]
    public bool ConfigMerge_KeepsNewKeysFromNewConfig(
        NonEmptyString[] newOnlyKeys,
        NonEmptyString[] newOnlyValues)
    {
        // Keys that only exist in the new config
        var keys = (newOnlyKeys ?? Array.Empty<NonEmptyString>())
            .Select(k => SanitizeConfigKey(k.Get))
            .Where(k => !string.IsNullOrWhiteSpace(k))
            .Distinct()
            .Take(20)
            .ToArray();

        if (keys.Length == 0)
        {
            return true;
        }

        var values = (newOnlyValues ?? Array.Empty<NonEmptyString>())
            .Select(v => SanitizeConfigValue(v.Get))
            .ToArray();

        // Backup content has different keys (no overlap)
        var backupContent = "OldKey1=oldvalue1\nOldKey2=oldvalue2";

        // New config has the new keys
        var newConfigLines = new List<string>();
        for (int i = 0; i < keys.Length; i++)
        {
            var val = i < values.Length ? values[i] : "new_value";
            newConfigLines.Add($"{keys[i]}={val}");
        }
        var newConfigContent = string.Join("\n", newConfigLines);

        // Merge
        var mergedContent = ModService.MergeConfigContents(backupContent, newConfigContent);

        // Parse merged content
        var mergedValues = ParseConfigContent(mergedContent);

        // Property: All new keys should be present with their original values
        for (int i = 0; i < keys.Length; i++)
        {
            var key = keys[i];
            var expectedValue = i < values.Length ? values[i] : "new_value";

            if (!mergedValues.TryGetValue(key, out var actualValue))
            {
                return false; // New key should exist
            }

            if (actualValue != expectedValue)
            {
                return false; // New key should have its original value
            }
        }

        return true;
    }

    /// <summary>
    /// Property 21: Config Merge Preservation - Keys only in backup are not added.
    /// Validates: Requirements 11.5
    /// </summary>
    [Property(MaxTest = 100)]
    public bool ConfigMerge_DoesNotAddBackupOnlyKeys(
        NonEmptyString[] backupOnlyKeys,
        NonEmptyString[] backupOnlyValues)
    {
        // Keys that only exist in the backup (user's old config)
        var keys = (backupOnlyKeys ?? Array.Empty<NonEmptyString>())
            .Select(k => SanitizeConfigKey(k.Get))
            .Where(k => !string.IsNullOrWhiteSpace(k))
            .Distinct()
            .Take(20)
            .ToArray();

        if (keys.Length == 0)
        {
            return true;
        }

        var values = (backupOnlyValues ?? Array.Empty<NonEmptyString>())
            .Select(v => SanitizeConfigValue(v.Get))
            .ToArray();

        // Backup content has the backup-only keys
        var backupLines = new List<string>();
        for (int i = 0; i < keys.Length; i++)
        {
            var val = i < values.Length ? values[i] : "backup_value";
            backupLines.Add($"{keys[i]}={val}");
        }
        var backupContent = string.Join("\n", backupLines);

        // New config has different keys (no overlap)
        var newConfigContent = "NewKey1=newvalue1\nNewKey2=newvalue2";

        // Merge
        var mergedContent = ModService.MergeConfigContents(backupContent, newConfigContent);

        // Parse merged content
        var mergedValues = ParseConfigContent(mergedContent);

        // Property: Backup-only keys should NOT be in merged content
        foreach (var key in keys)
        {
            if (mergedValues.ContainsKey(key))
            {
                return false; // Backup-only key should not be added
            }
        }

        return true;
    }

    /// <summary>
    /// Property 21: Config Merge Preservation - Comments are preserved from new config.
    /// Validates: Requirements 11.5
    /// </summary>
    [Property(MaxTest = 100)]
    public bool ConfigMerge_PreservesCommentsFromNewConfig(
        NonEmptyString[] commentTexts,
        NonEmptyString key,
        NonEmptyString userValue,
        NonEmptyString newValue)
    {
        var comments = (commentTexts ?? Array.Empty<NonEmptyString>())
            .Select(c => "; " + SanitizeConfigValue(c.Get))
            .Take(10)
            .ToArray();

        var sanitizedKey = SanitizeConfigKey(key.Get);
        if (string.IsNullOrWhiteSpace(sanitizedKey))
        {
            return true;
        }

        var sanitizedUserValue = SanitizeConfigValue(userValue.Get);
        var sanitizedNewValue = SanitizeConfigValue(newValue.Get);

        // Backup content (user's config)
        var backupContent = $"{sanitizedKey}={sanitizedUserValue}";

        // New config with comments
        var newConfigLines = new List<string>();
        newConfigLines.AddRange(comments);
        newConfigLines.Add($"{sanitizedKey}={sanitizedNewValue}");
        var newConfigContent = string.Join("\n", newConfigLines);

        // Merge
        var mergedContent = ModService.MergeConfigContents(backupContent, newConfigContent);

        // Property: All comments from new config should be preserved
        foreach (var comment in comments)
        {
            if (!mergedContent.Contains(comment))
            {
                return false; // Comment should be preserved
            }
        }

        return true;
    }

    /// <summary>
    /// Property 21: Config Merge Preservation - Mixed scenario with common, new-only, and backup-only keys.
    /// Validates: Requirements 11.5
    /// </summary>
    [Property(MaxTest = 100)]
    public bool ConfigMerge_MixedScenario_CorrectBehavior(
        PositiveInt commonCount,
        PositiveInt newOnlyCount,
        PositiveInt backupOnlyCount)
    {
        // Constrain counts
        var numCommon = Math.Min(commonCount.Get, 10);
        var numNewOnly = Math.Min(newOnlyCount.Get, 10);
        var numBackupOnly = Math.Min(backupOnlyCount.Get, 10);

        // Generate keys
        var commonKeys = Enumerable.Range(0, numCommon).Select(i => $"CommonKey{i}").ToArray();
        var newOnlyKeys = Enumerable.Range(0, numNewOnly).Select(i => $"NewOnlyKey{i}").ToArray();
        var backupOnlyKeys = Enumerable.Range(0, numBackupOnly).Select(i => $"BackupOnlyKey{i}").ToArray();

        // Build backup content
        var backupLines = new List<string>();
        foreach (var key in commonKeys)
        {
            backupLines.Add($"{key}=user_value");
        }
        foreach (var key in backupOnlyKeys)
        {
            backupLines.Add($"{key}=backup_only_value");
        }
        var backupContent = string.Join("\n", backupLines);

        // Build new config content
        var newConfigLines = new List<string>();
        foreach (var key in commonKeys)
        {
            newConfigLines.Add($"{key}=new_value");
        }
        foreach (var key in newOnlyKeys)
        {
            newConfigLines.Add($"{key}=new_only_value");
        }
        var newConfigContent = string.Join("\n", newConfigLines);

        // Merge
        var mergedContent = ModService.MergeConfigContents(backupContent, newConfigContent);
        var mergedValues = ParseConfigContent(mergedContent);

        // Verify common keys have user values
        foreach (var key in commonKeys)
        {
            if (!mergedValues.TryGetValue(key, out var value) || value != "user_value")
            {
                return false;
            }
        }

        // Verify new-only keys have new values
        foreach (var key in newOnlyKeys)
        {
            if (!mergedValues.TryGetValue(key, out var value) || value != "new_only_value")
            {
                return false;
            }
        }

        // Verify backup-only keys are NOT present
        foreach (var key in backupOnlyKeys)
        {
            if (mergedValues.ContainsKey(key))
            {
                return false;
            }
        }

        return true;
    }

    #endregion

    #region Unit Tests for Config Merge

    /// <summary>
    /// Empty backup content returns new config unchanged.
    /// </summary>
    [Fact]
    public void ConfigMerge_EmptyBackup_ReturnsNewConfig()
    {
        var newConfig = "Key1=value1\nKey2=value2";
        var result = ModService.MergeConfigContents("", newConfig);

        Assert.Equal(newConfig, result);
    }

    /// <summary>
    /// Empty new config returns empty string.
    /// </summary>
    [Fact]
    public void ConfigMerge_EmptyNewConfig_ReturnsEmpty()
    {
        var backup = "Key1=value1\nKey2=value2";
        var result = ModService.MergeConfigContents(backup, "");

        Assert.Equal(string.Empty, result);
    }

    /// <summary>
    /// Null backup content returns new config.
    /// </summary>
    [Fact]
    public void ConfigMerge_NullBackup_ReturnsNewConfig()
    {
        var newConfig = "Key1=value1";
        var result = ModService.MergeConfigContents(null!, newConfig);

        Assert.Equal(newConfig, result);
    }

    /// <summary>
    /// User value is preserved for common key.
    /// </summary>
    [Fact]
    public void ConfigMerge_CommonKey_PreservesUserValue()
    {
        var backup = "RayTracing=enabled";
        var newConfig = "RayTracing=disabled";

        var result = ModService.MergeConfigContents(backup, newConfig);
        var values = ParseConfigContent(result);

        Assert.Equal("enabled", values["RayTracing"]);
    }

    /// <summary>
    /// New key from new config is kept.
    /// </summary>
    [Fact]
    public void ConfigMerge_NewKey_IsKept()
    {
        var backup = "OldKey=oldvalue";
        var newConfig = "NewKey=newvalue";

        var result = ModService.MergeConfigContents(backup, newConfig);
        var values = ParseConfigContent(result);

        Assert.True(values.ContainsKey("NewKey"));
        Assert.Equal("newvalue", values["NewKey"]);
    }

    /// <summary>
    /// Backup-only key is not added to merged config.
    /// </summary>
    [Fact]
    public void ConfigMerge_BackupOnlyKey_NotAdded()
    {
        var backup = "BackupOnlyKey=backupvalue";
        var newConfig = "NewKey=newvalue";

        var result = ModService.MergeConfigContents(backup, newConfig);
        var values = ParseConfigContent(result);

        Assert.False(values.ContainsKey("BackupOnlyKey"));
    }

    /// <summary>
    /// Comments in new config are preserved.
    /// </summary>
    [Fact]
    public void ConfigMerge_Comments_Preserved()
    {
        var backup = "Key1=uservalue";
        var newConfig = "; This is a comment\nKey1=newvalue\n; Another comment";

        var result = ModService.MergeConfigContents(backup, newConfig);

        Assert.Contains("; This is a comment", result);
        Assert.Contains("; Another comment", result);
    }

    /// <summary>
    /// Empty lines in new config are preserved.
    /// </summary>
    [Fact]
    public void ConfigMerge_EmptyLines_Preserved()
    {
        var backup = "Key1=uservalue";
        var newConfig = "Key1=newvalue\n\nKey2=value2";

        var result = ModService.MergeConfigContents(backup, newConfig);
        var lines = result.Split(new[] { '\r', '\n' });

        // Should have an empty line
        Assert.Contains(string.Empty, lines);
    }

    /// <summary>
    /// Multiple common keys all preserve user values.
    /// </summary>
    [Fact]
    public void ConfigMerge_MultipleCommonKeys_AllPreserved()
    {
        var backup = "Key1=user1\nKey2=user2\nKey3=user3";
        var newConfig = "Key1=new1\nKey2=new2\nKey3=new3";

        var result = ModService.MergeConfigContents(backup, newConfig);
        var values = ParseConfigContent(result);

        Assert.Equal("user1", values["Key1"]);
        Assert.Equal("user2", values["Key2"]);
        Assert.Equal("user3", values["Key3"]);
    }

    /// <summary>
    /// Mixed scenario with common, new-only, and backup-only keys.
    /// </summary>
    [Fact]
    public void ConfigMerge_MixedScenario_UnitTest_CorrectBehavior()
    {
        var backup = "CommonKey=uservalue\nBackupOnlyKey=backupvalue";
        var newConfig = "CommonKey=newvalue\nNewOnlyKey=newonlyvalue";

        var result = ModService.MergeConfigContents(backup, newConfig);
        var values = ParseConfigContent(result);

        // Common key should have user value
        Assert.Equal("uservalue", values["CommonKey"]);

        // New-only key should be present with new value
        Assert.True(values.ContainsKey("NewOnlyKey"));
        Assert.Equal("newonlyvalue", values["NewOnlyKey"]);

        // Backup-only key should NOT be present
        Assert.False(values.ContainsKey("BackupOnlyKey"));
    }

    /// <summary>
    /// Keys with special characters in values are handled correctly.
    /// </summary>
    [Fact]
    public void ConfigMerge_SpecialCharactersInValues_Handled()
    {
        var backup = "Path=C:/Games/Test Game/config.ini";
        var newConfig = "Path=default/path";

        var result = ModService.MergeConfigContents(backup, newConfig);
        var values = ParseConfigContent(result);

        Assert.Equal("C:/Games/Test Game/config.ini", values["Path"]);
    }

    /// <summary>
    /// Keys with equals sign in values are handled correctly.
    /// </summary>
    [Fact]
    public void ConfigMerge_EqualsInValue_Handled()
    {
        var backup = "Formula=a=b+c";
        var newConfig = "Formula=x=y";

        var result = ModService.MergeConfigContents(backup, newConfig);
        var values = ParseConfigContent(result);

        Assert.Equal("a=b+c", values["Formula"]);
    }

    #endregion

    #region Helper Methods

    /// <summary>
    /// Parses config content into a dictionary of key-value pairs.
    /// </summary>
    private static Dictionary<string, string> ParseConfigContent(string content)
    {
        var result = new Dictionary<string, string>(StringComparer.Ordinal);

        if (string.IsNullOrEmpty(content))
        {
            return result;
        }

        var lines = content.Split(new[] { '\r', '\n' }, StringSplitOptions.RemoveEmptyEntries);

        foreach (var line in lines)
        {
            // Skip comments and empty lines
            if (string.IsNullOrWhiteSpace(line) || line.TrimStart().StartsWith(";"))
            {
                continue;
            }

            // Parse key=value
            var equalsIndex = line.IndexOf('=');
            if (equalsIndex <= 0)
            {
                continue;
            }

            var key = line.Substring(0, equalsIndex);
            var value = line.Substring(equalsIndex + 1);
            result[key] = value;
        }

        return result;
    }

    /// <summary>
    /// Sanitizes a config key to avoid invalid characters.
    /// </summary>
    private static string SanitizeConfigKey(string key)
    {
        if (string.IsNullOrWhiteSpace(key))
            return string.Empty;

        // Remove control characters, equals signs, semicolons, and newlines
        var sanitized = new string(key
            .Where(c => !char.IsControl(c) && c != '=' && c != ';' && c != '\r' && c != '\n')
            .ToArray())
            .Trim();

        // Limit length
        if (sanitized.Length > 50)
            sanitized = sanitized.Substring(0, 50);

        return sanitized;
    }

    /// <summary>
    /// Sanitizes a config value to avoid invalid characters.
    /// </summary>
    private static string SanitizeConfigValue(string value)
    {
        if (string.IsNullOrWhiteSpace(value))
            return string.Empty;

        // Remove control characters and newlines (but allow equals signs in values)
        var sanitized = new string(value
            .Where(c => !char.IsControl(c) && c != '\r' && c != '\n')
            .ToArray())
            .Trim();

        // Limit length
        if (sanitized.Length > 100)
            sanitized = sanitized.Substring(0, 100);

        return sanitized;
    }

    /// <summary>
    /// Sanitizes game name to avoid invalid characters.
    /// </summary>
    private static string SanitizeGameName(string name)
    {
        if (string.IsNullOrWhiteSpace(name))
            return string.Empty;

        // Remove control characters and trim
        var sanitized = new string(name
            .Where(c => !char.IsControl(c))
            .ToArray())
            .Trim();

        // Limit length
        if (sanitized.Length > 50)
            sanitized = sanitized.Substring(0, 50);

        return sanitized;
    }

    /// <summary>
    /// Sanitizes file path to create valid test paths.
    /// </summary>
    private static string SanitizeFilePath(string path)
    {
        if (string.IsNullOrWhiteSpace(path))
            return string.Empty;

        // Remove control characters
        var sanitized = new string(path
            .Where(c => !char.IsControl(c))
            .ToArray())
            .Trim();

        // Ensure it looks like a path
        if (!sanitized.StartsWith("/"))
            sanitized = "/path/to/" + sanitized;

        // Limit length
        if (sanitized.Length > 200)
            sanitized = sanitized.Substring(0, 200);

        return sanitized;
    }

    #endregion

    #region Test Path Service

    /// <summary>
    /// Test implementation of IPathService for unit testing.
    /// </summary>
    private class TestPathService : IPathService
    {
        private readonly string _dataPath;

        public TestPathService(string dataPath)
        {
            _dataPath = dataPath;
        }

        public string GetDataPath() => _dataPath;
        public string GetGameDatabasePath() => CombinePath(_dataPath, "gamedata.json");
        public string CombinePath(params string[] paths) => string.Join("/", paths.Where(p => !string.IsNullOrEmpty(p)));
        public bool DirectoryExists(string path) => Directory.Exists(path);
        public bool FileExists(string path) => File.Exists(path);
        public string ExpandPath(string path) => path.Replace("~", "/home/testuser");
    }

    #endregion
}
