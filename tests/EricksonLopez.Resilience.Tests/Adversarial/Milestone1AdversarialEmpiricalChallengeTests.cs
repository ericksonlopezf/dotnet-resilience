// Copyright © Erickson Lopez. MIT License.
using System;
using System.Data.Common;
using System.IO;
using System.Net.Sockets;
using System.Threading;
using System.Threading.Tasks;
using AwesomeAssertions;
using EricksonLopez.Resilience.Builder;
using EricksonLopez.Resilience.Classification;
using EricksonLopez.Resilience.Exceptions;
using EricksonLopez.Resilience.Options;
using Xunit;

namespace EricksonLopez.Resilience.Tests.Adversarial;

/// <summary>
/// Empirical adversarial challenge tests for Milestone 1:
/// - F12: NativeAOT Database Deadlock Classification under mocked trimmed BCL conditions (0 reflection)
/// - F13: Unmasking wrapped TimeoutException while strictly preserving caller cancellation
/// - F17: RateLimiterStrategyOptions window boundary validations across limiter types
/// - F18: CircuitBreakerStrategyOptions BreakDuration boundary validations (9ms, 10ms, 50ms)
/// </summary>
public sealed class Milestone1AdversarialEmpiricalChallengeTests
{
    private readonly ResultRetryClassifier _classifier = ResultRetryClassifier.Instance;

    #region 1. ResultRetryClassifier - Plain Cancellation Verification

    [Fact]
    public void PlainOperationCanceledException_Parameterless_ReturnsDoNotRetry()
    {
        var ex = new OperationCanceledException();
        ex.InnerException.Should().BeNull();
        _classifier.ClassifyException(ex).Should().Be(RetryabilityDecision.DoNotRetry);
    }

    [Fact]
    public void PlainOperationCanceledException_WithMessage_ReturnsDoNotRetry()
    {
        var ex = new OperationCanceledException("Operation was explicitly canceled by caller");
        ex.InnerException.Should().BeNull();
        _classifier.ClassifyException(ex).Should().Be(RetryabilityDecision.DoNotRetry);
    }

    [Fact]
    public void PlainOperationCanceledException_WithCanceledToken_ReturnsDoNotRetry()
    {
        using var cts = new CancellationTokenSource();
        cts.Cancel();
        var ex = new OperationCanceledException(cts.Token);
        ex.InnerException.Should().BeNull();
        _classifier.ClassifyException(ex).Should().Be(RetryabilityDecision.DoNotRetry);
    }

    [Fact]
    public void PlainOperationCanceledException_WithNonCanceledToken_ReturnsDoNotRetry()
    {
        using var cts = new CancellationTokenSource();
        var ex = new OperationCanceledException(cts.Token);
        ex.InnerException.Should().BeNull();
        _classifier.ClassifyException(ex).Should().Be(RetryabilityDecision.DoNotRetry);
    }

    [Fact]
    public void PlainTaskCanceledException_Parameterless_ReturnsDoNotRetry()
    {
        var ex = new TaskCanceledException();
        ex.InnerException.Should().BeNull();
        _classifier.ClassifyException(ex).Should().Be(RetryabilityDecision.DoNotRetry);
    }

    [Fact]
    public void PlainTaskCanceledException_WithMessage_ReturnsDoNotRetry()
    {
        var ex = new TaskCanceledException("A task was canceled.");
        ex.InnerException.Should().BeNull();
        _classifier.ClassifyException(ex).Should().Be(RetryabilityDecision.DoNotRetry);
    }

    [Fact]
    public void PlainTaskCanceledException_FromCanceledTask_ReturnsDoNotRetry()
    {
        using var cts = new CancellationTokenSource();
        cts.Cancel();
        var task = Task.FromCanceled(cts.Token);
        var ex = new TaskCanceledException(task);
        ex.InnerException.Should().BeNull();
        _classifier.ClassifyException(ex).Should().Be(RetryabilityDecision.DoNotRetry);
    }

    #endregion

