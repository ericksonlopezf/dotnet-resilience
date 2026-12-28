// Copyright © Erickson Lopez. MIT License.
using System;
using System.Threading;
using System.Threading.Tasks;

namespace EricksonLopez.Resilience;

/// <summary>
/// Defines a strongly-typed resilience execution pipeline capable of executing asynchronous delegates returning <typeparamref name="TResult"/>
/// with fault-tolerance strategies and managing the deterministic lifecycle disposal of underlying strategy resources.
/// </summary>
/// <typeparam name="TResult">The type of value returned by operations executed in this pipeline.</typeparam>
public interface IResiliencePipeline<TResult> : IDisposable, IAsyncDisposable
{
    /// <summary>
    /// Releases all managed and unmanaged resources held by this typed resilience pipeline.
    /// </summary>
    /// <remarks>
    /// Default implementation is a no-op to maintain source and binary compatibility for pipeline implementations
    /// that do not manage disposable resources (such as replenishment timers or rate limiters).
    /// </remarks>
    void IDisposable.Dispose()
    {
        GC.SuppressFinalize(this);
    }

    /// <summary>
    /// Asynchronously releases all managed and unmanaged resources held by this typed resilience pipeline.
    /// </summary>
    /// <returns>A value task that represents the asynchronous dispose operation.</returns>
    /// <remarks>
    /// Default implementation delegates synchronously to <see cref="IDisposable.Dispose"/>.
    /// </remarks>
    ValueTask IAsyncDisposable.DisposeAsync()
    {
        Dispose();
        GC.SuppressFinalize(this);
        return ValueTask.CompletedTask;
    }
    /// <summary>
    /// Executes a typed asynchronous operation within this resilience pipeline using the specified context.
    /// </summary>
    /// <param name="operation">The asynchronous operation to execute.</param>
    /// <param name="context">The resilience context carrying execution metadata and cancellation token.</param>
    /// <param name="cancellationToken">A token that can be used to cancel the asynchronous operation.</param>
    /// <returns>A <see cref="ValueTask{TResult}"/> representing the asynchronous (or synchronously completed) operation. The result contains the value produced by <paramref name="operation"/>.</returns>
    /// <exception cref="Exceptions.CircuitBrokenException">The circuit breaker rejected the operation because the circuit is open.</exception>
    /// <exception cref="Exceptions.ResilienceTimeoutException">The operation timed out according to the configured timeout limit.</exception>
    /// <exception cref="Exceptions.RateLimitRejectedException">The rate limiter rejected the operation due to limit exhaustion.</exception>
    /// <exception cref="ArgumentNullException"><paramref name="operation"/> or <paramref name="context"/> is <see langword="null"/>.</exception>
    ValueTask<TResult> ExecuteAsync(
        Func<ResilienceContext, ValueTask<TResult>> operation,
        ResilienceContext context,
        CancellationToken cancellationToken = default);

    /// <summary>
    /// Executes a typed asynchronous operation within this resilience pipeline.
    /// </summary>
    /// <param name="operation">The asynchronous operation accepting a cancellation token.</param>
    /// <param name="cancellationToken">A token that can be used to cancel the asynchronous operation.</param>
    /// <returns>A <see cref="ValueTask{TResult}"/> representing the asynchronous (or synchronously completed) operation. The result contains the value produced by <paramref name="operation"/>.</returns>
    /// <exception cref="Exceptions.CircuitBrokenException">The circuit breaker rejected the operation because the circuit is open.</exception>
    /// <exception cref="Exceptions.ResilienceTimeoutException">The operation timed out according to the configured timeout limit.</exception>
    /// <exception cref="Exceptions.RateLimitRejectedException">The rate limiter rejected the operation due to limit exhaustion.</exception>
    /// <exception cref="ArgumentNullException"><paramref name="operation"/> is <see langword="null"/>.</exception>
    ValueTask<TResult> ExecuteAsync(
        Func<CancellationToken, ValueTask<TResult>> operation,
        CancellationToken cancellationToken = default);
}
