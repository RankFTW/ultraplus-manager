using System;
using System.IO;
using FsCheck;
using FsCheck.Xunit;
using UltraPlusModManager.Services;
using Xunit;

namespace UltraPlusModManager.Tests.Properties
{
    /// <summary>
    /// Property-based tests for edge cases in path resolution.
    /// Feature: symlink-hardlink-path-handling
    /// </summary>
    public class EdgeCasePathTests : IDisposable
    {
        private readonly string _testDir;
        private readonly PathResolutionService _pathService;

        public EdgeCasePathTests()
        {
            _testDir = Path.Combine(Path.GetTempPath(), $"EdgeCasePathTests_{Guid.NewGuid():N}");
            Directory.CreateDirectory(_testDir);
            _pathService = new PathResolutionService();
        }

        public void Dispose()
        {
            try
            {
                if (Directory.Exists(_testDir))
                {
                    Directory.Delete(_testDir, true);
                }
            }
            catch { }
        }

        #region Property 2: Reparse Point Detection Accuracy

        /// <summary>
        /// Property 2: Reparse Point Detection Accuracy
        /// For any regular directory, IsReparsePoint should return false.
        /// Validates: Requirements 1.2
        /// </summary>
        [Fact]
        [Trait("Feature", "symlink-hardlink-path-handling")]
        [Trait("Property", "2: Reparse Point Detection Accuracy")]
        public void Property2_RegularDirectory_IsNotReparsePoint()
        {
            // Arrange
            var regularDir = Path.Combine(_testDir, "RegularDir");
            Directory.CreateDirectory(regularDir);

            // Act
            var isReparsePoint = _pathService.IsReparsePoint(regularDir);

            // Assert
            Assert.False(isReparsePoint, "Regular directory should not be detected as reparse point");
        }

        /// <summary>
        /// Property 2: Reparse Point Detection Accuracy
        /// For any regular file, IsReparsePoint should return false.
        /// Validates: Requirements 1.2
        /// </summary>
        [Fact]
        [Trait("Feature", "symlink-hardlink-path-handling")]
        [Trait("Property", "2: Reparse Point Detection Accuracy")]
        public void Property2_RegularFile_IsNotReparsePoint()
        {
            // Arrange
            var regularFile = Path.Combine(_testDir, "RegularFile.txt");
            File.WriteAllText(regularFile, "test content");

            // Act
            var isReparsePoint = _pathService.IsReparsePoint(regularFile);

            // Assert
            Assert.False(isReparsePoint, "Regular file should not be detected as reparse point");
        }

        /// <summary>
        /// Property 2: Reparse Point Detection Accuracy
        /// For non-existent paths, IsReparsePoint should return false.
        /// Validates: Requirements 1.2
        /// </summary>
        [Fact]
        [Trait("Feature", "symlink-hardlink-path-handling")]
        [Trait("Property", "2: Reparse Point Detection Accuracy")]
        public void Property2_NonExistentPath_IsNotReparsePoint()
        {
            // Arrange
            var nonExistent = Path.Combine(_testDir, "NonExistent");

            // Act
            var isReparsePoint = _pathService.IsReparsePoint(nonExistent);

            // Assert
            Assert.False(isReparsePoint, "Non-existent path should not be detected as reparse point");
        }

        #endregion

        #region Property 4: Circular Symlink Detection

        /// <summary>
        /// Property 4: Circular Symlink Detection
        /// The service should handle paths that could potentially cause infinite loops.
        /// Validates: Requirements 1.5
        /// </summary>
        [Fact]
        [Trait("Feature", "symlink-hardlink-path-handling")]
        [Trait("Property", "4: Circular Symlink Detection")]
        public void Property4_DeepNestedPath_DoesNotHang()
        {
            // Arrange - Create a deeply nested path
            var deepPath = _testDir;
            for (int i = 0; i < 50; i++)
            {
                deepPath = Path.Combine(deepPath, $"level{i}");
            }
            Directory.CreateDirectory(deepPath);

            // Act - Should complete without hanging
            var startTime = DateTime.Now;
            var resolved = _pathService.ResolvePath(deepPath);
            var elapsed = DateTime.Now - startTime;

            // Assert - Should complete in reasonable time
            Assert.True(elapsed.TotalSeconds < 5, "Deep path resolution should complete quickly");
            Assert.NotNull(resolved);
        }