    #region 2. ResultRetryClassifier - Wrapped Exceptions & Unmasking

    [Fact]
    public void TaskCanceledException_WrappingTimeoutException_ReturnsRetry()
    {
        var inner = new TimeoutException("The HTTP request timed out.");
        var tce = new TaskCanceledException("HttpClient.Timeout reached", inner);

        _classifier.ClassifyException(tce).Should().Be(RetryabilityDecision.Retry);
    }

    [Fact]
    public void TaskCanceledException_WrappingResilienceTimeoutException_ReturnsRetry()
    {
        var inner = new ResilienceTimeoutException(TimeSpan.FromSeconds(5), "HttpPipeline");
        var tce = new TaskCanceledException("Pipeline timeout triggered", inner);

        _classifier.ClassifyException(tce).Should().Be(RetryabilityDecision.Retry);
    }

    [Fact]
    public void TaskCanceledException_WrappingPollyTimeoutRejectedException_ReturnsRetry()
    {
        var inner = new TimeoutRejectedException();
        var tce = new TaskCanceledException("Polly timeout", inner);

        _classifier.ClassifyException(tce).Should().Be(RetryabilityDecision.Retry);
    }

    [Fact]
    public void OperationCanceledException_WrappingTimeoutException_ReturnsRetry()
    {
        var inner = new TimeoutException("Operation timed out");
        var oce = new OperationCanceledException("Operation was canceled due to timeout", inner);

        _classifier.ClassifyException(oce).Should().Be(RetryabilityDecision.Retry);
    }

    [Fact]
    public void OperationCanceledException_WrappingResilienceTimeoutException_ReturnsRetry()
    {
        var inner = new ResilienceTimeoutException(TimeSpan.FromSeconds(2), "Gateway");
        var oce = new OperationCanceledException("Resilience timeout canceled operation", inner);

        _classifier.ClassifyException(oce).Should().Be(RetryabilityDecision.Retry);
    }

    [Fact]
    public void OperationCanceledException_WrappingPollyTimeoutRejectedException_ReturnsRetry()
    {
        var inner = new TimeoutRejectedException();
        var oce = new OperationCanceledException("Timeout rejected", inner);

        _classifier.ClassifyException(oce).Should().Be(RetryabilityDecision.Retry);
    }

    [Fact]
    public void TaskCanceledException_WrappingDeepTimeoutException_ReturnsRetry()
    {
        // TimeoutException that itself wraps a low-level SocketException
        var socketEx = new SocketException((int)SocketError.TimedOut);
        var timeoutEx = new TimeoutException("Socket timed out", socketEx);
        var tce = new TaskCanceledException("HTTP request aborted", timeoutEx);

        _classifier.ClassifyException(tce).Should().Be(RetryabilityDecision.Retry);
    }

    [Fact]
    public void TaskCanceledException_WrappingDeepResilienceTimeoutException_ReturnsRetry()
    {
        var innerIo = new IOException("Network stream interrupted");
        var resilienceTimeout = new ResilienceTimeoutException(TimeSpan.FromSeconds(1), "StreamPipeline", innerIo);
        var tce = new TaskCanceledException("Stream canceled", resilienceTimeout);

        _classifier.ClassifyException(tce).Should().Be(RetryabilityDecision.Retry);
    }

    [Theory]
    [InlineData(typeof(InvalidOperationException))]
    [InlineData(typeof(ArgumentException))]
    [InlineData(typeof(IOException))]
    [InlineData(typeof(ApplicationException))]
    public void TaskCanceledException_WrappingCustomNonTimeoutException_ReturnsDoNotRetry(Type exceptionType)
    {
        var inner = (Exception)Activator.CreateInstance(exceptionType, "Non-timeout failure")!;
        var tce = new TaskCanceledException("Task canceled due to non-timeout condition", inner);

        _classifier.ClassifyException(tce).Should().Be(RetryabilityDecision.DoNotRetry);
    }

