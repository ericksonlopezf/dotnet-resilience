// Copyright © Erickson Lopez. MIT License.
using System;
using System.Collections.Generic;
using EricksonLopez.Resilience.Exceptions;
using EricksonLopez.Resilience.Options;

namespace EricksonLopez.Resilience;

/// <summary>
/// Defines a builder for configuring and assembling resilience strategies into an executable pipeline.
/// </summary>
public interface IResiliencePipelineBuilder
{
    /// <summary>
    /// Gets the unique name of the pipeline being built.
    /// </summary>
    string Name { get; }

    /// <summary>
    /// Gets the collection of configured strategy options in order of addition.
    /// </summary>
    IReadOnlyList<ResilienceStrategyOptions> Strategies { get; }

    /// <summary>Appends a prevalidated retry strategy stage to the pipeline.</summary>
    /// <param name="options">Retry thresholds and backoff parameters.</param>
    /// <returns>This <see cref="IResiliencePipelineBuilder"/> instance for fluent chaining.</returns>
    IResiliencePipelineBuilder AddRetry(RetryStrategyOptions options);

    /// <summary>Appends a retry strategy stage configured via <paramref name="configure"/>.</summary>
    /// <param name="configure">Delegate mutating default <see cref="RetryStrategyOptions"/> prior to validation.</param>
    /// <returns>This <see cref="IResiliencePipelineBuilder"/> instance for fluent chaining.</returns>
    IResiliencePipelineBuilder AddRetry(Action<RetryStrategyOptions> configure);

    /// <summary>Appends a circuit breaker strategy stage to the pipeline.</summary>
    /// <param name="options">Failure ratio, sampling duration, and break duration settings.</param>
    /// <returns>This <see cref="IResiliencePipelineBuilder"/> instance for fluent chaining.</returns>
    IResiliencePipelineBuilder AddCircuitBreaker(CircuitBreakerStrategyOptions options);

    /// <summary>Appends a circuit breaker strategy stage configured via <paramref name="configure"/>.</summary>
    /// <param name="configure">Delegate mutating default <see cref="CircuitBreakerStrategyOptions"/> prior to validation.</param>
    /// <returns>This <see cref="IResiliencePipelineBuilder"/> instance for fluent chaining.</returns>
    IResiliencePipelineBuilder AddCircuitBreaker(Action<CircuitBreakerStrategyOptions> configure);

    /// <summary>Appends a timeout enforcement stage to the pipeline.</summary>
    /// <param name="options">Execution timeout duration and cancellation callback settings.</param>
    /// <returns>This <see cref="IResiliencePipelineBuilder"/> instance for fluent chaining.</returns>
    IResiliencePipelineBuilder AddTimeout(TimeoutStrategyOptions options);

    /// <summary>Appends a timeout enforcement stage configured via <paramref name="configure"/>.</summary>
    /// <param name="configure">Delegate mutating default <see cref="TimeoutStrategyOptions"/> prior to validation.</param>
    /// <returns>This <see cref="IResiliencePipelineBuilder"/> instance for fluent chaining.</returns>
    IResiliencePipelineBuilder AddTimeout(Action<TimeoutStrategyOptions> configure);

    /// <summary>Appends a rate-limiter admission control stage to the pipeline.</summary>
    /// <param name="options">Concurrency, sliding-window, or token-bucket admission limits.</param>
    /// <returns>This <see cref="IResiliencePipelineBuilder"/> instance for fluent chaining.</returns>
    IResiliencePipelineBuilder AddRateLimiter(RateLimiterStrategyOptions options);

    /// <summary>Appends a rate-limiter admission control stage configured via <paramref name="configure"/>.</summary>
    /// <param name="configure">Delegate mutating default <see cref="RateLimiterStrategyOptions"/> prior to validation.</param>
    /// <returns>This <see cref="IResiliencePipelineBuilder"/> instance for fluent chaining.</returns>
    IResiliencePipelineBuilder AddRateLimiter(Action<RateLimiterStrategyOptions> configure);

    /// <summary>Appends a hedging stage to the untyped pipeline (falls back to sequential retry; use typed pipeline for parallel hedging).</summary>
    /// <param name="options">Hedging delay and retry limit configuration.</param>
    /// <returns>This <see cref="IResiliencePipelineBuilder"/> instance for fluent chaining.</returns>
    /// <remarks>
    /// Untyped hedging cannot perform concurrent speculative executions in Polly v8 and falls back to sequential retry. Use <c>ResiliencePipelineBuilder&lt;TResult&gt;.AddHedging</c> instead for parallel hedging.
    /// </remarks>
    /// <exception cref="ArgumentNullException"><paramref name="options"/> is <see langword="null"/>.</exception>
    /// <exception cref="ResilienceConfigurationException"><paramref name="options"/> fails validation invariants.</exception>
    IResiliencePipelineBuilder AddHedging(HedgingStrategyOptions options);

    /// <summary>Appends a hedging stage configured via <paramref name="configure"/> to the untyped pipeline.</summary>
    /// <param name="configure">Delegate mutating default <see cref="HedgingStrategyOptions"/> prior to validation.</param>
    /// <returns>This <see cref="IResiliencePipelineBuilder"/> instance for fluent chaining.</returns>
    /// <remarks>
    /// Untyped hedging cannot perform concurrent speculative executions in Polly v8 and falls back to sequential retry. Use <c>ResiliencePipelineBuilder&lt;TResult&gt;.AddHedging</c> instead for parallel hedging.
    /// </remarks>
    /// <exception cref="ArgumentNullException"><paramref name="configure"/> is <see langword="null"/>.</exception>
    /// <exception cref="ResilienceConfigurationException">The configured <see cref="HedgingStrategyOptions"/> fails validation invariants.</exception>
    IResiliencePipelineBuilder AddHedging(Action<HedgingStrategyOptions> configure);

    /// <summary>Compiles the configured stages into an immutable executable <see cref="IResiliencePipeline"/>.</summary>
    /// <returns>Compiled resilience pipeline executing configured stages in declaration order.</returns>
    IResiliencePipeline Build();
}
