// Copyright © Erickson Lopez. MIT License.
using System;
using EricksonLopez.Resilience.Builder;
using EricksonLopez.Resilience.Classification;
using EricksonLopez.Resilience.Options;

namespace EricksonLopez.Resilience.Extensions;

/// <summary>
/// Provides extension methods for <see cref="IResiliencePipelineBuilder"/> to configure common resilience patterns.
/// </summary>
public static class ResiliencePipelineBuilderExtensions
{
    /// <summary>
    /// Appends a retry stage evaluating <see cref="EricksonLopez.Result.Result{T}"/>,
    /// <see cref="EricksonLopez.Result.Result"/>, and domain errors via <paramref name="classifier"/>.
    /// </summary>
    /// <param name="builder">Target pipeline builder.</param>
    /// <param name="configure">Optional delegate applied after binding <see cref="RetryStrategyOptions.ShouldHandleException"/> and <see cref="RetryStrategyOptions.ShouldHandleResult"/>.</param>
    /// <param name="classifier">Classifier deciding retryability; defaults to <see cref="ResultRetryClassifier.Instance"/> when <see langword="null"/>.</param>
    /// <returns>The same <paramref name="builder"/> instance for fluent chaining.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="builder"/> is <see langword="null"/>.</exception>
    public static IResiliencePipelineBuilder AddResultRetry(
        this IResiliencePipelineBuilder builder,
        Action<RetryStrategyOptions>? configure = null,
        IResultRetryClassifier? classifier = null)
    {
        ArgumentNullException.ThrowIfNull(builder);

        var activeClassifier = classifier ?? ResultRetryClassifier.Instance;
        var options = new RetryStrategyOptions
        {
            ShouldHandleException = ex => activeClassifier.ClassifyException(ex) == RetryabilityDecision.Retry,
            ShouldHandleResult = res => activeClassifier.ClassifyResult(res) == RetryabilityDecision.Retry
        };

        configure?.Invoke(options);
        return builder.AddRetry(options);
    }

    /// <summary>
    /// Appends a retry stage evaluating <see cref="EricksonLopez.Result.Result{T}"/>,
    /// <see cref="EricksonLopez.Result.Result"/>, and domain errors via <paramref name="classifier"/> to a typed pipeline.
    /// </summary>
    /// <typeparam name="TResult">Return type produced by operations in the typed pipeline.</typeparam>
    /// <param name="builder">Target typed pipeline builder.</param>
    /// <param name="configure">Optional delegate applied after binding classification predicates.</param>
    /// <param name="classifier">Classifier deciding retryability; defaults to <see cref="ResultRetryClassifier.Instance"/> when <see langword="null"/>.</param>
    /// <returns>The same <paramref name="builder"/> instance for fluent chaining.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="builder"/> is <see langword="null"/>.</exception>
    public static ResiliencePipelineBuilder<TResult> AddResultRetry<TResult>(
        this ResiliencePipelineBuilder<TResult> builder,
        Action<RetryStrategyOptions>? configure = null,
        IResultRetryClassifier? classifier = null)
    {
        ArgumentNullException.ThrowIfNull(builder);

        var activeClassifier = classifier ?? ResultRetryClassifier.Instance;
        var options = new RetryStrategyOptions
        {
            ShouldHandleException = ex => activeClassifier.ClassifyException(ex) == RetryabilityDecision.Retry,
            ShouldHandleResult = res => activeClassifier.ClassifyResult(res) == RetryabilityDecision.Retry
        };

        configure?.Invoke(options);
        return builder.AddRetry(options);
    }

