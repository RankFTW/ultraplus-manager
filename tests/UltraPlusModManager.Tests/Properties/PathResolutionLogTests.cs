using System;
using System.Linq;
using FsCheck;
using FsCheck.Xunit;
using UltraPlusModManager.Models;
using Xunit;

namespace UltraPlusModManager.Tests.Properties
{
    /// <summary>
    /// Property-based tests for PathResolutionLog.
    /// Feature: symlink-hardlink-path-handling
    /// </summary>
    public class PathResolutionLogTests
    {
        #region Property 9: Path Resolution Logging Completeness

        /// <summary>
        /// Property 9: Path Resolution Logging Completeness
        /// For any path resolution failure, the PathResolutionLog should contain an entry 
        /// with the original path and a non-empty error description.
        /// Validates: Requirements 5.4
        /// </summary>
        [Property(MaxTest = 100)]
        [Trait("Feature", "symlink-hardlink-path-handling")]
        [Trait("Property", "9: Path Resolution Logging Completeness")]
        public Property Property9_LoggedIssues_HaveRequiredFields()
        {
            return Prop.ForAll(
                Arb.From<NonEmptyString>(),
                Arb.From<NonEmptyString>(),
                (pathSegment, description) =>
                {
                    var log = new PathResolutionLog();
                    var originalPath = $"C:\\test\\{SanitizeForPath(pathSegment.Get)}";
                    var desc = description.Get;
                    var errorType = PathResolutionError.BrokenSymlink;

                    // Act
                    log.AddIssue(originalPath, errorType, desc);

                    // Assert
                    var issue = log.Issues.FirstOrDefault();
                    return issue != null &&
                           !string.IsNullOrEmpty(issue.OriginalPath) &&
                           !string.IsNullOrEmpty(issue.Description) &&
                           issue.ErrorType == errorType;
                });
        }

        [Property(MaxTest = 100)]
        [Trait("Feature", "symlink-hardlink-path-handling")]
        [Trait("Property", "9: Path Resolution Logging Completeness")]
        public Property Property9_AllAddedIssues_AreRetained()
        {
            return Prop.ForAll(
                Gen.Choose(1, 20).ToArbitrary(),
                count =>
                {
                    var log = new PathResolutionLog();

                    // Add multiple issues
                    for (int i = 0; i < count; i++)
                    {
                        log.AddIssue($"C:\\path{i}", PathResolutionError.PathNotFound, $"Description {i}");
                    }

                    // All issues should be retained
                    return log.Count == count && log.Issues.Count == count;
                });
        }

        #endregion

        #region Unit Tests for PathResolutionLog

        [Fact]
        [Trait("Feature", "symlink-hardlink-path-handling")]
        public void AddIssue_WithPathIssue_AddsToLog()
        {
            // Arrange
            var log = new PathResolutionLog();
            var issue = new PathIssue
            {
                OriginalPath = "C:\\test\\path",
                ErrorType = PathResolutionError.BrokenSymlink,
                Description = "Target does not exist",
                GameName = "TestGame"
            };

            // Act
            log.AddIssue(issue);

            // Assert
            Assert.True(log.HasIssues);
            Assert.Equal(1, log.Count);
            Assert.Equal(issue, log.Issues[0]);
        }

        [Fact]
        [Trait("Feature", "symlink-hardlink-path-handling")]
        public void AddIssue_WithParameters_CreatesIssue()
        {
            // Arrange
            var log = new PathResolutionLog();

            // Act
            log.AddIssue("C:\\test\\path", PathResolutionError.AccessDenied, "Access denied", "MyGame");

            // Assert
            Assert.True(log.HasIssues);
            var issue = log.Issues[0];
            Assert.Equal("C:\\test\\path", issue.OriginalPath);
            Assert.Equal(PathResolutionError.AccessDenied, issue.ErrorType);
            Assert.Equal("Access denied", issue.Description);
            Assert.Equal("MyGame", issue.GameName);
        }

        [Fact]
        [Trait("Feature", "symlink-hardlink-path-handling")]
        public void HasIssues_WhenEmpty_ReturnsFalse()
        {
            var log = new PathResolutionLog();
            Assert.False(log.HasIssues);
        }

        [Fact]
        [Trait("Feature", "symlink-hardlink-path-handling")]
        public void GetSummary_WhenEmpty_ReturnsNull()
        {
            var log = new PathResolutionLog();
            Assert.Null(log.GetSummary());
        }

