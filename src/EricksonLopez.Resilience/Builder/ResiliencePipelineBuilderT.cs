// Copyright © Erickson Lopez. MIT License.
using System;
using System.Collections.Generic;
using EricksonLopez.Resilience.Exceptions;
using EricksonLopez.Resilience.Options;

namespace EricksonLopez.Resilience.Builder;

/// <summary>
/// Provides a strongly-typed resilience pipeline builder for accumulating, configuring, and compiling typed resilience strategies.
/// </summary>
/// <typeparam name="TResult">The result type returned by resilient operations executed through this pipeline.</typeparam>
public sealed class ResiliencePipelineBuilder<TResult>
{
    private readonly List<ResilienceStrategyOptions> _strategies = new();

    /// <summary>
    /// Initializes a new instance of the <see cref="ResiliencePipelineBuilder{TResult}"/> class.
    /// </summary>
    /// <param name="name">The unique logical name of the pipeline.</param>
    /// <exception cref="ArgumentException"><paramref name="name"/> is <see langword="null"/> or whitespace.</exception>
    public ResiliencePipelineBuilder(string name)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(name);
        Name = name;
    }

    /// <summary>
    /// Gets the unique logical name of the pipeline.
    /// </summary>
    public string Name { get; }

    /// <summary>
    /// Gets the list of configured resilience strategies in execution order.
    /// </summary>
    public IReadOnlyList<ResilienceStrategyOptions> Strategies => _strategies;

    /// <summary>
    /// Adds a retry resilience strategy to the typed pipeline.
    /// </summary>
    /// <param name="options">The retry strategy options.</param>
    /// <returns>The builder instance for fluent chaining.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="options"/> is <see langword="null"/>.</exception>
    /// <exception cref="ResilienceConfigurationException">The retry configuration options are invalid.</exception>
    public ResiliencePipelineBuilder<TResult> AddRetry(RetryStrategyOptions options)
    {
        ArgumentNullException.ThrowIfNull(options);
        ResilienceStrategyValidator.ValidateRetryOptions(options);
        _strategies.Add(options);
        return this;
    }

    /// <summary>
    /// Appends a retry strategy stage configured via <paramref name="configure"/> to the typed pipeline in declaration order.
    /// </summary>
    /// <param name="configure">Delegate mutating default <see cref="RetryStrategyOptions"/> before validation and pipeline registration.</param>
    /// <returns>This <see cref="ResiliencePipelineBuilder{TResult}"/> instance for chaining subsequent stages.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="configure"/> is <see langword="null"/>.</exception>
    /// <exception cref="ResilienceConfigurationException">The configured retry options fail validation.</exception>
    public ResiliencePipelineBuilder<TResult> AddRetry(Action<RetryStrategyOptions> configure)
    {
        ArgumentNullException.ThrowIfNull(configure);
        var options = new RetryStrategyOptions();
        configure(options);
        return AddRetry(options);
    }

    /// <summary>
    /// Appends a circuit breaker strategy stage to the typed pipeline in declaration order.
    /// </summary>
    /// <param name="options">Validated circuit breaker thresholds and sampling configuration; must not be <see langword="null"/>.</param>
    /// <returns>This <see cref="ResiliencePipelineBuilder{TResult}"/> instance for chaining subsequent stages.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="options"/> is <see langword="null"/>.</exception>
    /// <exception cref="ResilienceConfigurationException">The circuit breaker configuration options fail validation.</exception>
    public ResiliencePipelineBuilder<TResult> AddCircuitBreaker(CircuitBreakerStrategyOptions options)
    {
        ArgumentNullException.ThrowIfNull(options);
        ResilienceStrategyValidator.ValidateCircuitBreakerOptions(options);
        _strategies.Add(options);
        return this;
    }

    /// <summary>
    /// Appends a circuit breaker strategy stage configured via <paramref name="configure"/> to the typed pipeline.
    /// </summary>
    /// <param name="configure">Delegate mutating default <see cref="CircuitBreakerStrategyOptions"/> before validation and pipeline registration.</param>
    /// <returns>This <see cref="ResiliencePipelineBuilder{TResult}"/> instance for chaining subsequent stages.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="configure"/> is <see langword="null"/>.</exception>
    /// <exception cref="ResilienceConfigurationException">The configured circuit breaker options fail validation.</exception>
    public ResiliencePipelineBuilder<TResult> AddCircuitBreaker(Action<CircuitBreakerStrategyOptions> configure)
    {
        ArgumentNullException.ThrowIfNull(configure);
        var options = new CircuitBreakerStrategyOptions();
        configure(options);
        return AddCircuitBreaker(options);
    }

    /// <summary>
    /// Appends a timeout enforcement stage to the typed pipeline in declaration order.
    /// </summary>
    /// <param name="options">Validated timeout duration and cancellation callbacks; must not be <see langword="null"/>.</param>
    /// <returns>This <see cref="ResiliencePipelineBuilder{TResult}"/> instance for chaining subsequent stages.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="options"/> is <see langword="null"/>.</exception>
    /// <exception cref="ResilienceConfigurationException">The timeout configuration options fail validation.</exception>
    public ResiliencePipelineBuilder<TResult> AddTimeout(TimeoutStrategyOptions options)
    {
        ArgumentNullException.ThrowIfNull(options);
        ResilienceStrategyValidator.ValidateTimeoutOptions(options);
        _strategies.Add(options);
        return this;
    }

    /// <summary>
    /// Appends a timeout enforcement stage configured via <paramref name="configure"/> to the typed pipeline.
    /// </summary>
    /// <param name="configure">Delegate mutating default <see cref="TimeoutStrategyOptions"/> before validation and pipeline registration.</param>
    /// <returns>This <see cref="ResiliencePipelineBuilder{TResult}"/> instance for chaining subsequent stages.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="configure"/> is <see langword="null"/>.</exception>
    /// <exception cref="ResilienceConfigurationException">The configured timeout options fail validation.</exception>
    public ResiliencePipelineBuilder<TResult> AddTimeout(Action<TimeoutStrategyOptions> configure)
    {
        ArgumentNullException.ThrowIfNull(configure);
        var options = new TimeoutStrategyOptions();
        configure(options);
        return AddTimeout(options);
    }

    /// <summary>
    /// Appends a rate-limiter admission control stage to the typed pipeline in declaration order.
    /// </summary>
    /// <param name="options">Validated concurrency, sliding-window, or token-bucket limits; must not be <see langword="null"/>.</param>
    /// <returns>This <see cref="ResiliencePipelineBuilder{TResult}"/> instance for chaining subsequent stages.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="options"/> is <see langword="null"/>.</exception>
    /// <exception cref="ResilienceConfigurationException">The rate limiter configuration options fail validation.</exception>
    public ResiliencePipelineBuilder<TResult> AddRateLimiter(RateLimiterStrategyOptions options)
    {
        ArgumentNullException.ThrowIfNull(options);
        ResilienceStrategyValidator.ValidateRateLimiterOptions(options);
        _strategies.Add(options);
        return this;
    }

    /// <summary>
    /// Appends a rate-limiter admission control stage configured via <paramref name="configure"/> to the typed pipeline.
    /// </summary>
    /// <param name="configure">Delegate mutating default <see cref="RateLimiterStrategyOptions"/> before validation and pipeline registration.</param>
    /// <returns>This <see cref="ResiliencePipelineBuilder{TResult}"/> instance for chaining subsequent stages.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="configure"/> is <see langword="null"/>.</exception>
    /// <exception cref="ResilienceConfigurationException">The configured rate limiter options fail validation.</exception>
    public ResiliencePipelineBuilder<TResult> AddRateLimiter(Action<RateLimiterStrategyOptions> configure)
    {
        ArgumentNullException.ThrowIfNull(configure);
        var options = new RateLimiterStrategyOptions();
        configure(options);
        return AddRateLimiter(options);
    }

    /// <summary>
    /// Appends a typed fallback stage producing an alternate <typeparamref name="TResult"/> on handled faults or predicate matches.
    /// </summary>
    /// <param name="options">Validated fallback configuration containing a non-null <see cref="FallbackStrategyOptions{TResult}.FallbackAction"/>.</param>
    /// <returns>This <see cref="ResiliencePipelineBuilder{TResult}"/> instance for chaining subsequent stages.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="options"/> is <see langword="null"/>.</exception>
    /// <exception cref="ResilienceConfigurationException"><see cref="FallbackStrategyOptions{TResult}.FallbackAction"/> is <see langword="null"/>.</exception>
    public ResiliencePipelineBuilder<TResult> AddFallback(FallbackStrategyOptions<TResult> options)
    {
        ArgumentNullException.ThrowIfNull(options);
        ResilienceStrategyValidator.ValidateFallbackOptions(options);

        _strategies.Add(options);
        return this;
    }

    /// <summary>
    /// Appends a typed fallback stage configured via <paramref name="configure"/> to the pipeline.
    /// </summary>
    /// <param name="configure">Delegate mutating default <see cref="FallbackStrategyOptions{TResult}"/> before validation and pipeline registration.</param>
    /// <returns>This <see cref="ResiliencePipelineBuilder{TResult}"/> instance for chaining subsequent stages.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="configure"/> is <see langword="null"/>.</exception>
    /// <exception cref="ResilienceConfigurationException"><see cref="FallbackStrategyOptions{TResult}.FallbackAction"/> is <see langword="null"/>.</exception>
    public ResiliencePipelineBuilder<TResult> AddFallback(Action<FallbackStrategyOptions<TResult>> configure)
    {
        ArgumentNullException.ThrowIfNull(configure);
        var options = new FallbackStrategyOptions<TResult>();
        configure(options);
        return AddFallback(options);
    }

    /// <summary>
    /// Appends a parallel speculative hedging stage to the typed pipeline in declaration order.
    /// </summary>
    /// <param name="options">Validated hedging delay, max-attempts, and generator delegate configuration; must not be <see langword="null"/>.</param>
    /// <returns>This <see cref="ResiliencePipelineBuilder{TResult}"/> instance for chaining subsequent stages.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="options"/> is <see langword="null"/>.</exception>
    /// <exception cref="ResilienceConfigurationException">The hedging configuration options fail validation.</exception>
    public ResiliencePipelineBuilder<TResult> AddHedging(HedgingStrategyOptions<TResult> options)
    {
        ArgumentNullException.ThrowIfNull(options);
        ResilienceStrategyValidator.ValidateHedgingOptions(options);
        _strategies.Add(options);
        return this;
    }

    /// <summary>
    /// Appends a parallel speculative hedging stage configured via <paramref name="configure"/> to the typed pipeline.
    /// </summary>
    /// <param name="configure">Delegate mutating default <see cref="HedgingStrategyOptions{TResult}"/> before validation and pipeline registration.</param>
    /// <returns>This <see cref="ResiliencePipelineBuilder{TResult}"/> instance for chaining subsequent stages.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="configure"/> is <see langword="null"/>.</exception>
    /// <exception cref="ResilienceConfigurationException">The configured hedging options fail validation.</exception>
    public ResiliencePipelineBuilder<TResult> AddHedging(Action<HedgingStrategyOptions<TResult>> configure)
    {
        ArgumentNullException.ThrowIfNull(configure);
        var options = new HedgingStrategyOptions<TResult>();
        configure(options);
        return AddHedging(options);
    }

    /// <summary>
    /// Compiles the configured strategies into an executable <see cref="IResiliencePipeline{TResult}"/>.
    /// </summary>
    /// <returns>The compiled typed resilience pipeline.</returns>
    /// <exception cref="InvalidOperationException">No typed pipeline compilation factory has been registered for <typeparamref name="TResult"/>.</exception>
    public IResiliencePipeline<TResult> Build()
    {
        return ResiliencePipelineBuilder.CompileTyped(this);
    }
}