    /// <summary>
    /// Appends the standard preset: 30s timeout, 3 result-aware retries with 1s exponential-jitter backoff, and a result-aware circuit breaker.
    /// </summary>
    /// <param name="builder">Target pipeline builder.</param>
    /// <returns>The same <paramref name="builder"/> instance for fluent chaining.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="builder"/> is <see langword="null"/>.</exception>
    public static IResiliencePipelineBuilder AddStandardResilience(this IResiliencePipelineBuilder builder)
    {
        return builder
            .AddTimeout(TimeSpan.FromSeconds(30))
            .AddResultRetry(opt =>
            {
                opt.MaxRetryAttempts = 3;
                opt.Delay = TimeSpan.FromSeconds(1);
                opt.BackoffType = BackoffType.ExponentialWithJitter;
            })
            .AddCircuitBreaker(new CircuitBreakerStrategyOptions
            {
                ShouldHandleResult = static res => ResultRetryClassifier.Instance.ClassifyResult(res) == RetryabilityDecision.Retry
            });
    }

    /// <summary>
    /// Appends the standard preset (30s timeout, 3 result-aware retries with 1s exponential-jitter backoff, and circuit breaker) to a typed pipeline.
    /// </summary>
    /// <typeparam name="TResult">Return type produced by operations in the typed pipeline.</typeparam>
    /// <param name="builder">Target typed pipeline builder.</param>
    /// <returns>The same <paramref name="builder"/> instance for fluent chaining.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="builder"/> is <see langword="null"/>.</exception>
    public static ResiliencePipelineBuilder<TResult> AddStandardResilience<TResult>(this ResiliencePipelineBuilder<TResult> builder)
    {
        return builder
            .AddTimeout(TimeSpan.FromSeconds(30))
            .AddResultRetry(opt =>
            {
                opt.MaxRetryAttempts = 3;
                opt.Delay = TimeSpan.FromSeconds(1);
                opt.BackoffType = BackoffType.ExponentialWithJitter;
            })
            .AddCircuitBreaker(new CircuitBreakerStrategyOptions
            {
                ShouldHandleResult = static res => ResultRetryClassifier.Instance.ClassifyResult(res) == RetryabilityDecision.Retry
            });
    }

    /// <summary>
    /// Appends a database preset: overall timeout (default 15s) paired with exponential-jitter retries (200ms initial, 2s max delay) for transient faults.
    /// </summary>
    /// <param name="builder">Target pipeline builder.</param>
    /// <param name="timeout">Overall execution timeout; defaults to 15 seconds when <see langword="null"/>.</param>
    /// <param name="maxRetries">Maximum retry attempts after the initial execution; defaults to 3.</param>
    /// <returns>The same <paramref name="builder"/> instance for fluent chaining.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="builder"/> is <see langword="null"/>.</exception>
    /// <exception cref="Exceptions.ResilienceConfigurationException"><paramref name="timeout"/> is less than or equal to <see cref="TimeSpan.Zero"/>, or <paramref name="maxRetries"/> is negative.</exception>
    public static IResiliencePipelineBuilder AddDatabaseResilience(
        this IResiliencePipelineBuilder builder,
        TimeSpan? timeout = null,
        int maxRetries = 3)
    {
        return builder
            .AddTimeout(timeout ?? TimeSpan.FromSeconds(15))
            .AddResultRetry(opt =>
            {
                opt.MaxRetryAttempts = maxRetries;
                opt.Delay = TimeSpan.FromMilliseconds(200);
                opt.BackoffType = BackoffType.ExponentialWithJitter;
                opt.MaxDelay = TimeSpan.FromSeconds(2);
            });
    }