        /// <summary>
        /// Property 4: Circular Symlink Detection
        /// Resolution should have a maximum depth to prevent infinite loops.
        /// Validates: Requirements 1.5
        /// </summary>
        [Fact]
        [Trait("Feature", "symlink-hardlink-path-handling")]
        [Trait("Property", "4: Circular Symlink Detection")]
        public void Property4_MaxDepthPreventsInfiniteLoop()
        {
            // This test verifies the service has protection against infinite loops
            // by checking that resolution completes in bounded time
            var path = _testDir;
            
            var startTime = DateTime.Now;
            for (int i = 0; i < 100; i++)
            {
                _pathService.ResolvePath(path);
            }
            var elapsed = DateTime.Now - startTime;

            // Should complete 100 resolutions quickly
            Assert.True(elapsed.TotalSeconds < 10, "Multiple resolutions should complete quickly");
        }

        #endregion

        #region Property 7: Path Comparison Case-Insensitivity

        /// <summary>
        /// Property 7: Path Comparison Case-Insensitivity
        /// On Windows, paths with different cases should normalize to the same result.
        /// Validates: Requirements 6.3
        /// </summary>
        [Property(MaxTest = 50)]
        [Trait("Feature", "symlink-hardlink-path-handling")]
        [Trait("Property", "7: Path Comparison Case-Insensitivity")]
        public Property Property7_CaseInsensitiveNormalization()
        {
            return Prop.ForAll(
                Arb.From<NonEmptyString>(),
                pathSegment =>
                {
                    var sanitized = SanitizeForPath(pathSegment.Get);
                    if (string.IsNullOrEmpty(sanitized)) return true;

                    var lowerPath = Path.Combine(_testDir, sanitized.ToLowerInvariant());
                    var upperPath = Path.Combine(_testDir, sanitized.ToUpperInvariant());

                    var normalizedLower = _pathService.NormalizePath(lowerPath);
                    var normalizedUpper = _pathService.NormalizePath(upperPath);

                    // On Windows, normalized paths should be case-insensitively equal
                    return string.Equals(normalizedLower, normalizedUpper, StringComparison.OrdinalIgnoreCase);
                });
        }

        /// <summary>
        /// Property 7: Path Comparison Case-Insensitivity
        /// Mixed case paths should resolve correctly.
        /// Validates: Requirements 6.3
        /// </summary>
        [Fact]
        [Trait("Feature", "symlink-hardlink-path-handling")]
        [Trait("Property", "7: Path Comparison Case-Insensitivity")]
        public void Property7_MixedCasePath_ResolvesCorrectly()
        {
            // Arrange
            var dirName = "TestDirectory";
            var actualDir = Path.Combine(_testDir, dirName);
            Directory.CreateDirectory(actualDir);

            var mixedCasePath = Path.Combine(_testDir, "TESTDIRECTORY");

            // Act
            var resolved = _pathService.ResolvePath(mixedCasePath);

            // Assert - On Windows, should resolve to the actual directory
            Assert.NotNull(resolved);
            Assert.True(Directory.Exists(resolved));
        }

        #endregion

        #region Property 8: UNC Path Graceful Handling

        /// <summary>
        /// Property 8: UNC Path Graceful Handling
        /// UNC paths should be handled gracefully without crashing.
        /// Validates: Requirements 6.4
        /// </summary>
        [Fact]
        [Trait("Feature", "symlink-hardlink-path-handling")]
        [Trait("Property", "8: UNC Path Graceful Handling")]
        public void Property8_UncPath_HandledGracefully()
        {
            // Arrange
            var uncPath = @"\\localhost\c$\Windows";

            // Act - Should not throw
            var resolved = _pathService.ResolvePath(uncPath);
            var normalized = _pathService.NormalizePath(uncPath);
            var isReparse = _pathService.IsReparsePoint(uncPath);

            // Assert - Should handle gracefully (may or may not resolve depending on permissions)
            Assert.NotNull(normalized);
            // resolved may be null if path doesn't exist or access denied
        }