    [Fact]
    public void TaskCanceledException_WrappingSocketException_ReturnsDoNotRetry()
    {
        var inner = new SocketException((int)SocketError.ConnectionRefused);
        var tce = new TaskCanceledException("Task canceled with socket inner", inner);

        _classifier.ClassifyException(tce).Should().Be(RetryabilityDecision.DoNotRetry);
    }

    [Fact]
    public void TaskCanceledException_WrappingAnotherTaskCanceledException_ReturnsDoNotRetry()
    {
        var nestedTce = new TaskCanceledException("Inner task cancellation");
        var outerTce = new TaskCanceledException("Outer task cancellation", nestedTce);

        _classifier.ClassifyException(outerTce).Should().Be(RetryabilityDecision.DoNotRetry);
    }

    [Fact]
    public void TaskCanceledException_WrappingCustomException_ThatWrapsTimeoutException_ReturnsDoNotRetry()
    {
        // When a custom exception (not a TimeoutException) is wrapped directly in TaskCanceledException,
        // the classifier strictly preserves cancellation and does not misclassify as timeout retry.
        var innerTimeout = new TimeoutException("Deep timeout");
        var customWrapper = new InvalidOperationException("Business failure occurred", innerTimeout);
        var tce = new TaskCanceledException("Task canceled", customWrapper);

        _classifier.ClassifyException(tce).Should().Be(RetryabilityDecision.DoNotRetry);
    }

    #endregion

    #region 3. ResultRetryClassifier - Mocked Trimmed BCL DbException (0 Reflection)

    [Theory]
    [InlineData(1205, RetryabilityDecision.Retry)]       // SQL Server Deadlock
    [InlineData(3960, RetryabilityDecision.Retry)]       // Snapshot isolation conflict
    [InlineData(10053, RetryabilityDecision.Retry)]      // Connection aborted
    [InlineData(10054, RetryabilityDecision.Retry)]      // Connection reset
    [InlineData(10060, RetryabilityDecision.Retry)]      // Connection timeout
    [InlineData(40613, RetryabilityDecision.Retry)]      // Database unavailable
    [InlineData(40197, RetryabilityDecision.Retry)]      // Error processing request
    [InlineData(40501, RetryabilityDecision.Retry)]      // Service busy
    public void MockTrimmedSqlServer_TransientAndDeadlockCodes_ClassifiedAsRetry(int errorCode, RetryabilityDecision expected)
    {
        // Simulates a NativeAOT-trimmed SQL Server exception:
        // No 'Number' property exists. Only BCL DbException.ErrorCode (HResult) is populated.
        var ex = new MockTrimmedSqlServerException(errorCode);

        // Verify zero reflection properties exist
        ex.GetType().GetProperty("Number").Should().BeNull();

        _classifier.ClassifyException(ex).Should().Be(expected);
    }

    [Theory]
    [InlineData(547, RetryabilityDecision.Undetermined)]   // Foreign key violation
    [InlineData(2627, RetryabilityDecision.Undetermined)]  // Unique constraint violation
    [InlineData(208, RetryabilityDecision.Undetermined)]   // Invalid object name
    public void MockTrimmedSqlServer_NonTransientCodes_ClassifiedAsUndetermined(int errorCode, RetryabilityDecision expected)
    {
        var ex = new MockTrimmedSqlServerException(errorCode);
        ex.GetType().GetProperty("Number").Should().BeNull();

        _classifier.ClassifyException(ex).Should().Be(expected);
    }

    [Theory]
    [InlineData("40P01", RetryabilityDecision.Retry)] // Deadlock detected
    [InlineData("40001", RetryabilityDecision.Retry)] // Serialization failure
    [InlineData("08000", RetryabilityDecision.Retry)] // Connection exception
    [InlineData("08003", RetryabilityDecision.Retry)] // Connection does not exist
    [InlineData("08006", RetryabilityDecision.Retry)] // Connection failure
    [InlineData("57P01", RetryabilityDecision.Retry)] // Admin shutdown
    public void MockTrimmedPostgreSql_TransientAndDeadlockCodes_ClassifiedAsRetry(string sqlState, RetryabilityDecision expected)
    {
        // Simulates NativeAOT-trimmed Postgres exception:
        // Inherits BCL DbException and overrides standard BCL DbException.SqlState property (.NET 7+).
        // No custom or reflection-only properties exist.
        var ex = new MockTrimmedPostgresException(sqlState);

        _classifier.ClassifyException(ex).Should().Be(expected);
    }

