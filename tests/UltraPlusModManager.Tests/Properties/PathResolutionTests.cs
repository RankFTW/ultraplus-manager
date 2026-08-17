using System;
using System.IO;
using FsCheck;
using FsCheck.Xunit;
using UltraPlusModManager.Services;
using Xunit;

namespace UltraPlusModManager.Tests.Properties
{
    /// <summary>
    /// Property-based tests for PathResolutionService.
    /// Feature: symlink-hardlink-path-handling
    /// </summary>
    public class PathResolutionTests : IDisposable
    {
        private readonly string _tempRoot;
        private readonly PathResolutionService _service;

        public PathResolutionTests()
        {
            _tempRoot = Path.Combine(Path.GetTempPath(), $"path_resolution_test_{Guid.NewGuid():N}");
            Directory.CreateDirectory(_tempRoot);
            _service = new PathResolutionService();
        }

        public void Dispose()
        {
            try
            {
                if (Directory.Exists(_tempRoot))
                {
                    Directory.Delete(_tempRoot, true);
                }
            }
            catch { }
        }

        #region Property 1: Symlink Resolution Round-Trip

        /// <summary>
        /// Property 1: Symlink Resolution Round-Trip
        /// For any symlink or junction pointing to an existing target, resolving the symlink path 
        /// should return the actual target path, and the resolved path should exist on the file system.
        /// Validates: Requirements 1.1, 1.3
        /// </summary>
        [Fact]
        [Trait("Feature", "symlink-hardlink-path-handling")]
        [Trait("Property", "1: Symlink Resolution Round-Trip")]
        public void Property1_SymlinkResolution_ReturnsTargetPath_WhenTargetExists()
        {
            // Arrange - Create a real directory and a symlink to it
            var realDir = Path.Combine(_tempRoot, "real_directory");
            Directory.CreateDirectory(realDir);

            var symlinkDir = Path.Combine(_tempRoot, "symlink_directory");
            
            try
            {
                Directory.CreateSymbolicLink(symlinkDir, realDir);
            }
            catch (Exception ex) when (ex is UnauthorizedAccessException || ex is IOException)
            {
                // Skip test if we don't have permission to create symlinks
                // (requires Developer Mode or admin on Windows)
                // This is expected behavior - the test validates the logic works when symlinks exist
                return;
            }

            // Act
            var resolved = _service.ResolvePath(symlinkDir);

            // Assert
            Assert.NotNull(resolved);
            Assert.True(Directory.Exists(resolved), "Resolved path should exist");
            
            // The resolved path should be the actual target (normalized)
            var normalizedReal = _service.NormalizePath(realDir);
            Assert.Equal(normalizedReal, resolved, StringComparer.OrdinalIgnoreCase);
        }

        [Fact]
        [Trait("Feature", "symlink-hardlink-path-handling")]
        [Trait("Property", "1: Symlink Resolution Round-Trip")]
        public void Property1_RegularPath_ResolvesToItself()
        {
            // Arrange - Create a regular directory (no symlink)
            var regularDir = Path.Combine(_tempRoot, "regular_directory");
            Directory.CreateDirectory(regularDir);

            // Act
            var resolved = _service.ResolvePath(regularDir);

            // Assert
            Assert.NotNull(resolved);
            Assert.True(Directory.Exists(resolved));
            
            var normalized = _service.NormalizePath(regularDir);
            Assert.Equal(normalized, resolved, StringComparer.OrdinalIgnoreCase);
        }

        #endregion


        #region Property 6: Normalization Idempotence

        /// <summary>
        /// Property 6: Normalization Idempotence
        /// For any valid path string, normalizing it twice should produce the same result as normalizing it once.
        /// Validates: Requirements 1.7, 6.1, 6.2, 6.5
        /// </summary>
        [Property(MaxTest = 100)]
        [Trait("Feature", "symlink-hardlink-path-handling")]
        [Trait("Property", "6: Normalization Idempotence")]
        public Property Property6_NormalizationIsIdempotent()
        {
            return Prop.ForAll(
                Arb.From<NonEmptyString>(),
                pathSegment =>
                {
                    // Create a valid-ish path from the generated string
                    var testPath = Path.Combine(_tempRoot, SanitizePathSegment(pathSegment.Get));
                    
                    var normalizedOnce = _service.NormalizePath(testPath);
                    if (normalizedOnce == null) return true; // Invalid paths return null, which is fine
                    
                    var normalizedTwice = _service.NormalizePath(normalizedOnce);
                    
                    return normalizedOnce.Equals(normalizedTwice, StringComparison.OrdinalIgnoreCase);
                });
        }

        [Fact]
        [Trait("Feature", "symlink-hardlink-path-handling")]
        [Trait("Property", "6: Normalization Idempotence")]
        public void Property6_MixedSeparators_NormalizeToSameForm()
        {
            // Arrange
            var pathWithForwardSlash = Path.Combine(_tempRoot, "test/subdir/file.txt");
            var pathWithBackslash = Path.Combine(_tempRoot, "test\\subdir\\file.txt");

            // Act
            var normalized1 = _service.NormalizePath(pathWithForwardSlash);
            var normalized2 = _service.NormalizePath(pathWithBackslash);

            // Assert
            Assert.Equal(normalized1, normalized2, StringComparer.OrdinalIgnoreCase);
        }

