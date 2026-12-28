// Copyright © Erickson Lopez. MIT License.
using System;
using System.Threading.Tasks;

namespace EricksonLopez.Resilience.Options;

/// <summary>
/// Defines configuration options for the retry resilience strategy.
/// </summary>
public sealed class RetryStrategyOptions : ResilienceStrategyOptions
{
    /// <summary>
    /// Initializes a new instance of the <see cref="RetryStrategyOptions"/> class with default settings.
    /// </summary>
    public RetryStrategyOptions()
    {
    }

    /// <summary>
    /// Gets or sets the maximum number of retry attempts allowed before failing the execution.
    /// </summary>
    /// <value>
    /// A non-negative integer specifying the retry attempt limit. The default value is <c>3</c>.
    /// </value>
    public int MaxRetryAttempts { get; set; } = 3;

    /// <summary>
    /// Gets or sets the base delay between retry attempts.
    /// </summary>
    /// <value>
    /// A non-negative <see cref="TimeSpan"/> specifying the base delay interval. The default value is <c>2</c> seconds.
    /// </value>
    public TimeSpan Delay { get; set; } = TimeSpan.FromSeconds(2);

    /// <summary>
    /// Gets or sets the backoff algorithm used to compute delay between consecutive retry attempts.
    /// </summary>
    /// <value>
    /// A defined <see cref="BackoffType"/> enumeration value. The default value is <see cref="BackoffType.ExponentialWithJitter"/>.
    /// </value>
    public BackoffType BackoffType { get; set; } = BackoffType.ExponentialWithJitter;

    /// <summary>
    /// Gets or sets the maximum allowed delay cap when backoff increases.
    /// </summary>
    /// <value>
    /// An optional <see cref="TimeSpan"/> greater than or equal to <see cref="Delay"/>, or <see langword="null"/> to enforce no upper limit. The default value is <see langword="null"/>.
    /// </value>
    public TimeSpan? MaxDelay { get; set; }

    /// <summary>
    /// Gets or sets an optional predicate to determine whether an observed exception should trigger a retry attempt.
    /// </summary>
    public Func<Exception, bool>? ShouldHandleException { get; set; }

    /// <summary>
    /// Gets or sets an optional predicate to determine whether an observed result value should trigger a retry attempt.
    /// </summary>
    public Func<object?, bool>? ShouldHandleResult { get; set; }

    /// <summary>
    /// Gets or sets an asynchronous callback invoked prior to waiting and executing the next retry attempt.
    /// </summary>
    public Func<RetryAttemptContext, ValueTask>? OnRetry { get; set; }
}
