// Copyright © Erickson Lopez. MIT License.
using System;
using System.Collections.Generic;
using System.Runtime.ExceptionServices;
using System.Threading;
using System.Threading.Tasks;
using global::Polly.CircuitBreaker;
using global::Polly.RateLimiting;
using global::Polly.Timeout;

namespace EricksonLopez.Resilience.Polly.Adapters;

/// <summary>
/// Provides an <see cref="IResiliencePipeline"/> implementation backed by a compiled Polly v8 <see cref="global::Polly.ResiliencePipeline"/>.
/// </summary>
public sealed class PollyResiliencePipeline : IResiliencePipeline
{
    private readonly global::Polly.ResiliencePipeline _pipeline;
    private readonly IReadOnlyList<IDisposable>? _disposables;
    private int _disposed;

    /// <summary>
    /// Initializes a new instance of the <see cref="PollyResiliencePipeline"/> class.
    /// </summary>
    /// <param name="name">The unique name of the pipeline.</param>
    /// <param name="pipeline">The compiled Polly resilience pipeline.</param>
    /// <exception cref="ArgumentException"><paramref name="name"/> is <see langword="null"/> or whitespace.</exception>
    /// <exception cref="ArgumentNullException"><paramref name="pipeline"/> is <see langword="null"/>.</exception>
    public PollyResiliencePipeline(string name, global::Polly.ResiliencePipeline pipeline)
        : this(name, pipeline, null)
    {
    }

