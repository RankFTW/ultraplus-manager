using FsCheck;
using FsCheck.Xunit;
using UltraPlusManager.Linux.Services;
using Xunit;

namespace UltraPlusManager.Linux.Tests.Properties;

/// <summary>
/// Property-based tests for ManualOverrideService.
/// </summary>
public class ManualOverrideTests
{
    /// <summary>
    /// Property 16: Manual Override Persistence
    /// Validates: Requirements 9.3, 9.4
    /// 
    /// When a manual override is saved, it should be retrievable immediately
    /// and after reloading from disk.
    /// </summary>
    [Property(MaxTest = 100)]
    public bool SavedOverride_ShouldBeRetrievable(NonEmptyString gameNameNes, NonEmptyString pathNes)
    {
        var gameName = gameNameNes.Get.Trim();
        var path = pathNes.Get.Trim();
        
        // Skip empty strings after trim
        if (string.IsNullOrWhiteSpace(gameName) || string.IsNullOrWhiteSpace(path))
            return true;
        
        // Create a temp directory for testing
        var tempDir = Path.Combine(Path.GetTempPath(), $"umm_test_{Guid.NewGuid()}");
        Directory.CreateDirectory(tempDir);
        
        try
        {
            var pathService = new TestPathService(tempDir);
            var service = new ManualOverrideService(pathService);
            
            // Save override
            service.SaveOverride(gameName, path);
            
            // Should be retrievable immediately
            var retrieved = service.GetOverride(gameName);
            if (retrieved == null)
                return false;
            
            // Path should be normalized (forward slashes)
            var expectedPath = path.Replace('\\', '/');
            if (retrieved != expectedPath)
                return false;
            
            // HasOverride should return true
            if (!service.HasOverride(gameName))
                return false;
            
            // Create new service instance to test persistence
            var service2 = new ManualOverrideService(pathService);
            var retrieved2 = service2.GetOverride(gameName);
            
            return retrieved2 == expectedPath;
        }
        finally
        {
            // Cleanup
            try { Directory.Delete(tempDir, true); } catch { }
        }
    }
    
    /// <summary>
    /// Property 17: Override Removal Re-Detection
    /// Validates: Requirements 9.7
    /// 
    /// When a manual override is removed, it should no longer be retrievable.
    /// </summary>
    [Property(MaxTest = 100)]
    public bool RemovedOverride_ShouldNotBeRetrievable(NonEmptyString gameNameNes, NonEmptyString pathNes)
    {
        var gameName = gameNameNes.Get.Trim();
        var path = pathNes.Get.Trim();
        
        if (string.IsNullOrWhiteSpace(gameName) || string.IsNullOrWhiteSpace(path))
            return true;
        
        var tempDir = Path.Combine(Path.GetTempPath(), $"umm_test_{Guid.NewGuid()}");
        Directory.CreateDirectory(tempDir);
        
        try
        {
            var pathService = new TestPathService(tempDir);
            var service = new ManualOverrideService(pathService);
            
            // Save then remove
            service.SaveOverride(gameName, path);
            service.RemoveOverride(gameName);
            
            // Should not be retrievable
            if (service.GetOverride(gameName) != null)
                return false;
            
            if (service.HasOverride(gameName))
                return false;
            
            // Persistence check - new instance should also not have it
            var service2 = new ManualOverrideService(pathService);
            return service2.GetOverride(gameName) == null && !service2.HasOverride(gameName);
        }
        finally
        {
            try { Directory.Delete(tempDir, true); } catch { }
        }
    }
    
