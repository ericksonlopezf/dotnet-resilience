// Copyright © Erickson Lopez. MIT License.
using System;

namespace EricksonLopez.Resilience.Options;

/// <summary>
/// Defines configuration options for the untyped hedging resilience strategy.
/// </summary>
/// <remarks>
/// In untyped pipelines, hedging operates as a speculative retry mechanism: the pipeline
/// re-executes the same delegate sequentially after <see cref="Delay"/> if the previous attempt fails.
/// This does not launch parallel concurrent executions; parallel execution requires a typed pipeline
/// configured with <see cref="HedgingStrategyOptions{TResult}"/>.
/// Hedging must only be configured for safe, idempotent, and side-effect-free operations (such as read-only queries).
/// </remarks>
public sealed class HedgingStrategyOptions : ResilienceStrategyOptions
{
    /// <summary>
    /// Initializes a new instance of the <see cref="HedgingStrategyOptions"/> class with default settings.
    /// </summary>
    public HedgingStrategyOptions()
    {
    }

    /// <summary>
    /// Gets or sets the maximum number of additional speculative retry attempts allowed.
    /// </summary>
    /// <value>
    /// A positive integer specifying the maximum number of additional attempts. The default value is <c>2</c>.
    /// </value>
    public int MaxHedgedAttempts { get; set; } = 2;

    /// <summary>
    /// Gets or sets the delay duration before spawning the next speculative attempt.
    /// </summary>
    /// <value>
    /// A non-negative <see cref="TimeSpan"/> specifying the delay interval. The default value is <c>500</c> milliseconds.
    /// </value>
    public TimeSpan Delay { get; set; } = TimeSpan.FromMilliseconds(500);

    /// <summary>
    /// Gets or sets an optional predicate to determine whether an exception triggers a fast retry without waiting for delay.
    /// </summary>
    public Func<Exception, bool>? ShouldHandleException { get; set; }

    /// <summary>
    /// Gets or sets an optional predicate to determine whether an outcome result triggers a fast retry.
    /// </summary>
    public Func<object?, bool>? ShouldHandleResult { get; set; }
}