    [Theory]
    [InlineData("23505", RetryabilityDecision.Undetermined)] // Unique violation
    [InlineData("42P01", RetryabilityDecision.Undetermined)] // Undefined table
    public void MockTrimmedPostgreSql_NonTransientCodes_ClassifiedAsUndetermined(string sqlState, RetryabilityDecision expected)
    {
        var ex = new MockTrimmedPostgresException(sqlState);
        _classifier.ClassifyException(ex).Should().Be(expected);
    }

    [Theory]
    [InlineData(1213, RetryabilityDecision.Retry)] // Deadlock found
    [InlineData(1205, RetryabilityDecision.Retry)] // Lock wait timeout exceeded
    public void MockTrimmedMySql_TransientAndDeadlockCodes_ClassifiedAsRetry(int errorCode, RetryabilityDecision expected)
    {
        // Simulates NativeAOT-trimmed MySQL exception:
        // No 'Number' property exists. Populates standard BCL DbException.ErrorCode (HResult).
        var ex = new MockTrimmedMySqlException(errorCode);

        ex.GetType().GetProperty("Number").Should().BeNull();

        _classifier.ClassifyException(ex).Should().Be(expected);
    }

    [Fact]
    public void MockTrimmedMySql_NonTransientCode_ClassifiedAsUndetermined()
    {
        var ex = new MockTrimmedMySqlException(1062); // Duplicate entry
        ex.GetType().GetProperty("Number").Should().BeNull();

        _classifier.ClassifyException(ex).Should().Be(RetryabilityDecision.Undetermined);
    }

    [Fact]
    public void MockTrimmedSqlServer_DeeplyWrappedInBusinessExceptions_ClassifiedAsRetry()
    {
        var rootSqlEx = new MockTrimmedSqlServerException(1205);
        var middleEx = new InvalidOperationException("Service repository operation failed", rootSqlEx);
        var outerEx = new DummyWrapperException("Top-level execution fault", middleEx);

        _classifier.ClassifyException(outerEx).Should().Be(RetryabilityDecision.Retry);
    }

    [Fact]
    public void MockTrimmedPostgreSql_DeeplyWrappedInBusinessExceptions_ClassifiedAsRetry()
    {
        var rootPostgresEx = new MockTrimmedPostgresException("40P01");
        var middleEx = new InvalidOperationException("Npgsql transaction failed", rootPostgresEx);
        var outerEx = new DummyWrapperException("CQRS command failed", middleEx);

        _classifier.ClassifyException(outerEx).Should().Be(RetryabilityDecision.Retry);
    }

    [Fact]
    public void MockTrimmedDbException_WithStandardIsTransientOverride_ReturnsRetry()
    {
        var ex = new MockTransientDbException();
        _classifier.ClassifyException(ex).Should().Be(RetryabilityDecision.Retry);
    }

    #endregion

    #region 4. ResilienceStrategyValidator - RateLimiter Window Boundary Testing

    [Fact]
    public void ValidateRateLimiterOptions_ConcurrencyLimiter_WithZeroWindow_MustSucceed()
    {
        var options = new RateLimiterStrategyOptions
        {
            LimiterType = RateLimiterType.Concurrency,
            PermitLimit = 10,
            Window = TimeSpan.Zero
        };

        var act = () => ResilienceStrategyValidator.ValidateRateLimiterOptions(options);
        act.Should().NotThrow();
    }