        [Fact]
        [Trait("Feature", "symlink-hardlink-path-handling")]
        public void GetSummary_GroupsByErrorType()
        {
            // Arrange
            var log = new PathResolutionLog();
            log.AddIssue("path1", PathResolutionError.BrokenSymlink, "desc1");
            log.AddIssue("path2", PathResolutionError.BrokenSymlink, "desc2");
            log.AddIssue("path3", PathResolutionError.AccessDenied, "desc3");

            // Act
            var summary = log.GetSummary();

            // Assert
            Assert.NotNull(summary);
            Assert.Contains("Broken symlink/junction: 2 path(s)", summary);
            Assert.Contains("Access denied: 1 path(s)", summary);
        }

        [Fact]
        [Trait("Feature", "symlink-hardlink-path-handling")]
        public void GetUserMessage_SingleIssue_ReturnsSimpleMessage()
        {
            // Arrange
            var log = new PathResolutionLog();
            log.AddIssue("C:\\test", PathResolutionError.PathNotFound, "Path not found", "TestGame");

            // Act
            var message = log.GetUserMessage();

            // Assert
            Assert.Contains("TestGame", message);
            Assert.Contains("Path not found", message);
        }

        [Fact]
        [Trait("Feature", "symlink-hardlink-path-handling")]
        public void GetUserMessage_MultipleIssues_ReturnsBulletList()
        {
            // Arrange
            var log = new PathResolutionLog();
            log.AddIssue("path1", PathResolutionError.BrokenSymlink, "desc1", "Game1");
            log.AddIssue("path2", PathResolutionError.BrokenSymlink, "desc2", "Game2");

            // Act
            var message = log.GetUserMessage();

            // Assert
            Assert.Contains("2 game path(s)", message);
            Assert.Contains("• Game1", message);
            Assert.Contains("• Game2", message);
        }

        [Fact]
        [Trait("Feature", "symlink-hardlink-path-handling")]
        public void Clear_RemovesAllIssues()
        {
            // Arrange
            var log = new PathResolutionLog();
            log.AddIssue("path1", PathResolutionError.PathNotFound, "desc1");
            log.AddIssue("path2", PathResolutionError.PathNotFound, "desc2");

            // Act
            log.Clear();

            // Assert
            Assert.False(log.HasIssues);
            Assert.Equal(0, log.Count);
        }

        [Fact]
        [Trait("Feature", "symlink-hardlink-path-handling")]
        public void PathIssue_Timestamp_IsSetAutomatically()
        {
            // Arrange
            var before = DateTime.Now;

            // Act
            var issue = new PathIssue
            {
                OriginalPath = "test",
                ErrorType = PathResolutionError.PathNotFound,
                Description = "test"
            };

            var after = DateTime.Now;

            // Assert
            Assert.True(issue.Timestamp >= before && issue.Timestamp <= after);
        }

        #endregion

        #region Unit Tests for PathResolutionResult

        [Fact]
        [Trait("Feature", "symlink-hardlink-path-handling")]
        public void PathResolutionResult_Ok_CreatesSuccessResult()
        {
            // Act
            var result = PathResolutionResult.Ok("C:\\resolved", "C:\\original");

            // Assert
            Assert.True(result.Success);
            Assert.Equal("C:\\resolved", result.ResolvedPath);
            Assert.Equal("C:\\original", result.OriginalPath);
            Assert.Null(result.Error);
            Assert.Null(result.ErrorMessage);
        }

        [Fact]
        [Trait("Feature", "symlink-hardlink-path-handling")]
        public void PathResolutionResult_Fail_CreatesFailureResult()
        {
            // Act
            var result = PathResolutionResult.Fail("C:\\original", PathResolutionError.BrokenSymlink, "Target missing");

            // Assert
            Assert.False(result.Success);
            Assert.Null(result.ResolvedPath);
            Assert.Equal("C:\\original", result.OriginalPath);
            Assert.Equal(PathResolutionError.BrokenSymlink, result.Error);
            Assert.Equal("Target missing", result.ErrorMessage);
        }

        #endregion

        private static string SanitizeForPath(string input)
        {
            var invalid = System.IO.Path.GetInvalidFileNameChars();
            foreach (var c in invalid)
            {
                input = input.Replace(c.ToString(), "");
            }
            return string.IsNullOrWhiteSpace(input) ? "test" : input.Substring(0, Math.Min(input.Length, 30));
        }
    }
}
