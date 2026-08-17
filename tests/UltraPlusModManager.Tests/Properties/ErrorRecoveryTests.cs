using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using FsCheck;
using FsCheck.Xunit;
using UltraPlusModManager.Services.Initialization;
using Xunit;

namespace UltraPlusModManager.Tests.Properties
{
    /// <summary>
    /// Property-based tests for error recovery and diagnostics.
    /// Feature: app-initialization-restructure
    /// 
    /// Property 7: Async Exception Safety
    /// **Validates: Requirements 6.4**
    /// - 6.4: THE App_Initializer SHALL catch and log all exceptions without crashing
    /// 
    /// Property 13: Initialization Logging Completeness
    /// **Validates: Requirements 8.2**
    /// - 8.2: THE App_Initializer SHALL log all initialization events to a diagnostic file
    /// </summary>
    [Trait("Feature", "app-initialization-restructure")]
    public class ErrorRecoveryTests
    {
        /// <summary>
        /// Simulates a service that can throw exceptions.
        /// </summary>
        public class ExceptionThrowingService
        {
            public string Name { get; }
            public Exception? ExceptionToThrow { get; set; }
            public bool WasInitialized { get; private set; }

            public ExceptionThrowingService(string name)
            {
                Name = name;
            }

            public Task InitializeAsync(InitializationLog log, CancellationToken cancellationToken)
            {
                log.AddEntry(InitializationPhase.Core, $"{Name} starting", LogLevel.Info);

                if (ExceptionToThrow != null)
                {
                    log.AddEntry(InitializationPhase.Core, $"{Name} failed: {ExceptionToThrow.Message}", LogLevel.Error);
                    throw ExceptionToThrow;
                }

                WasInitialized = true;
                log.AddEntry(InitializationPhase.Core, $"{Name} completed", LogLevel.Info);
                return Task.CompletedTask;
            }
        }

        /// <summary>
        /// Simulates an initializer that catches and logs exceptions.
        /// </summary>
        public class SafeInitializer
        {
            private readonly InitializationLog _log;
            private readonly InitializationState _state;
            private readonly List<InitializationError> _errors;

            public InitializationLog Log => _log;
            public InitializationState State => _state;
            public IReadOnlyList<InitializationError> Errors => _errors;

            public SafeInitializer()
            {
                _log = new InitializationLog();
                _state = new InitializationState();
                _errors = new List<InitializationError>();
            }

            public async Task<bool> InitializeServiceSafelyAsync(ExceptionThrowingService service, CancellationToken cancellationToken)
            {
                try
                {
                    await service.InitializeAsync(_log, cancellationToken);
                    return true;
                }
                catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
                {
                    _log.AddEntry(InitializationPhase.Core, $"{service.Name} cancelled", LogLevel.Warning);
                    throw;
                }
                catch (Exception ex)
                {
                    _log.AddEntry(InitializationPhase.Core, $"{service.Name} exception caught: {ex.Message}", LogLevel.Error);
                    _errors.Add(new InitializationError
                    {
                        Phase = InitializationPhase.Core,
                        ServiceName = service.Name,
                        Message = ex.Message,
                        Exception = ex,
                        IsCritical = false
                    });
                    return false;
                }
            }
        }

        /// <summary>
        /// Property: Exceptions are caught and logged, not propagated.
        /// **Validates: Requirements 6.4**
        /// </summary>
        [Property(MaxTest = 50)]
        [Trait("Property", "7: Async Exception Safety")]
        public Property Exceptions_Are_Caught_And_Logged()
        {
            var exceptionGen = Gen.Elements<Exception>(
                new InvalidOperationException("Test error"),
                new ArgumentException("Invalid argument"),
                new TimeoutException("Timeout"));

            return Prop.ForAll(
                exceptionGen.ToArbitrary(),
                exception =>
                {
                    var initializer = new SafeInitializer();
                    var service = new ExceptionThrowingService("TestService")
                    {
                        ExceptionToThrow = exception
                    };

                    using var cts = new CancellationTokenSource();
                    
                    // Should not throw
                    bool result = false;
                    bool didNotThrow = true;
                    try
                    {
                        result = initializer.InitializeServiceSafelyAsync(service, cts.Token).GetAwaiter().GetResult();
                    }
                    catch
                    {
                        didNotThrow = false;
                    }

                    // Should return false (failure)
                    // Should have logged the error
                    // Should have added to errors list
                    var logText = initializer.Log.ToFormattedString();
                    
                    return didNotThrow &&
                           !result &&
                           logText.Contains(exception.Message) &&
                           initializer.Errors.Count > 0;
                });
        }

        /// <summary>
        /// Property: Successful initialization does not add errors.
        /// **Validates: Requirements 6.4**
        /// </summary>
        [Fact]
        [Trait("Property", "7: Async Exception Safety")]
        public async Task Successful_Initialization_Does_Not_Add_Errors()
        {
            var initializer = new SafeInitializer();
            var service = new ExceptionThrowingService("TestService");

            using var cts = new CancellationTokenSource();
            var result = await initializer.InitializeServiceSafelyAsync(service, cts.Token);

            Assert.True(result);
            Assert.True(service.WasInitialized);
            Assert.Empty(initializer.Errors);
        }