    [Theory]
    [InlineData(1)]
    [InlineData(1000)]
    [InlineData(86400000)]
    public void ValidateRateLimiterOptions_ConcurrencyLimiter_WithPositiveWindow_MustSucceed(int milliseconds)
    {
        var options = new RateLimiterStrategyOptions
        {
            LimiterType = RateLimiterType.Concurrency,
            PermitLimit = 10,
            Window = TimeSpan.FromMilliseconds(milliseconds)
        };

        var act = () => ResilienceStrategyValidator.ValidateRateLimiterOptions(options);
        act.Should().NotThrow();
    }

    [Theory]
    [InlineData(-1)]
    [InlineData(-100)]
    [InlineData(-10000)]
    public void ValidateRateLimiterOptions_ConcurrencyLimiter_WithNegativeWindow_MustFail(int milliseconds)
    {
        var options = new RateLimiterStrategyOptions
        {
            LimiterType = RateLimiterType.Concurrency,
            PermitLimit = 10,
            Window = TimeSpan.FromMilliseconds(milliseconds)
        };

        var act = () => ResilienceStrategyValidator.ValidateRateLimiterOptions(options);
        act.Should().Throw<ResilienceConfigurationException>()
            .WithMessage("RateLimiter Window cannot be negative.");
    }

    [Fact]
    public void ValidateRateLimiterOptions_SlidingWindow_WithZeroWindow_MustFail()
    {
        var options = new RateLimiterStrategyOptions
        {
            LimiterType = RateLimiterType.SlidingWindow,
            PermitLimit = 10,
            Window = TimeSpan.Zero
        };

        var act = () => ResilienceStrategyValidator.ValidateRateLimiterOptions(options);
        act.Should().Throw<ResilienceConfigurationException>()
            .WithMessage("RateLimiter Window must be greater than TimeSpan.Zero.");
    }

    [Theory]
    [InlineData(RateLimiterType.SlidingWindow)]
    [InlineData(RateLimiterType.FixedWindow)]
    [InlineData(RateLimiterType.TokenBucket)]
    public void ValidateRateLimiterOptions_NonConcurrencyLimiters_WithZeroWindow_MustFail(RateLimiterType limiterType)
    {
        var options = new RateLimiterStrategyOptions
        {
            LimiterType = limiterType,
            PermitLimit = 10,
            Window = TimeSpan.Zero
        };

        var act = () => ResilienceStrategyValidator.ValidateRateLimiterOptions(options);
        act.Should().Throw<ResilienceConfigurationException>()
            .WithMessage("RateLimiter Window must be greater than TimeSpan.Zero.");
    }

    [Theory]
    [InlineData(RateLimiterType.SlidingWindow, -1)]
    [InlineData(RateLimiterType.FixedWindow, -1)]
    [InlineData(RateLimiterType.TokenBucket, -1)]
    [InlineData(RateLimiterType.Concurrency, -1)]
    public void ValidateRateLimiterOptions_AllLimiters_WithNegativeWindow_MustFail(RateLimiterType limiterType, int ms)
    {
        var options = new RateLimiterStrategyOptions
        {
            LimiterType = limiterType,
            PermitLimit = 10,
            Window = TimeSpan.FromMilliseconds(ms)
        };

        var act = () => ResilienceStrategyValidator.ValidateRateLimiterOptions(options);
        act.Should().Throw<ResilienceConfigurationException>();
    }

    #endregion

    #region 5. ResilienceStrategyValidator - CircuitBreaker BreakDuration Boundary Testing

    [Fact]
    public void ValidateCircuitBreakerOptions_BreakDuration_9Milliseconds_MustFail()
    {
        var options = new CircuitBreakerStrategyOptions
        {
            BreakDuration = TimeSpan.FromMilliseconds(9)
        };

        var act = () => ResilienceStrategyValidator.ValidateCircuitBreakerOptions(options);
        act.Should().Throw<ResilienceConfigurationException>()
            .WithMessage("CircuitBreaker BreakDuration must be greater than or equal to 10 milliseconds.");
    }