    /// <summary>
    /// Multiple overrides should be stored independently.
    /// </summary>
    [Fact]
    public void MultipleOverrides_ShouldBeIndependent()
    {
        var game1 = "TestGame1";
        var path1 = "/home/user/games/game1";
        var game2 = "TestGame2";
        var path2 = "/home/user/games/game2";
        
        var tempDir = Path.Combine(Path.GetTempPath(), $"umm_test_{Guid.NewGuid()}");
        Directory.CreateDirectory(tempDir);
        
        try
        {
            var pathService = new TestPathService(tempDir);
            var service = new ManualOverrideService(pathService);
            
            // Save both overrides
            service.SaveOverride(game1, path1);
            service.SaveOverride(game2, path2);
            
            // Both should be retrievable
            Assert.Equal(path1, service.GetOverride(game1));
            Assert.Equal(path2, service.GetOverride(game2));
            
            // Remove one, other should remain
            service.RemoveOverride(game1);
            
            Assert.Null(service.GetOverride(game1));
            Assert.Equal(path2, service.GetOverride(game2));
        }
        finally
        {
            try { Directory.Delete(tempDir, true); } catch { }
        }
    }
    
    /// <summary>
    /// Override update replaces existing value.
    /// </summary>
    [Fact]
    public void OverrideUpdate_ReplacesExistingValue()
    {
        var gameName = "TestGame";
        var path1 = "/home/user/games/old";
        var path2 = "/home/user/games/new";
        
        var tempDir = Path.Combine(Path.GetTempPath(), $"umm_test_{Guid.NewGuid()}");
        Directory.CreateDirectory(tempDir);
        
        try
        {
            var pathService = new TestPathService(tempDir);
            var service = new ManualOverrideService(pathService);
            
            service.SaveOverride(gameName, path1);
            Assert.Equal(path1, service.GetOverride(gameName));
            
            service.SaveOverride(gameName, path2);
            Assert.Equal(path2, service.GetOverride(gameName));
        }
        finally
        {
            try { Directory.Delete(tempDir, true); } catch { }
        }
    }
    
    /// <summary>
    /// LoadOverrides returns all saved overrides.
    /// </summary>
    [Fact]
    public void LoadOverrides_ReturnsAllSavedOverrides()
    {
        var tempDir = Path.Combine(Path.GetTempPath(), $"umm_test_{Guid.NewGuid()}");
        Directory.CreateDirectory(tempDir);
        
        try
        {
            var pathService = new TestPathService(tempDir);
            var service = new ManualOverrideService(pathService);
            
            service.SaveOverride("Game1", "/path/1");
            service.SaveOverride("Game2", "/path/2");
            service.SaveOverride("Game3", "/path/3");
            
            var all = service.LoadOverrides();
            
            Assert.Equal(3, all.Count);
            Assert.Equal("/path/1", all["Game1"]);
            Assert.Equal("/path/2", all["Game2"]);
            Assert.Equal("/path/3", all["Game3"]);
        }
        finally
        {
            try { Directory.Delete(tempDir, true); } catch { }
        }
    }
    
    /// <summary>
    /// Test helper - PathService that uses a custom data path.
    /// </summary>
    private class TestPathService : IPathService
    {
        private readonly string _dataPath;
        
        public TestPathService(string dataPath)
        {
            _dataPath = dataPath;
            if (!Directory.Exists(_dataPath))
                Directory.CreateDirectory(_dataPath);
        }
        
        public string GetDataPath() => _dataPath;
        public string GetGameDatabasePath() => CombinePath(_dataPath, "gamedata.json");
        
        public string CombinePath(params string[] paths)
        {
            if (paths == null || paths.Length == 0) return string.Empty;
            return Path.Combine(paths).Replace('\\', '/');
        }
        
        public bool DirectoryExists(string path) => Directory.Exists(ExpandPath(path));
        public bool FileExists(string path) => File.Exists(ExpandPath(path));
        
        public string ExpandPath(string path)
        {
            if (string.IsNullOrEmpty(path)) return path;
            if (path.StartsWith("~/") || path == "~")
            {
                var home = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
                path = path == "~" ? home : Path.Combine(home, path.Substring(2));
            }
            return path.Replace('\\', '/');
        }
    }
}