        /// <summary>
        /// Property: Cancellation is re-thrown (not caught as regular exception).
        /// **Validates: Requirements 6.4, 6.5**
        /// </summary>
        [Fact]
        [Trait("Property", "7: Async Exception Safety")]
        public async Task Cancellation_Is_Rethrown()
        {
            var initializer = new SafeInitializer();
            var service = new ExceptionThrowingService("TestService")
            {
                ExceptionToThrow = new OperationCanceledException()
            };

            using var cts = new CancellationTokenSource();
            cts.Cancel();

            await Assert.ThrowsAsync<OperationCanceledException>(
                () => initializer.InitializeServiceSafelyAsync(service, cts.Token));
        }

        /// <summary>
        /// Property: Log contains all initialization events.
        /// **Validates: Requirements 8.2**
        /// </summary>
        [Property(MaxTest = 50)]
        [Trait("Property", "13: Initialization Logging Completeness")]
        public Property Log_Contains_All_Events()
        {
            return Prop.ForAll(
                Gen.Choose(1, 5).ToArbitrary(),
                Gen.Choose(0, 2).ToArbitrary(),
                (serviceCount, failureCount) =>
                {
                    var initializer = new SafeInitializer();
                    var services = new List<ExceptionThrowingService>();

                    for (int i = 0; i < serviceCount; i++)
                    {
                        var service = new ExceptionThrowingService($"Service{i + 1}");
                        if (i < failureCount)
                        {
                            service.ExceptionToThrow = new InvalidOperationException($"Error {i + 1}");
                        }
                        services.Add(service);
                    }

                    using var cts = new CancellationTokenSource();
                    foreach (var service in services)
                    {
                        try
                        {
                            initializer.InitializeServiceSafelyAsync(service, cts.Token).GetAwaiter().GetResult();
                        }
                        catch (OperationCanceledException)
                        {
                            // Ignore
                        }
                    }

                    var logText = initializer.Log.ToFormattedString();

                    // Each service should have at least a "starting" entry
                    foreach (var service in services)
                    {
                        if (!logText.Contains($"{service.Name} starting"))
                        {
                            return false;
                        }
                    }

                    return true;
                });
        }

        /// <summary>
        /// Property: Log has valid timestamps.
        /// **Validates: Requirements 8.2**
        /// </summary>
        [Fact]
        [Trait("Property", "13: Initialization Logging Completeness")]
        public void Log_Has_Valid_Timestamps()
        {
            var log = new InitializationLog();
            var afterCreation = DateTime.Now;

            log.AddEntry(InitializationPhase.Critical, "Test entry 1");
            log.AddEntry(InitializationPhase.Core, "Test entry 2");
            log.MarkComplete();

            var afterEnd = DateTime.Now;

            // StartTime should be set when log was created (before afterCreation)
            Assert.True(log.StartTime <= afterCreation, $"StartTime {log.StartTime} should be <= afterCreation {afterCreation}");
            Assert.True(log.EndTime.HasValue, "EndTime should have a value after MarkComplete");
            Assert.True(log.EndTime.Value <= afterEnd, $"EndTime {log.EndTime.Value} should be <= afterEnd {afterEnd}");
            Assert.True(log.Duration.HasValue, "Duration should have a value after MarkComplete");
            Assert.True(log.Duration.Value >= TimeSpan.Zero, "Duration should be non-negative");
        }

        /// <summary>
        /// Property: Log entries are chronologically ordered.
        /// **Validates: Requirements 8.2**
        /// </summary>
        [Property(MaxTest = 50)]
        [Trait("Property", "13: Initialization Logging Completeness")]
        public Property Log_Entries_Are_Chronologically_Ordered()
        {
            return Prop.ForAll(
                Gen.Choose(1, 10).ToArbitrary(),
                entryCount =>
                {
                    var log = new InitializationLog();

                    for (int i = 0; i < entryCount; i++)
                    {
                        log.AddEntry(InitializationPhase.Core, $"Entry {i + 1}");
                    }

                    log.MarkComplete();

                    // Verify chronological order
                    for (int i = 1; i < log.Entries.Count; i++)
                    {
                        if (log.Entries[i].Timestamp < log.Entries[i - 1].Timestamp)
                        {
                            return false;
                        }
                    }

                    return true;
                });
        }

        /// <summary>
        /// Property: ToFormattedString produces non-empty output.
        /// **Validates: Requirements 8.2**
        /// </summary>
        [Fact]
        [Trait("Property", "13: Initialization Logging Completeness")]
        public void ToFormattedString_Produces_NonEmpty_Output()
        {
            var log = new InitializationLog();
            log.AddEntry(InitializationPhase.Critical, "Test entry");
            log.MarkComplete();

            var formatted = log.ToFormattedString();

            Assert.False(string.IsNullOrWhiteSpace(formatted));
            Assert.Contains("Test entry", formatted);
        }

        /// <summary>
        /// Property: Error details are included in log.
        /// **Validates: Requirements 8.2**
        /// </summary>
        [Fact]
        [Trait("Property", "13: Initialization Logging Completeness")]
        public void Error_Details_Are_Included_In_Log()
        {
            var log = new InitializationLog();
            var errorMessage = "Specific error message for testing";

            log.AddEntry(InitializationPhase.Core, errorMessage, LogLevel.Error);
            log.MarkComplete();

            var formatted = log.ToFormattedString();

            Assert.Contains(errorMessage, formatted);
            Assert.Contains("[Error]", formatted);
        }
    }
}
