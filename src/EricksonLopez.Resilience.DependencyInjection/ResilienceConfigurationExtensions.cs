// Copyright © Erickson Lopez. MIT License.
using System;
using System.Globalization;
using EricksonLopez.Resilience.Options;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

namespace EricksonLopez.Resilience.DependencyInjection;

/// <summary>
/// Provides reflection-free, Native AOT-safe configuration binding extension methods for mapping resilience options from <see cref="IConfiguration"/> and <see cref="IConfigurationSection"/>.
/// </summary>
public static class ResilienceConfigurationExtensions
{
    private const double _maxSafeTimeSpanSeconds = 9_000_000_000d;
    private const double _maxSafeTimeSpanMilliseconds = 9_000_000_000_000d;

    /// <summary>
    /// Configures a named resilience policy by reading its strategy settings from the specified <see cref="IConfigurationSection"/>.
    /// </summary>
    /// <param name="services">The service collection.</param>
    /// <param name="policyName">The unique policy name.</param>
    /// <param name="section">The configuration section containing resilience parameters (e.g. RateLimiter, Timeout, Retry, CircuitBreaker).</param>
    /// <returns>The service collection for method chaining.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="services"/> or <paramref name="section"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentException"><paramref name="policyName"/> is <see langword="null"/> or whitespace.</exception>
    public static IServiceCollection AddResiliencePolicyFromConfiguration(
        this IServiceCollection services,
        string policyName,
        IConfigurationSection section)
    {
        ArgumentNullException.ThrowIfNull(section);

        return services.AddResiliencePolicy(policyName, builder =>
        {
            var rateLimiterSection = section.GetSection("RateLimiter");
            if (rateLimiterSection.Exists())
            {
                builder.AddRateLimiter(BindRateLimiterOptions(rateLimiterSection));
            }

            var timeoutSection = section.GetSection("Timeout");
            if (timeoutSection.Exists())
            {
                builder.AddTimeout(BindTimeoutOptions(timeoutSection));
            }

            var retrySection = section.GetSection("Retry");
            if (retrySection.Exists())
            {
                builder.AddRetry(BindRetryOptions(retrySection));
            }

            var cbSection = section.GetSection("CircuitBreaker");
            if (cbSection.Exists())
            {
                builder.AddCircuitBreaker(BindCircuitBreakerOptions(cbSection));
            }
        });
    }

    /// <summary>
    /// Binds <see cref="RetryStrategyOptions"/> from the given configuration section without using reflection.
    /// </summary>
    /// <param name="section">The configuration section.</param>
    /// <returns>A populated <see cref="RetryStrategyOptions"/> instance.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="section"/> is <see langword="null"/>.</exception>
    public static RetryStrategyOptions BindRetryOptions(this IConfigurationSection section)
    {
        ArgumentNullException.ThrowIfNull(section);

        var options = new RetryStrategyOptions();

        if (int.TryParse(section["MaxRetryAttempts"], NumberStyles.Integer, CultureInfo.InvariantCulture, out var maxAttempts))
        {
            options.MaxRetryAttempts = maxAttempts;
        }

        if (TryParseFormattedTimeSpan(section["Delay"], out var delay))
        {
            options.Delay = delay;
        }
        else if (TryParseSeconds(section["DelaySeconds"], out var delayFromSec))
        {
            options.Delay = delayFromSec;
        }
        else if (TryParseMilliseconds(section["DelayMilliseconds"], out var delayFromMs))
        {
            options.Delay = delayFromMs;
        }

        if (TryParseFormattedTimeSpan(section["MaxDelay"], out var maxDelay))
        {
            options.MaxDelay = maxDelay;
        }
        else if (TryParseSeconds(section["MaxDelaySeconds"], out var maxDelayFromSec))
        {
            options.MaxDelay = maxDelayFromSec;
        }

        var backoffValue = section["BackoffType"];
        if (!string.IsNullOrWhiteSpace(backoffValue) &&
            Enum.TryParse<BackoffType>(backoffValue.AsSpan().Trim(), ignoreCase: true, out var parsedBackoff) &&
            Enum.IsDefined(parsedBackoff))
        {
            options.BackoffType = parsedBackoff;
        }

        BindCommonOptions(section, options);
        return options;
    }

    /// <summary>
    /// Binds <see cref="CircuitBreakerStrategyOptions"/> from the given configuration section without using reflection.
    /// </summary>
    /// <param name="section">The configuration section.</param>
    /// <returns>A populated <see cref="CircuitBreakerStrategyOptions"/> instance.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="section"/> is <see langword="null"/>.</exception>
    public static CircuitBreakerStrategyOptions BindCircuitBreakerOptions(this IConfigurationSection section)
    {
        ArgumentNullException.ThrowIfNull(section);

        var options = new CircuitBreakerStrategyOptions();

        if (double.TryParse(section["FailureRatio"], NumberStyles.Float, CultureInfo.InvariantCulture, out var failureRatio) &&
            !double.IsNaN(failureRatio) &&
            !double.IsInfinity(failureRatio))
        {
            options.FailureRatio = failureRatio;
        }

        if (int.TryParse(section["MinimumThroughput"], NumberStyles.Integer, CultureInfo.InvariantCulture, out var minThroughput))
        {
            options.MinimumThroughput = minThroughput;
        }

        if (TryParseFormattedTimeSpan(section["SamplingDuration"], out var sampling))
        {
            options.SamplingDuration = sampling;
        }
        else if (TryParseSeconds(section["SamplingDurationSeconds"], out var samplingFromSec))
        {
            options.SamplingDuration = samplingFromSec;
        }

        if (TryParseFormattedTimeSpan(section["BreakDuration"], out var breakDuration))
        {
            options.BreakDuration = breakDuration;
        }
        else if (TryParseSeconds(section["BreakDurationSeconds"], out var breakFromSec))
        {
            options.BreakDuration = breakFromSec;
        }

        BindCommonOptions(section, options);
        return options;
    }

