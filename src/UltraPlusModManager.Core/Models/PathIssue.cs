using System;
using System.Collections.Generic;
using System.Linq;

namespace UltraPlusModManager.Models
{
    /// <summary>
    /// Represents a path resolution issue encountered during application operation.
    /// </summary>
    public class PathIssue
    {
        /// <summary>
        /// The original path that could not be resolved.
        /// </summary>
        public string OriginalPath { get; init; }

        /// <summary>
        /// The type of error that occurred.
        /// </summary>
        public PathResolutionError ErrorType { get; init; }

        /// <summary>
        /// A human-readable description of the issue.
        /// </summary>
        public string Description { get; init; }

        /// <summary>
        /// The name of the game associated with this path issue (if applicable).
        /// </summary>
        public string GameName { get; init; }

        /// <summary>
        /// When the issue was detected.
        /// </summary>
        public DateTime Timestamp { get; init; } = DateTime.Now;
    }

    /// <summary>
    /// Aggregates path resolution issues for reporting to the user.
    /// </summary>
    public class PathResolutionLog
    {
        private readonly List<PathIssue> _issues = new();
        private readonly object _lock = new();

        /// <summary>
        /// Adds an issue to the log.
        /// </summary>
        public void AddIssue(PathIssue issue)
        {
            lock (_lock)
            {
                _issues.Add(issue);
            }
        }

        /// <summary>
        /// Adds an issue to the log with the specified details.
        /// </summary>
        public void AddIssue(string originalPath, PathResolutionError errorType, string description, string gameName = null)
        {
            AddIssue(new PathIssue
            {
                OriginalPath = originalPath,
                ErrorType = errorType,
                Description = description,
                GameName = gameName
            });
        }

        /// <summary>
        /// Gets all recorded issues.
        /// </summary>
        public IReadOnlyList<PathIssue> Issues
        {
            get
            {
                lock (_lock)
                {
                    return _issues.ToList().AsReadOnly();
                }
            }
        }

        /// <summary>
        /// Whether any issues have been recorded.
        /// </summary>
        public bool HasIssues
        {
            get
            {
                lock (_lock)
                {
                    return _issues.Count > 0;
                }
            }
        }

        /// <summary>
        /// Gets the number of recorded issues.
        /// </summary>
        public int Count
        {
            get
            {
                lock (_lock)
                {
                    return _issues.Count;
                }
            }
        }

        /// <summary>
        /// Gets a summary of all issues grouped by error type.
        /// </summary>
        public string GetSummary()
        {
            lock (_lock)
            {
                if (_issues.Count == 0) return null;

                var grouped = _issues.GroupBy(i => i.ErrorType);
                var lines = grouped.Select(g => $"{GetErrorTypeName(g.Key)}: {g.Count()} path(s)");
                return string.Join("\n", lines);
            }
        }

        /// <summary>
        /// Gets a user-friendly message describing all issues.
        /// </summary>
        public string GetUserMessage()
        {
            lock (_lock)
            {
                if (_issues.Count == 0) return null;

                if (_issues.Count == 1)
                {
                    var issue = _issues[0];
                    return string.IsNullOrEmpty(issue.GameName)
                        ? $"Path issue: {issue.Description}"
                        : $"Path issue for {issue.GameName}: {issue.Description}";
                }

                var gameIssues = _issues.Where(i => !string.IsNullOrEmpty(i.GameName)).ToList();
                if (gameIssues.Count > 0)
                {
                    var gameList = string.Join("\n", gameIssues.Take(5).Select(i => $"• {i.GameName}: {i.Description}"));
                    var moreText = gameIssues.Count > 5 ? $"\n...and {gameIssues.Count - 5} more" : "";
                    return $"{gameIssues.Count} game path(s) could not be resolved:\n\n{gameList}{moreText}";
                }

                return $"{_issues.Count} path(s) could not be resolved.\n\n{GetSummary()}";
            }
        }

        /// <summary>
        /// Clears all recorded issues.
        /// </summary>
        public void Clear()
        {
            lock (_lock)
            {
                _issues.Clear();
            }
        }

        private static string GetErrorTypeName(PathResolutionError error) => error switch
        {
            PathResolutionError.PathNotFound => "Path not found",
            PathResolutionError.BrokenSymlink => "Broken symlink/junction",
            PathResolutionError.CircularReference => "Circular reference",
            PathResolutionError.AccessDenied => "Access denied",
            PathResolutionError.MaxDepthExceeded => "Too many nested links",
            PathResolutionError.InvalidPath => "Invalid path",
            _ => error.ToString()
        };
    }
}
