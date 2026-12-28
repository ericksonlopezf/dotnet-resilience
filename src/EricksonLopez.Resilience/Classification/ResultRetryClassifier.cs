// Copyright © Erickson Lopez. MIT License.
using System;
using System.IO;
using System.Net.Http;
using System.Net.Sockets;
using System.Threading;
using EricksonLopez.Result;

namespace EricksonLopez.Resilience.Classification;

/// <summary>
/// Evaluates <see cref="Result{T}"/>, <see cref="Result"/>, and domain <see cref="Error"/> objects
/// alongside runtime exceptions to make deterministic retry decisions within the EricksonLopez ecosystem.
/// </summary>
public sealed class ResultRetryClassifier : IResultRetryClassifier, IErrorClassifier
{
    private static volatile IDatabaseTransientClassifier[] _databaseClassifiers = [DbExceptionTransientClassifier.Instance];
    private static readonly Lock _syncLock = new();

    /// <summary>
    /// Initializes a new instance of the <see cref="ResultRetryClassifier"/> class.
    /// </summary>
    public ResultRetryClassifier()
    {
    }

    /// <summary>
    /// Gets the shared singleton instance of the default <see cref="ResultRetryClassifier"/>.
    /// </summary>
    public static ResultRetryClassifier Instance { get; } = new();

    /// <summary>
    /// Registers a strongly-typed, AOT-safe database transient classifier.
    /// </summary>
    /// <param name="classifier">The database transient classifier to register.</param>
    /// <exception cref="ArgumentNullException"><paramref name="classifier"/> is <see langword="null"/>.</exception>
    public static void RegisterDatabaseClassifier(IDatabaseTransientClassifier classifier)
    {
        ArgumentNullException.ThrowIfNull(classifier);
        lock (_syncLock)
        {
            if (Array.IndexOf(_databaseClassifiers, classifier) >= 0)
            {
                return;
            }

            var updated = new IDatabaseTransientClassifier[_databaseClassifiers.Length + 1];
            Array.Copy(_databaseClassifiers, updated, _databaseClassifiers.Length);
            updated[^1] = classifier;
            _databaseClassifiers = updated;
        }
    }

    /// <summary>
    /// Registers a strongly-typed, AOT-safe database transient classifier delegate.
    /// </summary>
    /// <param name="predicate">The transient evaluation predicate.</param>
    /// <exception cref="ArgumentNullException"><paramref name="predicate"/> is <see langword="null"/>.</exception>
    public static void RegisterDatabaseClassifier(Func<Exception, bool> predicate)
    {
        ArgumentNullException.ThrowIfNull(predicate);
        RegisterDatabaseClassifier(new DelegateDatabaseTransientClassifier(predicate));
    }

    /// <summary>
    /// Clears custom registered database classifiers, resetting to the default classifier.
    /// </summary>
    public static void ClearDatabaseClassifiers()
    {
        lock (_syncLock)
        {
            _databaseClassifiers = [DbExceptionTransientClassifier.Instance];
        }
    }

    /// <inheritdoc/>
    public RetryabilityDecision ClassifyResult<T>(T result)
    {
        if (result is IResultOutcome outcome)
        {
            if (outcome.IsSuccess)
            {
                return RetryabilityDecision.DoNotRetry;
            }

            if (outcome.Error is { } error)
            {
                return ClassifyError(error);
            }
        }

        return RetryabilityDecision.Undetermined;
    }

    /// <inheritdoc/>
    public RetryabilityDecision ClassifyError(object? errorInstance)
    {
        if (errorInstance is null)
        {
            return RetryabilityDecision.DoNotRetry;
        }

        if (errorInstance is Error error)
        {
            // Explicit error retryability takes absolute precedence
            if (error.Retryability == ErrorRetryability.Transient)
            {
                return RetryabilityDecision.Retry;
            }

            if (error.Retryability == ErrorRetryability.Permanent)
            {
                return RetryabilityDecision.DoNotRetry;
            }

            // Fall back to category-based classification
            return error.Type switch
            {
                ErrorType.Unavailable or ErrorType.Infrastructure => RetryabilityDecision.Retry,
                ErrorType.Validation or ErrorType.Domain or ErrorType.Unauthorized
                    or ErrorType.Forbidden or ErrorType.NotFound or ErrorType.Conflict => RetryabilityDecision.DoNotRetry,
                _ => RetryabilityDecision.Undetermined
            };
        }

        return RetryabilityDecision.Undetermined;
    }