    /// <summary>
    /// Binds <see cref="TimeoutStrategyOptions"/> from the given configuration section without using reflection.
    /// </summary>
    /// <param name="section">The configuration section.</param>
    /// <returns>A populated <see cref="TimeoutStrategyOptions"/> instance.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="section"/> is <see langword="null"/>.</exception>
    public static TimeoutStrategyOptions BindTimeoutOptions(this IConfigurationSection section)
    {
        ArgumentNullException.ThrowIfNull(section);

        var options = new TimeoutStrategyOptions();

        if (TryParseFormattedTimeSpan(section["Timeout"], out var timeout))
        {
            options.Timeout = timeout;
        }
        else if (TryParseSeconds(section["TimeoutSeconds"], out var timeoutFromSec))
        {
            options.Timeout = timeoutFromSec;
        }
        else if (TryParseMilliseconds(section["TimeoutMilliseconds"], out var timeoutFromMs))
        {
            options.Timeout = timeoutFromMs;
        }

        BindCommonOptions(section, options);
        return options;
    }

    /// <summary>
    /// Binds <see cref="RateLimiterStrategyOptions"/> from the given configuration section without using reflection.
    /// </summary>
    /// <param name="section">The configuration section.</param>
    /// <returns>A populated <see cref="RateLimiterStrategyOptions"/> instance.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="section"/> is <see langword="null"/>.</exception>
    public static RateLimiterStrategyOptions BindRateLimiterOptions(this IConfigurationSection section)
    {
        ArgumentNullException.ThrowIfNull(section);

        var options = new RateLimiterStrategyOptions();

        if (int.TryParse(section["PermitLimit"], NumberStyles.Integer, CultureInfo.InvariantCulture, out var permitLimit))
        {
            options.PermitLimit = permitLimit;
        }

        if (int.TryParse(section["QueueLimit"], NumberStyles.Integer, CultureInfo.InvariantCulture, out var queueLimit))
        {
            options.QueueLimit = queueLimit;
        }

        if (TryParseFormattedTimeSpan(section["Window"], out var window))
        {
            options.Window = window;
        }
        else if (TryParseSeconds(section["WindowSeconds"], out var windowFromSec))
        {
            options.Window = windowFromSec;
        }

        var limiterTypeValue = section["LimiterType"];
        if (!string.IsNullOrWhiteSpace(limiterTypeValue) &&
            Enum.TryParse<RateLimiterType>(limiterTypeValue.AsSpan().Trim(), ignoreCase: true, out var parsedLimiter) &&
            Enum.IsDefined(parsedLimiter))
        {
            options.LimiterType = parsedLimiter;
        }

        BindCommonOptions(section, options);
        return options;
    }

    private static void BindCommonOptions(IConfigurationSection section, ResilienceStrategyOptions options)
    {
        if (!string.IsNullOrWhiteSpace(section["Name"]))
        {
            options.Name = section["Name"];
        }

        if (int.TryParse(section["Order"], NumberStyles.Integer, CultureInfo.InvariantCulture, out var order))
        {
            options.Order = order;
        }
    }

    private static bool TryParseFormattedTimeSpan(string? rawValue, out TimeSpan result)
    {
        if (!string.IsNullOrWhiteSpace(rawValue))
        {
            var trimmed = rawValue.AsSpan().Trim();
            // Require explicit ':' time separator so bare integers ("30") are not misinterpreted as 30 days.
            if (trimmed.Contains(':') && TimeSpan.TryParse(trimmed, CultureInfo.InvariantCulture, out result))
            {
                return true;
            }
        }

        result = default;
        return false;
    }

    private static bool TryParseSeconds(string? rawValue, out TimeSpan result)
    {
        if (double.TryParse(rawValue, NumberStyles.Float, CultureInfo.InvariantCulture, out var seconds) &&
            !double.IsNaN(seconds) &&
            !double.IsInfinity(seconds) &&
            Math.Abs(seconds) <= _maxSafeTimeSpanSeconds)
        {
            result = TimeSpan.FromSeconds(seconds);
            return true;
        }

        result = default;
        return false;
    }

    private static bool TryParseMilliseconds(string? rawValue, out TimeSpan result)
    {
        if (double.TryParse(rawValue, NumberStyles.Float, CultureInfo.InvariantCulture, out var milliseconds) &&
            !double.IsNaN(milliseconds) &&
            !double.IsInfinity(milliseconds) &&
            Math.Abs(milliseconds) <= _maxSafeTimeSpanMilliseconds)
        {
            result = TimeSpan.FromMilliseconds(milliseconds);
            return true;
        }

        result = default;
        return false;
    }
}
