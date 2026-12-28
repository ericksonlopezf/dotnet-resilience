// Copyright © Erickson Lopez. MIT License.
using System;
using System.Threading;
using System.Threading.Tasks;

namespace EricksonLopez.Resilience;

/// <summary>
/// Defines the primary resilience execution facade for the EricksonLopez ecosystem.
/// </summary>
/// <remarks>
/// Application services and handlers inject this abstraction to execute operations under declared, named resilience policies
/// without depending directly on concrete execution engines or infrastructure implementations.
/// </remarks>
public interface IResilienceExecutor
{
    /// <summary>
    /// Executes an asynchronous operation that yields a value under the specified resilience policy using an explicit context.
    /// </summary>
    /// <typeparam name="TResult">The return type of the operation.</typeparam>
    /// <param name="policyName">The name of the registered resilience policy to apply.</param>
    /// <param name="operation">The asynchronous operation accepting the execution context.</param>
    /// <param name="context">The resilience context containing metadata and telemetry context.</param>
    /// <param name="cancellationToken">A token that can be used to cancel the asynchronous operation.</param>
    /// <returns>A <see cref="ValueTask{TResult}"/> representing the asynchronous (or synchronously completed) operation. The result contains the value produced by <paramref name="operation"/>.</returns>
    /// <exception cref="Exceptions.CircuitBrokenException">The circuit breaker rejected the operation because the circuit is open.</exception>
    /// <exception cref="Exceptions.ResilienceTimeoutException">The operation timed out according to the configured timeout limit.</exception>
    /// <exception cref="Exceptions.RateLimitRejectedException">The rate limiter rejected the operation due to limit exhaustion.</exception>
    /// <exception cref="Exceptions.ResiliencePolicyNotFoundException">No policy was registered under the specified <paramref name="policyName"/>.</exception>
    /// <exception cref="ArgumentNullException"><paramref name="operation"/> or <paramref name="context"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentException"><paramref name="policyName"/> is <see langword="null"/> or whitespace.</exception>
    ValueTask<TResult> ExecuteAsync<TResult>(
        string policyName,
        Func<ResilienceContext, ValueTask<TResult>> operation,
        ResilienceContext context,
        CancellationToken cancellationToken = default);

    /// <summary>
    /// Executes an asynchronous operation that yields a value under the specified resilience policy.
    /// </summary>
    /// <typeparam name="TResult">The return type of the operation.</typeparam>
    /// <param name="policyName">The name of the registered resilience policy to apply.</param>
    /// <param name="operation">The asynchronous operation accepting a cancellation token.</param>
    /// <param name="cancellationToken">A token that can be used to cancel the asynchronous operation.</param>
    /// <returns>A <see cref="ValueTask{TResult}"/> representing the asynchronous (or synchronously completed) operation. The result contains the value produced by <paramref name="operation"/>.</returns>
    /// <exception cref="Exceptions.CircuitBrokenException">The circuit breaker rejected the operation because the circuit is open.</exception>
    /// <exception cref="Exceptions.ResilienceTimeoutException">The operation timed out according to the configured timeout limit.</exception>
    /// <exception cref="Exceptions.RateLimitRejectedException">The rate limiter rejected the operation due to limit exhaustion.</exception>
    /// <exception cref="Exceptions.ResiliencePolicyNotFoundException">No policy was registered under the specified <paramref name="policyName"/>.</exception>
    /// <exception cref="ArgumentNullException"><paramref name="operation"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentException"><paramref name="policyName"/> is <see langword="null"/> or whitespace.</exception>
    ValueTask<TResult> ExecuteAsync<TResult>(
        string policyName,
        Func<CancellationToken, ValueTask<TResult>> operation,
        CancellationToken cancellationToken = default);

    /// <summary>
    /// Executes an asynchronous action without a return value under the specified resilience policy using an explicit context.
    /// </summary>
    /// <param name="policyName">The name of the registered resilience policy to apply.</param>
    /// <param name="operation">The asynchronous action accepting the execution context.</param>
    /// <param name="context">The resilience context containing metadata and telemetry context.</param>
    /// <param name="cancellationToken">A token that can be used to cancel the asynchronous operation.</param>
    /// <returns>A <see cref="ValueTask"/> representing the asynchronous (or synchronously completed) operation.</returns>
    /// <exception cref="Exceptions.CircuitBrokenException">The circuit breaker rejected the operation because the circuit is open.</exception>
    /// <exception cref="Exceptions.ResilienceTimeoutException">The operation timed out according to the configured timeout limit.</exception>
    /// <exception cref="Exceptions.RateLimitRejectedException">The rate limiter rejected the operation due to limit exhaustion.</exception>
    /// <exception cref="Exceptions.ResiliencePolicyNotFoundException">No policy was registered under the specified <paramref name="policyName"/>.</exception>
    /// <exception cref="ArgumentNullException"><paramref name="operation"/> or <paramref name="context"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentException"><paramref name="policyName"/> is <see langword="null"/> or whitespace.</exception>
    ValueTask ExecuteAsync(
        string policyName,
        Func<ResilienceContext, ValueTask> operation,
        ResilienceContext context,
        CancellationToken cancellationToken = default);

    /// <summary>
    /// Executes an asynchronous action without a return value under the specified resilience policy.
    /// </summary>
    /// <param name="policyName">The name of the registered resilience policy to apply.</param>
    /// <param name="operation">The asynchronous action accepting a cancellation token.</param>
    /// <param name="cancellationToken">A token that can be used to cancel the asynchronous operation.</param>
    /// <returns>A <see cref="ValueTask"/> representing the asynchronous (or synchronously completed) operation.</returns>
    /// <exception cref="Exceptions.CircuitBrokenException">The circuit breaker rejected the operation because the circuit is open.</exception>
    /// <exception cref="Exceptions.ResilienceTimeoutException">The operation timed out according to the configured timeout limit.</exception>
    /// <exception cref="Exceptions.RateLimitRejectedException">The rate limiter rejected the operation due to limit exhaustion.</exception>
    /// <exception cref="Exceptions.ResiliencePolicyNotFoundException">No policy was registered under the specified <paramref name="policyName"/>.</exception>
    /// <exception cref="ArgumentNullException"><paramref name="operation"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentException"><paramref name="policyName"/> is <see langword="null"/> or whitespace.</exception>
    ValueTask ExecuteAsync(
        string policyName,
        Func<CancellationToken, ValueTask> operation,
        CancellationToken cancellationToken = default);
}