        [Fact]
        [Trait("Feature", "symlink-hardlink-path-handling")]
        [Trait("Property", "6: Normalization Idempotence")]
        public void Property6_RelativeSegments_AreResolved()
        {
            // Arrange
            var pathWithRelative = Path.Combine(_tempRoot, "dir1", "..", "dir2", ".", "file.txt");
            var expectedPath = Path.Combine(_tempRoot, "dir2", "file.txt");

            // Act
            var normalized = _service.NormalizePath(pathWithRelative);
            var normalizedExpected = _service.NormalizePath(expectedPath);

            // Assert
            Assert.Equal(normalizedExpected, normalized, StringComparer.OrdinalIgnoreCase);
        }

        [Fact]
        [Trait("Feature", "symlink-hardlink-path-handling")]
        [Trait("Property", "6: Normalization Idempotence")]
        public void Property6_TrailingSlash_IsRemoved()
        {
            // Arrange
            var pathWithTrailingSlash = _tempRoot + "\\";
            var pathWithoutTrailingSlash = _tempRoot;

            // Act
            var normalized1 = _service.NormalizePath(pathWithTrailingSlash);
            var normalized2 = _service.NormalizePath(pathWithoutTrailingSlash);

            // Assert - Both should normalize to the same path without trailing slash
            Assert.Equal(normalized1, normalized2, StringComparer.OrdinalIgnoreCase);
            Assert.False(normalized1.EndsWith("\\") && normalized1.Length > 3);
        }

        private static string SanitizePathSegment(string input)
        {
            // Remove invalid path characters
            var invalid = Path.GetInvalidFileNameChars();
            foreach (var c in invalid)
            {
                input = input.Replace(c.ToString(), "");
            }
            // Ensure non-empty
            return string.IsNullOrWhiteSpace(input) ? "test" : input.Substring(0, Math.Min(input.Length, 50));
        }

        #endregion


        #region Additional Unit Tests

        [Fact]
        [Trait("Feature", "symlink-hardlink-path-handling")]
        public void ResolvePath_NullPath_ReturnsNull()
        {
            var result = _service.ResolvePath(null);
            Assert.Null(result);
        }

        [Fact]
        [Trait("Feature", "symlink-hardlink-path-handling")]
        public void ResolvePath_EmptyPath_ReturnsNull()
        {
            var result = _service.ResolvePath("");
            Assert.Null(result);
        }

        [Fact]
        [Trait("Feature", "symlink-hardlink-path-handling")]
        public void IsReparsePoint_RegularDirectory_ReturnsFalse()
        {
            // Arrange
            var regularDir = Path.Combine(_tempRoot, "regular");
            Directory.CreateDirectory(regularDir);

            // Act & Assert
            Assert.False(_service.IsReparsePoint(regularDir));
        }

        [Fact]
        [Trait("Feature", "symlink-hardlink-path-handling")]
        public void IsReparsePoint_NonExistentPath_ReturnsFalse()
        {
            var nonExistent = Path.Combine(_tempRoot, "does_not_exist");
            Assert.False(_service.IsReparsePoint(nonExistent));
        }

        [Fact]
        [Trait("Feature", "symlink-hardlink-path-handling")]
        public void ExistsResolved_ExistingDirectory_ReturnsTrue()
        {
            // Arrange
            var dir = Path.Combine(_tempRoot, "exists");
            Directory.CreateDirectory(dir);

            // Act & Assert
            Assert.True(_service.ExistsResolved(dir, isDirectory: true));
        }

        [Fact]
        [Trait("Feature", "symlink-hardlink-path-handling")]
        public void ExistsResolved_NonExistentDirectory_ReturnsFalse()
        {
            var nonExistent = Path.Combine(_tempRoot, "does_not_exist");
            Assert.False(_service.ExistsResolved(nonExistent, isDirectory: true));
        }

        [Fact]
        [Trait("Feature", "symlink-hardlink-path-handling")]
        public void ExistsResolved_ExistingFile_ReturnsTrue()
        {
            // Arrange
            var file = Path.Combine(_tempRoot, "test.txt");
            File.WriteAllText(file, "test");

            // Act & Assert
            Assert.True(_service.ExistsResolved(file, isDirectory: false));
        }

        [Fact]
        [Trait("Feature", "symlink-hardlink-path-handling")]
        public void IsWritable_WritableDirectory_ReturnsTrue()
        {
            // Arrange
            var dir = Path.Combine(_tempRoot, "writable");
            Directory.CreateDirectory(dir);

            // Act & Assert
            Assert.True(_service.IsWritable(dir));
        }

        [Fact]
        [Trait("Feature", "symlink-hardlink-path-handling")]
        public void IsWritable_NonExistentPath_ReturnsFalse()
        {
            var nonExistent = Path.Combine(_tempRoot, "does_not_exist", "subdir");
            Assert.False(_service.IsWritable(nonExistent));
        }

        [Fact]
        [Trait("Feature", "symlink-hardlink-path-handling")]
        public void GetLinkTarget_RegularDirectory_ReturnsNull()
        {
            // Arrange
            var dir = Path.Combine(_tempRoot, "regular");
            Directory.CreateDirectory(dir);

            // Act & Assert
            Assert.Null(_service.GetLinkTarget(dir));
        }

        [Fact]
        [Trait("Feature", "symlink-hardlink-path-handling")]
        public void ClearCache_ClearsInternalCache()
        {
            // Arrange
            var dir = Path.Combine(_tempRoot, "cached");
            Directory.CreateDirectory(dir);
            
            // First resolution should cache
            var resolved1 = _service.ResolvePath(dir);
            
            // Clear cache
            _service.ClearCache();
            
            // Second resolution should work the same
            var resolved2 = _service.ResolvePath(dir);

            // Assert
            Assert.Equal(resolved1, resolved2);
        }

        #endregion
    }
}