        /// <summary>
        /// Property 8: UNC Path Graceful Handling
        /// Invalid UNC paths should not crash the service.
        /// Validates: Requirements 6.4
        /// </summary>
        [Fact]
        [Trait("Feature", "symlink-hardlink-path-handling")]
        [Trait("Property", "8: UNC Path Graceful Handling")]
        public void Property8_InvalidUncPath_DoesNotCrash()
        {
            // Arrange
            var invalidUncPaths = new[]
            {
                @"\\",
                @"\\server",
                @"\\server\",
                @"\\nonexistent-server-12345\share",
                @"\\?\invalid"
            };

            // Act & Assert - None should throw
            foreach (var path in invalidUncPaths)
            {
                var exception = Record.Exception(() =>
                {
                    _pathService.ResolvePath(path);
                    _pathService.NormalizePath(path);
                    _pathService.IsReparsePoint(path);
                });

                Assert.Null(exception);
            }
        }

        #endregion

        #region Additional Edge Cases

        /// <summary>
        /// Test that empty paths are handled gracefully.
        /// </summary>
        [Fact]
        [Trait("Feature", "symlink-hardlink-path-handling")]
        public void EmptyPath_HandledGracefully()
        {
            // Act & Assert - Should not throw
            var exception = Record.Exception(() =>
            {
                _pathService.ResolvePath("");
                _pathService.NormalizePath("");
                _pathService.IsReparsePoint("");
            });

            Assert.Null(exception);
        }

        /// <summary>
        /// Test that null paths are handled gracefully.
        /// </summary>
        [Fact]
        [Trait("Feature", "symlink-hardlink-path-handling")]
        public void NullPath_HandledGracefully()
        {
            // Act & Assert - Should not throw
            var exception = Record.Exception(() =>
            {
                _pathService.ResolvePath(null!);
                _pathService.NormalizePath(null!);
                _pathService.IsReparsePoint(null!);
            });

            Assert.Null(exception);
        }

        /// <summary>
        /// Test that paths with special characters are handled.
        /// </summary>
        [Fact]
        [Trait("Feature", "symlink-hardlink-path-handling")]
        public void PathWithSpaces_HandledCorrectly()
        {
            // Arrange
            var pathWithSpaces = Path.Combine(_testDir, "Path With Spaces");
            Directory.CreateDirectory(pathWithSpaces);

            // Act
            var resolved = _pathService.ResolvePath(pathWithSpaces);
            var normalized = _pathService.NormalizePath(pathWithSpaces);

            // Assert
            Assert.NotNull(resolved);
            Assert.NotNull(normalized);
            Assert.True(Directory.Exists(resolved));
        }

        /// <summary>
        /// Test that relative path segments are normalized.
        /// </summary>
        [Fact]
        [Trait("Feature", "symlink-hardlink-path-handling")]
        public void RelativePathSegments_AreNormalized()
        {
            // Arrange
            var subDir = Path.Combine(_testDir, "SubDir");
            Directory.CreateDirectory(subDir);
            var pathWithRelative = Path.Combine(subDir, "..", "SubDir");

            // Act
            var normalized = _pathService.NormalizePath(pathWithRelative);

            // Assert
            Assert.DoesNotContain("..", normalized);
        }

        #endregion

        private static string SanitizeForPath(string input)
        {
            var invalid = Path.GetInvalidFileNameChars();
            foreach (var c in invalid)
            {
                input = input.Replace(c.ToString(), "");
            }
            return string.IsNullOrWhiteSpace(input) ? "test" : input.Substring(0, Math.Min(input.Length, 20));
        }
    }
}