    /// <inheritdoc/>
    public RetryabilityDecision ClassifyException(Exception exception) => ClassifyExceptionCore(exception, depth: 0);

    private static RetryabilityDecision ClassifyExceptionCore(Exception exception, int depth)
    {
        if (exception is null)
        {
            return RetryabilityDecision.DoNotRetry;
        }

        if (depth > 16)
        {
            return RetryabilityDecision.Undetermined;
        }

        if (exception is AggregateException aggEx && aggEx.InnerExceptions.Count > 0)
        {
            var anyTransient = false;
            foreach (var inner in aggEx.InnerExceptions)
            {
                var decision = ClassifyExceptionCore(inner, depth + 1);
                if (decision == RetryabilityDecision.DoNotRetry)
                {
                    return RetryabilityDecision.DoNotRetry;
                }

                if (decision == RetryabilityDecision.Retry)
                {
                    anyTransient = true;
                }
            }

            return anyTransient ? RetryabilityDecision.Retry : RetryabilityDecision.Undetermined;
        }

        // Framework timeout or Polly TimeoutRejectedException is transient and retryable if configured
        if (exception is Exceptions.ResilienceTimeoutException or TimeoutException
            || exception.GetType().Name == "TimeoutRejectedException")
        {
            return RetryabilityDecision.Retry;
        }

        // Caller cancellation must never be retried, UNLESS it masks an underlying timeout
        // (as thrown by HttpClient and SocketsHttpHandler when HttpClient.Timeout elapses)
        if (exception is OperationCanceledException opEx)
        {
            if (opEx.InnerException is TimeoutException or Exceptions.ResilienceTimeoutException
                || opEx.InnerException?.GetType().Name == "TimeoutRejectedException")
            {
                return RetryabilityDecision.Retry;
            }

            return RetryabilityDecision.DoNotRetry;
        }

        // Preserve poison-pill DoNotRetry lattice if an inner AggregateException contains mixed permanent errors
        if (exception.InnerException is AggregateException innerAggEx
            && ClassifyExceptionCore(innerAggEx, depth + 1) == RetryabilityDecision.DoNotRetry)
        {
            return RetryabilityDecision.DoNotRetry;
        }

        // Database deadlocks and transient connection drops (SQL Server 1205, Postgres 40P01, MySQL 1213)
        if (IsDatabaseDeadlockOrTransient(exception))
        {
            return RetryabilityDecision.Retry;
        }

        // Deterministic local file-system I/O errors inherit from IOException but must never be retried
        if (exception is FileNotFoundException or DirectoryNotFoundException or PathTooLongException or DriveNotFoundException or FileLoadException)
        {
            return RetryabilityDecision.DoNotRetry;
        }

        // Socket and network I/O failures are transient
        if (exception is SocketException or IOException)
        {
            return RetryabilityDecision.Retry;
        }

        // HTTP network exceptions with transient status codes
        if (exception is HttpRequestException httpEx)
        {
            if (httpEx.StatusCode.HasValue)
            {
                var code = (int)httpEx.StatusCode.Value;
                if (code is 408 or 429 or 500 or 502 or 503 or 504)
                {
                    return RetryabilityDecision.Retry;
                }

                return RetryabilityDecision.DoNotRetry;
            }

            if (httpEx.InnerException != null && ClassifyExceptionCore(httpEx.InnerException, depth + 1) == RetryabilityDecision.DoNotRetry)
            {
                return RetryabilityDecision.DoNotRetry;
            }

            return RetryabilityDecision.Retry;
        }

        // Deterministic contract/validation exceptions
        if (exception is ArgumentException or InvalidOperationException or NotSupportedException)
        {
            return RetryabilityDecision.DoNotRetry;
        }

        return RetryabilityDecision.Undetermined;
    }

    private static bool IsDatabaseDeadlockOrTransient(Exception exception)
    {
        var classifiers = _databaseClassifiers;
        for (int i = 0; i < classifiers.Length; i++)
        {
            if (classifiers[i].IsTransient(exception))
            {
                return true;
            }
        }

        return false;
    }
}