    /// <summary>
    /// Initializes a new instance of the <see cref="PollyResiliencePipeline"/> class with tracked disposables.
    /// </summary>
    /// <param name="name">The unique name of the pipeline.</param>
    /// <param name="pipeline">The compiled Polly resilience pipeline.</param>
    /// <param name="disposables">The collection of underlying disposable resources managed by this pipeline.</param>
    /// <exception cref="ArgumentException"><paramref name="name"/> is <see langword="null"/> or whitespace.</exception>
    /// <exception cref="ArgumentNullException"><paramref name="pipeline"/> is <see langword="null"/>.</exception>
    public PollyResiliencePipeline(string name, global::Polly.ResiliencePipeline pipeline, IReadOnlyList<IDisposable>? disposables)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(name);
        Name = name;
        _pipeline = pipeline ?? throw new ArgumentNullException(nameof(pipeline));
        _disposables = disposables;
    }

    /// <summary>
    /// Gets the name of the pipeline.
    /// </summary>
    public string Name { get; }

    /// <inheritdoc/>
    public ValueTask<TResult> ExecuteAsync<TResult>(
        Func<ResilienceContext, ValueTask<TResult>> operation,
        ResilienceContext context,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(operation);
        ArgumentNullException.ThrowIfNull(context);

        CancellationTokenSource? linkedCts = null;
        global::Polly.ResilienceContext? pollyContext = null;
        try
        {
            var effectiveContext = ResolveEffectiveContext(context, cancellationToken, out linkedCts);
            effectiveContext.CancellationToken.ThrowIfCancellationRequested();

            pollyContext = PollyContextAdapter.ToPollyContext(effectiveContext);
            var state = new ExecutionState<TResult>(effectiveContext, operation);
            var valueTask = _pipeline.ExecuteOutcomeAsync(CallbackHolder<TResult>.Delegate, pollyContext, state);

            if (!valueTask.IsCompletedSuccessfully)
            {
                var slowContext = pollyContext;
                var slowCts = linkedCts;
                pollyContext = null;
                linkedCts = null;
                return AwaitSlow(valueTask, slowContext, slowCts, effectiveContext.PolicyName);
            }

            var outcome = valueTask.Result;
            if (outcome.Exception != null)
            {
                RethrowTranslated(outcome.Exception, effectiveContext.PolicyName);
            }

            return new ValueTask<TResult>(outcome.Result!);
        }
        finally
        {
            if (pollyContext != null)
            {
                PollyContextAdapter.Return(pollyContext);
            }

            linkedCts?.Dispose();
        }

        static async ValueTask<TResult> AwaitSlow(
            ValueTask<global::Polly.Outcome<TResult>> task,
            global::Polly.ResilienceContext pCtx,
            CancellationTokenSource? cts,
            string policyName)
        {
            global::Polly.Outcome<TResult> outcome;
            try
            {
                outcome = await task.ConfigureAwait(false);
            }
            finally
            {
                PollyContextAdapter.Return(pCtx);
                cts?.Dispose();
            }

            if (outcome.Exception != null)
            {
                RethrowTranslated(outcome.Exception, policyName);
            }

            return outcome.Result!;
        }
    }

    /// <inheritdoc/>
    public ValueTask<TResult> ExecuteAsync<TResult>(
        Func<CancellationToken, ValueTask<TResult>> operation,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(operation);

        var context = ResilienceContext.Create(Name, cancellationToken);
        return ExecuteAsync(ctx => operation(ctx.CancellationToken), context, cancellationToken);
    }

    /// <inheritdoc/>
    public ValueTask ExecuteAsync(
        Func<ResilienceContext, ValueTask> operation,
        ResilienceContext context,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(operation);
        ArgumentNullException.ThrowIfNull(context);

        CancellationTokenSource? linkedCts = null;
        global::Polly.ResilienceContext? pollyContext = null;
        try
        {
            var effectiveContext = ResolveEffectiveContext(context, cancellationToken, out linkedCts);
            effectiveContext.CancellationToken.ThrowIfCancellationRequested();

            pollyContext = PollyContextAdapter.ToPollyContext(effectiveContext);
            var state = new VoidExecutionState(effectiveContext, operation);
            var valueTask = _pipeline.ExecuteOutcomeAsync(_voidCallback, pollyContext, state);

            if (!valueTask.IsCompletedSuccessfully)
            {
                var slowContext = pollyContext;
                var slowCts = linkedCts;
                pollyContext = null;
                linkedCts = null;
                return AwaitSlowVoid(valueTask, slowContext, slowCts, effectiveContext.PolicyName);
            }

            var outcome = valueTask.Result;
            if (outcome.Exception != null)
            {
                RethrowTranslated(outcome.Exception, effectiveContext.PolicyName);
            }

            return default;
        }
        finally
        {
            if (pollyContext != null)
            {
                PollyContextAdapter.Return(pollyContext);
            }

            linkedCts?.Dispose();
        }

        static async ValueTask AwaitSlowVoid(
            ValueTask<global::Polly.Outcome<object?>> task,
            global::Polly.ResilienceContext pCtx,
            CancellationTokenSource? cts,
            string policyName)
        {
            global::Polly.Outcome<object?> outcome;
            try
            {
                outcome = await task.ConfigureAwait(false);
            }
            finally
            {
                PollyContextAdapter.Return(pCtx);
                cts?.Dispose();
            }

            if (outcome.Exception != null)
            {
                RethrowTranslated(outcome.Exception, policyName);
            }
        }
    }

    /// <inheritdoc/>
    public ValueTask ExecuteAsync(
        Func<CancellationToken, ValueTask> operation,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(operation);

        var context = ResilienceContext.Create(Name, cancellationToken);
        return ExecuteAsync(ctx => operation(ctx.CancellationToken), context, cancellationToken);
    }

    /// <inheritdoc/>
    /// <remarks>
    /// Calling this method multiple times is safe and idempotent. Any exceptions thrown while disposing
    /// tracked resources are rethrown directly when single, or aggregated into an <see cref="AggregateException"/>.
    /// </remarks>
    public void Dispose()
    {
        if (Interlocked.Exchange(ref _disposed, 1) != 0)
        {
            return;
        }

        List<Exception>? exceptions = null;
        if (_disposables != null)
        {
            for (var i = 0; i < _disposables.Count; i++)
            {
                try
                {
                    _disposables[i].Dispose();
                }
                catch (Exception ex)
                {
                    (exceptions ??= new List<Exception>()).Add(ex);
                }
            }
        }

        ThrowAggregatedIfNeeded(exceptions);
    }

    /// <inheritdoc/>
    /// <remarks>
    /// Calling this method multiple times is safe and idempotent. Any exceptions thrown while asynchronously
    /// disposing tracked resources are rethrown directly when single, or aggregated into an <see cref="AggregateException"/>.
    /// </remarks>
    public async ValueTask DisposeAsync()
    {
        if (Interlocked.Exchange(ref _disposed, 1) != 0)
        {
            return;
        }

        List<Exception>? exceptions = null;
        if (_disposables != null)
        {
            for (var i = 0; i < _disposables.Count; i++)
            {
                try
                {
                    if (_disposables[i] is IAsyncDisposable asyncDisposable)
                    {
                        await asyncDisposable.DisposeAsync().ConfigureAwait(false);
                    }
                    else
                    {
                        _disposables[i].Dispose();
                    }
                }
                catch (Exception ex)
                {
                    (exceptions ??= new List<Exception>()).Add(ex);
                }
            }
        }

        ThrowAggregatedIfNeeded(exceptions);
    }

    internal static ResilienceContext ResolveEffectiveContext(
        ResilienceContext context,
        CancellationToken cancellationToken,
        out CancellationTokenSource? linkedCts)
    {
        linkedCts = null;
        if (!cancellationToken.CanBeCanceled || cancellationToken == context.CancellationToken)
        {
            return context;
        }

        if (!context.CancellationToken.CanBeCanceled)
        {
            return context.WithCancellationToken(cancellationToken);
        }

        linkedCts = CancellationTokenSource.CreateLinkedTokenSource(context.CancellationToken, cancellationToken);
        return context.WithCancellationToken(linkedCts.Token);
    }

    internal static void ThrowAggregatedIfNeeded(List<Exception>? exceptions)
    {
        if (exceptions is null || exceptions.Count == 0)
        {
            return;
        }

        if (exceptions.Count == 1)
        {
            ExceptionDispatchInfo.Capture(exceptions[0]).Throw();
        }

        throw new AggregateException(exceptions);
    }

    private static Exception TranslateException(Exception ex, string policyName)
    {
        if (ex is TimeoutRejectedException or IsolatedCircuitException or BrokenCircuitException or RateLimiterRejectedException)
        {
            return PollyExceptionTranslator.Translate(ex, policyName);
        }

        return ex;
    }

    private static void RethrowTranslated(Exception ex, string policyName)
    {
        ExceptionDispatchInfo.Capture(TranslateException(ex, policyName)).Throw();
    }

    private readonly struct ExecutionState<TResult>
    {
        public readonly ResilienceContext Context;
        public readonly Func<ResilienceContext, ValueTask<TResult>> Operation;

        public ExecutionState(ResilienceContext context, Func<ResilienceContext, ValueTask<TResult>> operation)
        {
            Context = context;
            Operation = operation;
        }
    }

    private static class CallbackHolder<TResult>
    {
        public static readonly Func<global::Polly.ResilienceContext, ExecutionState<TResult>, ValueTask<global::Polly.Outcome<TResult>>> Delegate =
            static (pCtx, state) =>
            {
                var ecoCtx = PollyContextAdapter.GetEcosystemContext(pCtx) ?? state.Context;
                var executionContext = ecoCtx.WithCancellationToken(pCtx.CancellationToken);

                var scope = ResilienceExecutionContextScope.SetCurrentToken(executionContext.CancellationToken);
                try
                {
                    var vt = state.Operation(executionContext);
                    if (vt.IsCompletedSuccessfully)
                    {
                        return new ValueTask<global::Polly.Outcome<TResult>>(global::Polly.Outcome.FromResult(vt.Result));
                    }

                    return AwaitSlow(vt);
                }
                catch (Exception ex)
                {
                    return new ValueTask<global::Polly.Outcome<TResult>>(global::Polly.Outcome.FromException<TResult>(ex));
                }
                finally
                {
                    scope.Dispose();
                }

                static async ValueTask<global::Polly.Outcome<TResult>> AwaitSlow(ValueTask<TResult> task)
                {
                    try
                    {
                        var result = await task.ConfigureAwait(false);
                        return global::Polly.Outcome.FromResult(result);
                    }
                    catch (Exception ex)
                    {
                        return global::Polly.Outcome.FromException<TResult>(ex);
                    }
                }
            };
    }

    private readonly struct VoidExecutionState
    {
        public readonly ResilienceContext Context;
        public readonly Func<ResilienceContext, ValueTask> Operation;

        public VoidExecutionState(ResilienceContext context, Func<ResilienceContext, ValueTask> operation)
        {
            Context = context;
            Operation = operation;
        }
    }

    private static readonly Func<global::Polly.ResilienceContext, VoidExecutionState, ValueTask<global::Polly.Outcome<object?>>> _voidCallback =
        static (pCtx, state) =>
        {
            var ecoCtx = PollyContextAdapter.GetEcosystemContext(pCtx) ?? state.Context;
            var executionContext = ecoCtx.WithCancellationToken(pCtx.CancellationToken);

            var scope = ResilienceExecutionContextScope.SetCurrentToken(executionContext.CancellationToken);
            try
            {
                var vt = state.Operation(executionContext);
                if (vt.IsCompletedSuccessfully)
                {
                    return new ValueTask<global::Polly.Outcome<object?>>(global::Polly.Outcome.FromResult<object?>(null));
                }

                return AwaitSlowVoid(vt);
            }
            catch (Exception ex)
            {
                return new ValueTask<global::Polly.Outcome<object?>>(global::Polly.Outcome.FromException<object?>(ex));
            }
            finally
            {
                scope.Dispose();
            }

            static async ValueTask<global::Polly.Outcome<object?>> AwaitSlowVoid(ValueTask task)
            {
                try
                {
                    await task.ConfigureAwait(false);
                    return global::Polly.Outcome.FromResult<object?>(null);
                }
                catch (Exception ex)
                {
                    return global::Polly.Outcome.FromException<object?>(ex);
                }
            }
        };
}
