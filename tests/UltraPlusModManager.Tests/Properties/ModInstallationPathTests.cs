using System;
using System.IO;
using UltraPlusModManager.Models;
using UltraPlusModManager.Services;
using Xunit;

namespace UltraPlusModManager.Tests.Properties
{
    /// <summary>
    /// Unit tests for mod installation with symlinked directories.
    /// Feature: symlink-hardlink-path-handling
    /// Validates: Requirements 3.1, 3.2, 3.5
    /// </summary>
    public class ModInstallationPathTests : IDisposable
    {
        private readonly string _tempRoot;
        private readonly PathResolutionService _pathService;

        public ModInstallationPathTests()
        {
            _tempRoot = Path.Combine(Path.GetTempPath(), $"mod_install_test_{Guid.NewGuid():N}");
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

        #region Path Resolution for Installation

        [Fact]
        [Trait("Feature", "symlink-hardlink-path-handling")]
        public void PathService_ResolvesSymlinkedGameDirectory()
        {
            // Arrange
            var realGameDir = Path.Combine(_tempRoot, "RealGameDir");
            Directory.CreateDirectory(realGameDir);
            var symlinkGameDir = Path.Combine(_tempRoot, "SymlinkGameDir");

            try
            {
                Directory.CreateSymbolicLink(symlinkGameDir, realGameDir);
            }
            catch (Exception ex) when (ex is UnauthorizedAccessException || ex is IOException)
            {
                // Skip if no permission to create symlinks
                return;
            }

            // Act
            var resolved = _pathService.ResolvePath(symlinkGameDir);

            // Assert
            Assert.NotNull(resolved);
            Assert.True(Directory.Exists(resolved));
            Assert.Equal(_pathService.NormalizePath(realGameDir), resolved, StringComparer.OrdinalIgnoreCase);
        }

        [Fact]
        [Trait("Feature", "symlink-hardlink-path-handling")]
        public void PathService_IsWritable_ReturnsTrueForWritableSymlink()
        {
            // Arrange
            var realDir = Path.Combine(_tempRoot, "WritableReal");
            Directory.CreateDirectory(realDir);
            var symlinkDir = Path.Combine(_tempRoot, "WritableSymlink");

            try
            {
                Directory.CreateSymbolicLink(symlinkDir, realDir);
            }
            catch (Exception ex) when (ex is UnauthorizedAccessException || ex is IOException)
            {
                return;
            }

            // Act
            var isWritable = _pathService.IsWritable(symlinkDir);

            // Assert
            Assert.True(isWritable);
        }

        [Fact]
        [Trait("Feature", "symlink-hardlink-path-handling")]
        public void PathService_IsWritable_ReturnsFalseForBrokenSymlink()
        {
            // Arrange
            var nonExistentTarget = Path.Combine(_tempRoot, "NonExistentTarget");
            var brokenSymlink = Path.Combine(_tempRoot, "BrokenSymlink");

            try
            {
                Directory.CreateSymbolicLink(brokenSymlink, nonExistentTarget);
            }
            catch (Exception ex) when (ex is UnauthorizedAccessException || ex is IOException)
            {
                return;
            }

            // Act
            var isWritable = _pathService.IsWritable(brokenSymlink);

            // Assert
            Assert.False(isWritable);
        }

        #endregion

        #region Error Handling for Broken Symlinks

        [Fact]
        [Trait("Feature", "symlink-hardlink-path-handling")]
        public void PathService_ResolvePath_ReturnsNullForBrokenSymlink()
        {
            // Arrange
            var nonExistentTarget = Path.Combine(_tempRoot, "NonExistent");
            var brokenSymlink = Path.Combine(_tempRoot, "BrokenLink");

            try
            {
                Directory.CreateSymbolicLink(brokenSymlink, nonExistentTarget);
            }
            catch (Exception ex) when (ex is UnauthorizedAccessException || ex is IOException)
            {
                return;
            }

            // Act
            var resolved = _pathService.ResolvePath(brokenSymlink);

            // Assert
            Assert.Null(resolved);
        }

        [Fact]
        [Trait("Feature", "symlink-hardlink-path-handling")]
        public void PathService_ExistsResolved_ReturnsFalseForBrokenSymlink()
        {
            // Arrange
            var nonExistentTarget = Path.Combine(_tempRoot, "NonExistentDir");
            var brokenSymlink = Path.Combine(_tempRoot, "BrokenDirLink");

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

        #endregion

        #region PathErrorMessages Tests

        [Fact]
        [Trait("Feature", "symlink-hardlink-path-handling")]
        public void PathErrorMessages_GetMessage_ReturnsMeaningfulMessages()
        {
            // Test each error type
            var brokenSymlinkMsg = PathErrorMessages.GetMessage(
                PathResolutionError.BrokenSymlink, 
                @"C:\Games\TestGame");
            Assert.Contains("broken symbolic link", brokenSymlinkMsg, StringComparison.OrdinalIgnoreCase);
            Assert.Contains(@"C:\Games\TestGame", brokenSymlinkMsg);

            var circularMsg = PathErrorMessages.GetMessage(
                PathResolutionError.CircularReference,
                @"C:\Games\Loop");
            Assert.Contains("circular", circularMsg, StringComparison.OrdinalIgnoreCase);

            var accessDeniedMsg = PathErrorMessages.GetMessage(
                PathResolutionError.AccessDenied,
                @"C:\Protected");
            Assert.Contains("denied", accessDeniedMsg, StringComparison.OrdinalIgnoreCase);
        }

        [Fact]
        [Trait("Feature", "symlink-hardlink-path-handling")]
        public void PathErrorMessages_GetWritePermissionMessage_IncludesPath()
        {
            // Act
            var message = PathErrorMessages.GetWritePermissionMessage(@"D:\Games\TestGame");

            // Assert
            Assert.Contains(@"D:\Games\TestGame", message);
            Assert.Contains("write", message, StringComparison.OrdinalIgnoreCase);
        }

        [Fact]
        [Trait("Feature", "symlink-hardlink-path-handling")]
        public void PathErrorMessages_GetMultipleIssuesSummary_HandlesVariousCounts()
        {
            Assert.Equal(string.Empty, PathErrorMessages.GetMultipleIssuesSummary(0));
            Assert.Contains("1 game", PathErrorMessages.GetMultipleIssuesSummary(1));
            Assert.Contains("5 games", PathErrorMessages.GetMultipleIssuesSummary(5));
        }

        #endregion

        #region Nested Symlink Tests

        [Fact]
        [Trait("Feature", "symlink-hardlink-path-handling")]
        public void PathService_ResolvesNestedSymlinks()
        {
            // Arrange - Create a chain: symlink1 -> symlink2 -> realDir
            var realDir = Path.Combine(_tempRoot, "RealNested");
            Directory.CreateDirectory(realDir);
            var symlink2 = Path.Combine(_tempRoot, "Symlink2");
            var symlink1 = Path.Combine(_tempRoot, "Symlink1");

            try
            {
                Directory.CreateSymbolicLink(symlink2, realDir);
                Directory.CreateSymbolicLink(symlink1, symlink2);
            }
            catch (Exception ex) when (ex is UnauthorizedAccessException || ex is IOException)
            {
                return;
            }

            // Act
            var resolved = _pathService.ResolvePath(symlink1);

            // Assert
            Assert.NotNull(resolved);
            Assert.Equal(_pathService.NormalizePath(realDir), resolved, StringComparer.OrdinalIgnoreCase);
        }

        #endregion

        #region File Symlink Tests

        [Fact]
        [Trait("Feature", "symlink-hardlink-path-handling")]
        public void PathService_ResolvesFileSymlink()
        {
            // Arrange
            var realFile = Path.Combine(_tempRoot, "RealFile.txt");
            File.WriteAllText(realFile, "test content");
            var symlinkFile = Path.Combine(_tempRoot, "SymlinkFile.txt");

            try
            {
                File.CreateSymbolicLink(symlinkFile, realFile);
            }
            catch (Exception ex) when (ex is UnauthorizedAccessException || ex is IOException)
            {
                return;
            }

            // Act
            var resolved = _pathService.ResolvePath(symlinkFile);

            // Assert
            Assert.NotNull(resolved);
            Assert.True(File.Exists(resolved));
        }

        #endregion
    }
}
