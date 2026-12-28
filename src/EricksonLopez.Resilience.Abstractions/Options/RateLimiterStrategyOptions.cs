// Copyright © Erickson Lopez. MIT License.
using System;
using System.Threading.Tasks;

namespace EricksonLopez.Resilience.Options;

/// <summary>
/// Defines configuration options for the rate limiter resilience strategy.
/// </summary>
public sealed class RateLimiterStrategyOptions : ResilienceStrategyOptions
{
    /// <summary>
    /// Initializes a new instance of the <see cref="RateLimiterStrategyOptions"/> class with default settings.
    /// </summary>
    public RateLimiterStrategyOptions()
    {
    }

    /// <summary>
    /// Gets or sets the maximum number of permits allowed within the configured window or concurrency limit.
    /// </summary>
    /// <value>
    /// A positive integer specifying the permit count (validated when <see cref="CustomRateLimiter"/> is <see langword="null"/>). The default value is <c>100</c>.
    /// </value>
    public int PermitLimit { get; set; } = 100;

    /// <summary>
    /// Gets or sets the maximum number of requests that can be queued waiting for a permit.
    /// </summary>
    /// <value>
    /// A non-negative integer specifying the queue capacity (validated when <see cref="CustomRateLimiter"/> is <see langword="null"/>). The default value is <c>0</c>.
    /// </value>
    public int QueueLimit { get; set; }

    /// <summary>
    /// Gets or sets the replenishment time window for window-based or token-bucket limiters.
    /// </summary>
    /// <value>
    /// A <see cref="TimeSpan"/> strictly greater than <see cref="TimeSpan.Zero"/> for non-concurrency limiters (or non-negative for <see cref="RateLimiterType.Concurrency"/>) when <see cref="CustomRateLimiter"/> is <see langword="null"/>. The default value is <c>1</c> minute.
    /// </value>
    public TimeSpan Window { get; set; } = TimeSpan.FromMinutes(1);

    /// <summary>
    /// Gets or sets the rate limiter algorithm type.
    /// </summary>
    /// <value>
    /// A defined <see cref="RateLimiterType"/> enumeration value. The default value is <see cref="RateLimiterType.SlidingWindow"/>.
    /// </value>
    public RateLimiterType LimiterType { get; set; } = RateLimiterType.SlidingWindow;

    /// <summary>
    /// Gets or sets a custom <see cref="System.Threading.RateLimiting.RateLimiter"/> instance.
    /// When provided, this limiter overrides <see cref="LimiterType"/> and other parameters.
    /// </summary>
    public System.Threading.RateLimiting.RateLimiter? CustomRateLimiter { get; set; }

    /// <summary>
    /// Gets or sets an asynchronous callback invoked when an execution is rejected by the rate limiter.
    /// </summary>
    public Func<RateLimiterContext, ValueTask>? OnRejected { get; set; }
}
