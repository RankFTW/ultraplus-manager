using System;
using System.IO;
using FsCheck;
using FsCheck.Xunit;
using UltraPlusModManager.Services;
using Xunit;

namespace UltraPlusModManager.Tests.Properties
{
    /// <summary>
    /// Property-based tests for ExistsResolved correctness.
    /// Feature: symlink-hardlink-path-handling
    /// Property 5: ExistsResolved Correctness
    /// Validates: Requirements 1.6, 2.5
    /// </summary>
    public class ExistsResolvedTests : IDisposable
    {
        private readonly string _tempRoot;
        private readonly PathResolutionService _pathService;

        public ExistsResolvedTests()
        {
            _tempRoot = Path.Combine(Path.GetTempPath(), $"exists_resolved_test_{Guid.NewGuid():N}");
            Directory.CreateDirectory(_tempRoot);
            _pathService = new PathResolutionService();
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

        #region Property 5: ExistsResolved Correctness

        /// <summary>
        /// Property 5: ExistsResolved Correctness
        /// ExistsResolved(path, isDirectory=true) returns true if and only if the resolved path 
        /// exists as a directory on the file system.
        /// Validates: Requirements 1.6, 2.5
        /// </summary>
        [Fact]
        [Trait("Feature", "symlink-hardlink-path-handling")]
        [Trait("Property", "5: ExistsResolved Correctness")]
        public void Property5_ExistsResolved_TrueForExistingDirectory()
        {
            // Arrange
            var existingDir = Path.Combine(_tempRoot, "existing_dir");
            Directory.CreateDirectory(existingDir);

            // Act
            var exists = _pathService.ExistsResolved(existingDir, isDirectory: true);

            // Assert
            Assert.True(exists);
        }

        [Fact]
        [Trait("Feature", "symlink-hardlink-path-handling")]
        [Trait("Property", "5: ExistsResolved Correctness")]
        public void Property5_ExistsResolved_FalseForNonExistentDirectory()
        {
            // Arrange
            var nonExistentDir = Path.Combine(_tempRoot, "non_existent_dir");

            // Act
            var exists = _pathService.ExistsResolved(nonExistentDir, isDirectory: true);

            // Assert
            Assert.False(exists);
        }

        [Fact]
        [Trait("Feature", "symlink-hardlink-path-handling")]
        [Trait("Property", "5: ExistsResolved Correctness")]
        public void Property5_ExistsResolved_TrueForExistingFile()
        {
            // Arrange
            var existingFile = Path.Combine(_tempRoot, "existing_file.txt");
            File.WriteAllText(existingFile, "test content");

            // Act
            var exists = _pathService.ExistsResolved(existingFile, isDirectory: false);

            // Assert
            Assert.True(exists);
        }

        [Fact]
        [Trait("Feature", "symlink-hardlink-path-handling")]
        [Trait("Property", "5: ExistsResolved Correctness")]
        public void Property5_ExistsResolved_FalseForNonExistentFile()
        {
            // Arrange
            var nonExistentFile = Path.Combine(_tempRoot, "non_existent_file.txt");

            // Act
            var exists = _pathService.ExistsResolved(nonExistentFile, isDirectory: false);

            // Assert
            Assert.False(exists);
        }

        [Fact]
        [Trait("Feature", "symlink-hardlink-path-handling")]
        [Trait("Property", "5: ExistsResolved Correctness")]
        public void Property5_ExistsResolved_TrueForValidSymlinkToDirectory()
        {
            // Arrange
            var realDir = Path.Combine(_tempRoot, "real_dir_for_symlink");
            Directory.CreateDirectory(realDir);
            var symlinkDir = Path.Combine(_tempRoot, "symlink_to_dir");

            try
            {
                Directory.CreateSymbolicLink(symlinkDir, realDir);
            }
            catch (Exception ex) when (ex is UnauthorizedAccessException || ex is IOException)
            {
                // Skip if no permission to create symlinks
                return;
            }

            // Act
            var exists = _pathService.ExistsResolved(symlinkDir, isDirectory: true);

            // Assert
            Assert.True(exists);
        }

        [Fact]
        [Trait("Feature", "symlink-hardlink-path-handling")]
        [Trait("Property", "5: ExistsResolved Correctness")]
        public void Property5_ExistsResolved_FalseForBrokenSymlink()
        {
            // Arrange
            var nonExistentTarget = Path.Combine(_tempRoot, "non_existent_target");
            var brokenSymlink = Path.Combine(_tempRoot, "broken_symlink_exists");

            try
            {
                Directory.CreateSymbolicLink(brokenSymlink, nonExistentTarget);
            }
            catch (Exception ex) when (ex is UnauthorizedAccessException || ex is IOException)
            {
                return;
            }

            // Act
            var exists = _pathService.ExistsResolved(brokenSymlink, isDirectory: true);

            // Assert
            Assert.False(exists);
        }

        [Fact]
        [Trait("Feature", "symlink-hardlink-path-handling")]
        [Trait("Property", "5: ExistsResolved Correctness")]
        public void Property5_ExistsResolved_DirectoryFalseForFile()
        {
            // Arrange - Create a file, not a directory
            var file = Path.Combine(_tempRoot, "is_a_file.txt");
            File.WriteAllText(file, "content");

            // Act - Check if it exists as a directory
            var existsAsDir = _pathService.ExistsResolved(file, isDirectory: true);

            // Assert - Should be false because it's a file, not a directory
            Assert.False(existsAsDir);
        }

        [Fact]
        [Trait("Feature", "symlink-hardlink-path-handling")]
        [Trait("Property", "5: ExistsResolved Correctness")]
        public void Property5_ExistsResolved_FileFalseForDirectory()
        {
            // Arrange - Create a directory, not a file
            var dir = Path.Combine(_tempRoot, "is_a_directory");
            Directory.CreateDirectory(dir);

            // Act - Check if it exists as a file
            var existsAsFile = _pathService.ExistsResolved(dir, isDirectory: false);

            // Assert - Should be false because it's a directory, not a file
            Assert.False(existsAsFile);
        }

        #endregion

        #region Property-Based Tests

        /// <summary>
        /// Property: ExistsResolved is consistent with Directory.Exists for regular directories.
        /// </summary>
        [Property(MaxTest = 100)]
        [Trait("Feature", "symlink-hardlink-path-handling")]
        [Trait("Property", "5: ExistsResolved Correctness")]
        public Property Property5_ExistsResolvedConsistentWithDirectoryExists()
        {
            return Prop.ForAll(
                Arb.From<NonEmptyString>(),
                pathSegment =>
                {
                    var testPath = Path.Combine(_tempRoot, SanitizePathSegment(pathSegment.Get));
                    
                    // For non-symlink paths, ExistsResolved should match Directory.Exists
                    var existsResolved = _pathService.ExistsResolved(testPath, isDirectory: true);
                    var directoryExists = Directory.Exists(testPath);
                    
                    return existsResolved == directoryExists;
                });
        }

        /// <summary>
        /// Property: ExistsResolved is consistent with File.Exists for regular files.
        /// </summary>
        [Property(MaxTest = 100)]
        [Trait("Feature", "symlink-hardlink-path-handling")]
        [Trait("Property", "5: ExistsResolved Correctness")]
        public Property Property5_ExistsResolvedConsistentWithFileExists()
        {
            return Prop.ForAll(
                Arb.From<NonEmptyString>(),
                pathSegment =>
                {
                    var testPath = Path.Combine(_tempRoot, SanitizePathSegment(pathSegment.Get) + ".txt");
                    
                    // For non-symlink paths, ExistsResolved should match File.Exists
                    var existsResolved = _pathService.ExistsResolved(testPath, isDirectory: false);
                    var fileExists = File.Exists(testPath);
                    
                    return existsResolved == fileExists;
                });
        }

        /// <summary>
        /// Property: Creating a directory makes ExistsResolved return true.
        /// </summary>
        [Property(MaxTest = 50)]
        [Trait("Feature", "symlink-hardlink-path-handling")]
        [Trait("Property", "5: ExistsResolved Correctness")]
        public Property Property5_CreatingDirectoryMakesExistsResolvedTrue()
        {
            return Prop.ForAll(
                Arb.From<NonEmptyString>(),
                pathSegment =>
                {
                    var testPath = Path.Combine(_tempRoot, "created_" + SanitizePathSegment(pathSegment.Get));
                    
                    // Before creation
                    var existsBefore = _pathService.ExistsResolved(testPath, isDirectory: true);
                    
                    // Create directory
                    try
                    {
                        Directory.CreateDirectory(testPath);
                    }
                    catch
                    {
                        return true; // Skip if creation fails
                    }
                    
                    // Clear cache to ensure fresh check
                    _pathService.ClearCache();
                    
                    // After creation
                    var existsAfter = _pathService.ExistsResolved(testPath, isDirectory: true);
                    
                    // Clean up
                    try { Directory.Delete(testPath); } catch { }
                    
                    return !existsBefore && existsAfter;
                });
        }

        private static string SanitizePathSegment(string input)
        {
            var invalid = Path.GetInvalidFileNameChars();
            foreach (var c in invalid)
            {
                input = input.Replace(c.ToString(), "");
            }
            return string.IsNullOrWhiteSpace(input) ? "test" : input.Substring(0, Math.Min(input.Length, 30));
        }

        #endregion
    }
}