    /// <summary>
    /// Appends a database preset (default 15s timeout and 200ms..2s exponential-jitter retries) to a typed pipeline.
    /// </summary>
    /// <typeparam name="TResult">Return type produced by operations in the typed pipeline.</typeparam>
    /// <param name="builder">Target typed pipeline builder.</param>
    /// <param name="timeout">Overall execution timeout; defaults to 15 seconds when <see langword="null"/>.</param>
    /// <param name="maxRetries">Maximum retry attempts after the initial execution; defaults to 3.</param>
    /// <returns>The same <paramref name="builder"/> instance for fluent chaining.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="builder"/> is <see langword="null"/>.</exception>
    /// <exception cref="Exceptions.ResilienceConfigurationException"><paramref name="timeout"/> is less than or equal to <see cref="TimeSpan.Zero"/>, or <paramref name="maxRetries"/> is negative.</exception>
    public static ResiliencePipelineBuilder<TResult> AddDatabaseResilience<TResult>(
        this ResiliencePipelineBuilder<TResult> builder,
        TimeSpan? timeout = null,
        int maxRetries = 3)
    {
        return builder
            .AddTimeout(timeout ?? TimeSpan.FromSeconds(15))
            .AddResultRetry(opt =>
            {
                opt.MaxRetryAttempts = maxRetries;
                opt.Delay = TimeSpan.FromMilliseconds(200);
                opt.BackoffType = BackoffType.ExponentialWithJitter;
                opt.MaxDelay = TimeSpan.FromSeconds(2);
            });
    }

    /// <summary>
    /// Appends a timeout enforcement stage using <paramref name="timeout"/> as the stage deadline.
    /// </summary>
    /// <param name="builder">Target pipeline builder.</param>
    /// <param name="timeout">Positive timeout duration enforced per attempt or outer pipeline execution.</param>
    /// <returns>The same <paramref name="builder"/> instance for fluent chaining.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="builder"/> is <see langword="null"/>.</exception>
    /// <exception cref="Exceptions.ResilienceConfigurationException"><paramref name="timeout"/> is less than or equal to <see cref="TimeSpan.Zero"/>.</exception>
    public static IResiliencePipelineBuilder AddTimeout(
        this IResiliencePipelineBuilder builder,
        TimeSpan timeout)
    {
        ArgumentNullException.ThrowIfNull(builder);

        return builder.AddTimeout(new TimeoutStrategyOptions { Timeout = timeout });
    }

    /// <summary>
    /// Appends a timeout enforcement stage using <paramref name="timeout"/> to a typed pipeline.
    /// </summary>
    /// <typeparam name="TResult">Return type produced by operations in the typed pipeline.</typeparam>
    /// <param name="builder">Target typed pipeline builder.</param>
    /// <param name="timeout">Positive timeout duration enforced per attempt or outer pipeline execution.</param>
    /// <returns>The same <paramref name="builder"/> instance for fluent chaining.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="builder"/> is <see langword="null"/>.</exception>
    /// <exception cref="Exceptions.ResilienceConfigurationException"><paramref name="timeout"/> is less than or equal to <see cref="TimeSpan.Zero"/>.</exception>
    public static ResiliencePipelineBuilder<TResult> AddTimeout<TResult>(
        this ResiliencePipelineBuilder<TResult> builder,
        TimeSpan timeout)
    {
        ArgumentNullException.ThrowIfNull(builder);

        return builder.AddTimeout(new TimeoutStrategyOptions { Timeout = timeout });
    }

    /// <summary>
    /// Appends a <see cref="RateLimiterType.Concurrency"/> bulkhead limiting simultaneous in-flight executions.
    /// </summary>
    /// <param name="builder">Target pipeline builder.</param>
    /// <param name="maxConcurrency">Positive permit count (<see cref="RateLimiterStrategyOptions.PermitLimit"/>).</param>
    /// <param name="maxQueue">Maximum waiting callers (<see cref="RateLimiterStrategyOptions.QueueLimit"/>); 0 rejects excess load immediately.</param>
    /// <returns>The same <paramref name="builder"/> instance for fluent chaining.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="builder"/> is <see langword="null"/>.</exception>
    /// <exception cref="Exceptions.ResilienceConfigurationException"><paramref name="maxConcurrency"/> is less than or equal to zero, or <paramref name="maxQueue"/> is negative.</exception>
    public static IResiliencePipelineBuilder AddBulkhead(
        this IResiliencePipelineBuilder builder,
        int maxConcurrency,
        int maxQueue = 0)
    {
        ArgumentNullException.ThrowIfNull(builder);
        return builder.AddRateLimiter(new RateLimiterStrategyOptions
        {
            LimiterType = RateLimiterType.Concurrency,
            PermitLimit = maxConcurrency,
            QueueLimit = maxQueue
        });
    }