    [Fact]
    public void ValidateCircuitBreakerOptions_BreakDuration_9_999Milliseconds_MustFail()
    {
        // 99,990 ticks < 100,000 ticks (10ms)
        var options = new CircuitBreakerStrategyOptions
        {
            BreakDuration = TimeSpan.FromTicks(99990)
        };

        var act = () => ResilienceStrategyValidator.ValidateCircuitBreakerOptions(options);
        act.Should().Throw<ResilienceConfigurationException>()
            .WithMessage("CircuitBreaker BreakDuration must be greater than or equal to 10 milliseconds.");
    }

    [Fact]
    public void ValidateCircuitBreakerOptions_BreakDuration_10Milliseconds_MustSucceed()
    {
        var options = new CircuitBreakerStrategyOptions
        {
            BreakDuration = TimeSpan.FromMilliseconds(10)
        };

        var act = () => ResilienceStrategyValidator.ValidateCircuitBreakerOptions(options);
        act.Should().NotThrow();
    }

    [Fact]
    public void ValidateCircuitBreakerOptions_BreakDuration_50Milliseconds_MustSucceed()
    {
        var options = new CircuitBreakerStrategyOptions
        {
            BreakDuration = TimeSpan.FromMilliseconds(50)
        };

        var act = () => ResilienceStrategyValidator.ValidateCircuitBreakerOptions(options);
        act.Should().NotThrow();
    }

    [Theory]
    [InlineData(10)]
    [InlineData(50)]
    [InlineData(100)]
    [InlineData(500)]
    [InlineData(5000)]
    public void ValidateCircuitBreakerOptions_BreakDuration_ValidValues_MustSucceed(int ms)
    {
        var options = new CircuitBreakerStrategyOptions
        {
            BreakDuration = TimeSpan.FromMilliseconds(ms)
        };

        var act = () => ResilienceStrategyValidator.ValidateCircuitBreakerOptions(options);
        act.Should().NotThrow();
    }

    [Theory]
    [InlineData(0)]
    [InlineData(-1)]
    [InlineData(-50)]
    public void ValidateCircuitBreakerOptions_BreakDuration_ZeroOrNegative_MustFail(int ms)
    {
        var options = new CircuitBreakerStrategyOptions
        {
            BreakDuration = TimeSpan.FromMilliseconds(ms)
        };

        var act = () => ResilienceStrategyValidator.ValidateCircuitBreakerOptions(options);
        act.Should().Throw<ResilienceConfigurationException>();
    }

    #endregion

    #region Mock DbException Types Simulating NativeAOT Trimmed Environments

    /// <summary>
    /// Simulates a NativeAOT-trimmed SQL Server exception:
    /// Derives from standard BCL <see cref="DbException"/>, sets HResult to the error code,
    /// but defines NO custom reflection properties (e.g. no 'Number' property).
    /// </summary>
    public sealed class MockTrimmedSqlServerException : DbException
    {
        public MockTrimmedSqlServerException(int errorCode)
            : base($"SQL Server error {errorCode}", errorCode)
        {
        }

        public override bool IsTransient => false;
        public override string? SqlState => null;
    }

    public sealed class MockTrimmedPostgresException : DbException
    {
        private readonly string? _sqlState;

        public MockTrimmedPostgresException(string sqlState)
            : base($"PostgreSQL error {sqlState}", 0)
        {
            _sqlState = sqlState;
        }

        public override bool IsTransient => false;
        public override string? SqlState => _sqlState;
    }

    /// <summary>
    /// Simulates a NativeAOT-trimmed MySQL exception:
    /// Derives from standard BCL <see cref="DbException"/>, sets HResult to the error code,
    /// but defines NO custom reflection properties (e.g. no 'Number' property).
    /// </summary>
    public sealed class MockTrimmedMySqlException : DbException
    {
        public MockTrimmedMySqlException(int errorCode)
            : base($"MySQL error {errorCode}", errorCode)
        {
        }

        public override bool IsTransient => false;
        public override string? SqlState => null;
    }

    public sealed class MockTransientDbException : DbException
    {
        public MockTransientDbException() : base("Transient provider fault", 0)
        {
        }

        public override bool IsTransient => true;
    }

    #endregion
}
