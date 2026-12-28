// Copyright © Erickson Lopez. MIT License.
using System;
using System.Threading.Tasks;

namespace EricksonLopez.Resilience.Options;

/// <summary>
/// Defines configuration options for the circuit breaker resilience strategy.
/// </summary>
public sealed class CircuitBreakerStrategyOptions : ResilienceStrategyOptions
{
    /// <summary>
    /// Initializes a new instance of the <see cref="CircuitBreakerStrategyOptions"/> class with default settings.
    /// </summary>
    public CircuitBreakerStrategyOptions()
    {
    }

    /// <summary>
    /// Gets or sets the failure ratio threshold that causes the circuit to open.
    /// </summary>
    /// <value>
    /// A dimensionless ratio greater than <c>0.0</c> and less than or equal to <c>1.0</c> (must be finite). The default value is <c>0.5</c>.
    /// </value>
    public double FailureRatio { get; set; } = 0.5;

    /// <summary>
    /// Gets or sets the minimum number of execution attempts within the sampling duration required before the failure ratio is evaluated.
    /// </summary>
    /// <value>
    /// A positive integer specifying the minimum execution count. The default value is <c>20</c>.
    /// </value>
    public int MinimumThroughput { get; set; } = 20;

    /// <summary>
    /// Gets or sets the duration of the rolling sampling window over which failure statistics are measured.
    /// </summary>
    /// <value>
    /// A <see cref="TimeSpan"/> strictly greater than <see cref="TimeSpan.Zero"/>. The default value is <c>30</c> seconds.
    /// </value>
    public TimeSpan SamplingDuration { get; set; } = TimeSpan.FromSeconds(30);

    /// <summary>
    /// Gets or sets the duration the circuit remains open before transitioning to the half-open state.
    /// </summary>
    /// <value>
    /// A <see cref="TimeSpan"/> of at least <c>10</c> milliseconds. The default value is <c>10</c> seconds.
    /// </value>
    public TimeSpan BreakDuration { get; set; } = TimeSpan.FromSeconds(10);

    /// <summary>
    /// Gets or sets an optional predicate to determine whether an observed exception contributes to the failure ratio.
    /// </summary>
    public Func<Exception, bool>? ShouldHandleException { get; set; }

    /// <summary>
    /// Gets or sets an optional predicate to determine whether an observed result value contributes to the failure ratio.
    /// </summary>
    public Func<object?, bool>? ShouldHandleResult { get; set; }

    /// <summary>
    /// Gets or sets an asynchronous callback invoked when the circuit transitions to the <see cref="CircuitBreakerState.Open"/> state.
    /// </summary>
    public Func<CircuitBreakerStateContext, ValueTask>? OnCircuitOpened { get; set; }

    /// <summary>
    /// Gets or sets an asynchronous callback invoked when the circuit transitions to the <see cref="CircuitBreakerState.Closed"/> state.
    /// </summary>
    public Func<CircuitBreakerStateContext, ValueTask>? OnCircuitClosed { get; set; }

    /// <summary>
    /// Gets or sets an asynchronous callback invoked when the circuit transitions to the <see cref="CircuitBreakerState.HalfOpen"/> state.
    /// </summary>
    public Func<CircuitBreakerStateContext, ValueTask>? OnCircuitHalfOpened { get; set; }
}
