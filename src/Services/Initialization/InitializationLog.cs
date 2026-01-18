using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using System.Threading.Tasks;

namespace UltraPlusModManager.Services.Initialization
{
    /// <summary>
    /// Log levels for initialization log entries.
    /// </summary>
    public enum LogLevel
    {
        /// <summary>
        /// Debug-level information for detailed diagnostics.
        /// </summary>
        Debug,

        /// <summary>
        /// Informational messages about normal operation.
        /// </summary>
        Info,

        /// <summary>
        /// Warning messages for non-critical issues.
        /// </summary>
        Warning,

        /// <summary>
        /// Error messages for failures and exceptions.
        /// </summary>
        Error
    }

    /// <summary>
    /// Represents a single entry in the initialization log.
    /// </summary>
    public class InitializationLogEntry
    {
        /// <summary>
        /// Gets the timestamp when this entry was created.
        /// </summary>
        public DateTime Timestamp { get; init; }

        /// <summary>
        /// Gets the initialization phase during which this entry was logged.
        /// </summary>
        public InitializationPhase Phase { get; init; }

        /// <summary>
        /// Gets the log message.
        /// </summary>
        public string Message { get; init; } = string.Empty;

        /// <summary>
        /// Gets the severity level of this log entry.
        /// </summary>
        public LogLevel Level { get; init; }

        /// <summary>
        /// Returns a formatted string representation of this log entry.
        /// </summary>
        public override string ToString()
        {
            return $"[{Timestamp:yyyy-MM-dd HH:mm:ss.fff}] [{Level}] [{Phase}] {Message}";
        }
    }

    /// <summary>
    /// Maintains a log of all initialization events for diagnostics and troubleshooting.
    /// Supports persisting the log to a file for error recovery scenarios.
    /// </summary>
    public class InitializationLog
    {
        private readonly object _lock = new();

        /// <summary>
        /// Gets the timestamp when initialization started.
        /// </summary>
        public DateTime StartTime { get; init; }

        /// <summary>
        /// Gets or sets the timestamp when initialization ended.
        /// Null if initialization is still in progress.
        /// </summary>
        public DateTime? EndTime { get; set; }

        /// <summary>
        /// Gets the list of log entries recorded during initialization.
        /// </summary>
        public List<InitializationLogEntry> Entries { get; } = new();

        /// <summary>
        /// Creates a new initialization log with the current time as the start time.
        /// </summary>
        public InitializationLog()
        {
            StartTime = DateTime.Now;
        }

        /// <summary>
        /// Creates a new initialization log with a specified start time.
        /// </summary>
        /// <param name="startTime">The start time for the log.</param>
        public InitializationLog(DateTime startTime)
        {
            StartTime = startTime;
        }

        /// <summary>
        /// Adds a new entry to the initialization log.
        /// Thread-safe for concurrent logging.
        /// </summary>
        /// <param name="phase">The current initialization phase.</param>
        /// <param name="message">The log message.</param>
        /// <param name="level">The severity level (default: Info).</param>
        public void AddEntry(InitializationPhase phase, string message, LogLevel level = LogLevel.Info)
        {
            var entry = new InitializationLogEntry
            {
                Timestamp = DateTime.Now,
                Phase = phase,
                Message = message ?? string.Empty,
                Level = level
            };

            lock (_lock)
            {
                Entries.Add(entry);
            }
        }

        /// <summary>
        /// Marks the initialization as complete by setting the end time.
        /// </summary>
        public void MarkComplete()
        {
            EndTime = DateTime.Now;
        }

        /// <summary>
        /// Gets the total duration of initialization.
        /// Returns null if initialization has not ended.
        /// </summary>
        public TimeSpan? Duration => EndTime.HasValue ? EndTime.Value - StartTime : null;

        /// <summary>
        /// Converts the entire log to a formatted string suitable for display or file output.
        /// </summary>
        /// <returns>A formatted string containing all log entries.</returns>
        public string ToFormattedString()
        {
            var sb = new StringBuilder();
            
            sb.AppendLine("=== Ultra+ Manager Initialization Log ===");
            sb.AppendLine($"Start Time: {StartTime:yyyy-MM-dd HH:mm:ss.fff}");
            
            if (EndTime.HasValue)
            {
                sb.AppendLine($"End Time: {EndTime.Value:yyyy-MM-dd HH:mm:ss.fff}");
                var duration = Duration;
                if (duration.HasValue)
                {
                    sb.AppendLine($"Duration: {duration.Value.TotalMilliseconds:F0}ms");
                }
            }
            else
            {
                sb.AppendLine("End Time: (in progress)");
            }
            
            sb.AppendLine();
            sb.AppendLine("--- Log Entries ---");;

            List<InitializationLogEntry> entriesCopy;
            lock (_lock)
            {
                entriesCopy = new List<InitializationLogEntry>(Entries);
            }

            foreach (var entry in entriesCopy)
            {
                sb.AppendLine(entry.ToString());
            }

            sb.AppendLine();
            sb.AppendLine("=== End of Log ===");

            return sb.ToString();
        }

        /// <summary>
        /// Saves the initialization log to a file asynchronously.
        /// Creates the directory if it doesn't exist.
        /// </summary>
        /// <param name="path">The file path to save the log to.</param>
        /// <returns>A task representing the async operation.</returns>
        public async Task SaveToFileAsync(string path)
        {
            if (string.IsNullOrWhiteSpace(path))
            {
                throw new ArgumentException("Path cannot be null or empty.", nameof(path));
            }

            // Ensure the directory exists
            var directory = Path.GetDirectoryName(path);
            if (!string.IsNullOrEmpty(directory) && !Directory.Exists(directory))
            {
                Directory.CreateDirectory(directory);
            }

            var content = ToFormattedString();
            await File.WriteAllTextAsync(path, content);
        }

        /// <summary>
        /// Gets the count of entries at a specific log level.
        /// </summary>
        /// <param name="level">The log level to count.</param>
        /// <returns>The number of entries at the specified level.</returns>
        public int GetEntryCount(LogLevel level)
        {
            lock (_lock)
            {
                int count = 0;
                foreach (var entry in Entries)
                {
                    if (entry.Level == level)
                    {
                        count++;
                    }
                }
                return count;
            }
        }

        /// <summary>
        /// Gets whether any errors were logged.
        /// </summary>
        public bool HasErrors => GetEntryCount(LogLevel.Error) > 0;

        /// <summary>
        /// Gets whether any warnings were logged.
        /// </summary>
        public bool HasWarnings => GetEntryCount(LogLevel.Warning) > 0;
    }
}