    /// <summary>
    /// Appends a <see cref="RateLimiterType.Concurrency"/> limiter restricting simultaneous in-flight executions.
    /// </summary>
    /// <param name="builder">Target pipeline builder.</param>
    /// <param name="maxConcurrency">Positive permit count (<see cref="RateLimiterStrategyOptions.PermitLimit"/>).</param>
    /// <param name="maxQueue">Maximum waiting callers (<see cref="RateLimiterStrategyOptions.QueueLimit"/>); 0 rejects excess load immediately.</param>
    /// <returns>The same <paramref name="builder"/> instance for fluent chaining.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="builder"/> is <see langword="null"/>.</exception>
    /// <exception cref="Exceptions.ResilienceConfigurationException"><paramref name="maxConcurrency"/> is less than or equal to zero, or <paramref name="maxQueue"/> is negative.</exception>
    public static IResiliencePipelineBuilder AddConcurrencyLimiter(
        this IResiliencePipelineBuilder builder,
        int maxConcurrency,
        int maxQueue = 0)
    {
        return builder.AddBulkhead(maxConcurrency, maxQueue);
    }

    /// <summary>
    /// Appends a <see cref="RateLimiterType.Concurrency"/> bulkhead to a typed pipeline.
    /// </summary>
    /// <typeparam name="TResult">Return type produced by operations in the typed pipeline.</typeparam>
    /// <param name="builder">Target typed pipeline builder.</param>
    /// <param name="maxConcurrency">Positive permit count (<see cref="RateLimiterStrategyOptions.PermitLimit"/>).</param>
    /// <param name="maxQueue">Maximum waiting callers (<see cref="RateLimiterStrategyOptions.QueueLimit"/>); 0 rejects excess load immediately.</param>
    /// <returns>The same <paramref name="builder"/> instance for fluent chaining.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="builder"/> is <see langword="null"/>.</exception>
    /// <exception cref="Exceptions.ResilienceConfigurationException"><paramref name="maxConcurrency"/> is less than or equal to zero, or <paramref name="maxQueue"/> is negative.</exception>
    public static ResiliencePipelineBuilder<TResult> AddBulkhead<TResult>(
        this ResiliencePipelineBuilder<TResult> builder,
        int maxConcurrency,
        int maxQueue = 0)
    {
        ArgumentNullException.ThrowIfNull(builder);
        return builder.AddRateLimiter(new RateLimiterStrategyOptions
        {
            LimiterType = RateLimiterType.Concurrency,
            PermitLimit = maxConcurrency,
            QueueLimit = maxQueue
        });
    }

    /// <summary>
    /// Appends a <see cref="RateLimiterType.Concurrency"/> limiter to a typed pipeline.
    /// </summary>
    /// <typeparam name="TResult">Return type produced by operations in the typed pipeline.</typeparam>
    /// <param name="builder">Target typed pipeline builder.</param>
    /// <param name="maxConcurrency">Positive permit count (<see cref="RateLimiterStrategyOptions.PermitLimit"/>).</param>
    /// <param name="maxQueue">Maximum waiting callers (<see cref="RateLimiterStrategyOptions.QueueLimit"/>); 0 rejects excess load immediately.</param>
    /// <returns>The same <paramref name="builder"/> instance for fluent chaining.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="builder"/> is <see langword="null"/>.</exception>
    /// <exception cref="Exceptions.ResilienceConfigurationException"><paramref name="maxConcurrency"/> is less than or equal to zero, or <paramref name="maxQueue"/> is negative.</exception>
    public static ResiliencePipelineBuilder<TResult> AddConcurrencyLimiter<TResult>(
        this ResiliencePipelineBuilder<TResult> builder,
        int maxConcurrency,
        int maxQueue = 0)
    {
        return builder.AddBulkhead(maxConcurrency, maxQueue);
    }
}
