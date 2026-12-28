// Copyright © Erickson Lopez. MIT License.
using System;
using System.Threading.Tasks;

namespace EricksonLopez.Resilience.Options;

/// <summary>
/// Defines configuration options for the timeout resilience strategy.
/// </summary>
/// <remarks>
/// The timeout strategy relies on cooperative cancellation via <see cref="System.Threading.CancellationToken"/>.
/// Operations executed inside a timeout pipeline must observe and forward the provided <see cref="System.Threading.CancellationToken"/>
/// to underlying asynchronous I/O calls so that timed-out executions terminate promptly without leaving background work running.
/// </remarks>
public sealed class TimeoutStrategyOptions : ResilienceStrategyOptions
{
    /// <summary>
    /// Initializes a new instance of the <see cref="TimeoutStrategyOptions"/> class with default settings.
    /// </summary>
    public TimeoutStrategyOptions()
    {
    }

    /// <summary>
    /// Gets or sets the maximum execution duration permitted before canceling the operation and throwing a <see cref="Exceptions.ResilienceTimeoutException"/>.
    /// </summary>
    /// <value>
    /// A <see cref="TimeSpan"/> strictly greater than <see cref="TimeSpan.Zero"/>. The default value is <c>30</c> seconds.
    /// </value>
    public TimeSpan Timeout { get; set; } = TimeSpan.FromSeconds(30);

    /// <summary>
    /// Gets or sets an asynchronous callback invoked when an operation execution times out.
    /// </summary>
    public Func<TimeoutContext, ValueTask>? OnTimeout { get; set; }
}
