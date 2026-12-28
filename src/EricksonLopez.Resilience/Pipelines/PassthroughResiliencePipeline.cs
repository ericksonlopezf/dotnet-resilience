// Copyright © Erickson Lopez. MIT License.
using System;
using System.Threading;
using System.Threading.Tasks;

namespace EricksonLopez.Resilience.Pipelines;

/// <summary>
/// Represents a fallback resilience pipeline that executes delegates directly without additional strategy interceptors.
/// </summary>
public sealed class PassthroughResiliencePipeline : IResiliencePipeline
{
    /// <summary>
    /// Gets a shared singleton <see cref="PassthroughResiliencePipeline"/> instance with name <c>"passthrough"</c>.
    /// </summary>
    /// <remarks>
    /// Use this instance in unit test suites to bypass all resilience strategy evaluation and execute delegates directly,
    /// enabling deterministic testing without retry, circuit breaker, or timeout interference.
    /// </remarks>
    public static PassthroughResiliencePipeline Instance { get; } = new("passthrough");

    /// <summary>
    /// Gets a shared cached <see cref="PassthroughResiliencePipeline{TResult}"/> instance for <typeparamref name="TResult"/> with name <c>"passthrough"</c>.
    /// </summary>
    /// <typeparam name="TResult">The result type of the typed pipeline.</typeparam>
    /// <returns>A cached zero-overhead typed passthrough pipeline.</returns>
    public static PassthroughResiliencePipeline<TResult> For<TResult>() => TypedHolder<TResult>.Instance;

    private static class TypedHolder<TResult>
    {
        internal static readonly PassthroughResiliencePipeline<TResult> Instance = new("passthrough");
    }

    /// <summary>
    /// Initializes a new instance of the <see cref="PassthroughResiliencePipeline"/> class.
    /// </summary>
    /// <param name="name">The name of the pipeline.</param>
    /// <exception cref="ArgumentException"><paramref name="name"/> is <see langword="null"/> or whitespace.</exception>
    public PassthroughResiliencePipeline(string name)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(name);
        Name = name;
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

        context.CancellationToken.ThrowIfCancellationRequested();
        cancellationToken.ThrowIfCancellationRequested();

        var effectiveContext = ResolveEffectiveContext(context, cancellationToken);
        var scope = ResilienceExecutionContextScope.SetCurrentToken(effectiveContext.CancellationToken);
        try
        {
            return operation(effectiveContext);
        }
        finally
        {
            scope.Dispose();
        }
    }

    /// <inheritdoc/>
    public ValueTask<TResult> ExecuteAsync<TResult>(
        Func<CancellationToken, ValueTask<TResult>> operation,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(operation);
        cancellationToken.ThrowIfCancellationRequested();

        var scope = ResilienceExecutionContextScope.SetCurrentToken(cancellationToken);
        try
        {
            return operation(cancellationToken);
        }
        finally
        {
            scope.Dispose();
        }
    }

    /// <inheritdoc/>
    public ValueTask ExecuteAsync(
        Func<ResilienceContext, ValueTask> operation,
        ResilienceContext context,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(operation);
        ArgumentNullException.ThrowIfNull(context);

        context.CancellationToken.ThrowIfCancellationRequested();
        cancellationToken.ThrowIfCancellationRequested();

        var effectiveContext = ResolveEffectiveContext(context, cancellationToken);
        var scope = ResilienceExecutionContextScope.SetCurrentToken(effectiveContext.CancellationToken);
        try
        {
            return operation(effectiveContext);
        }
        finally
        {
            scope.Dispose();
        }
    }

    /// <inheritdoc/>
    public ValueTask ExecuteAsync(
        Func<CancellationToken, ValueTask> operation,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(operation);
        cancellationToken.ThrowIfCancellationRequested();

        var scope = ResilienceExecutionContextScope.SetCurrentToken(cancellationToken);
        try
        {
            return operation(cancellationToken);
        }
        finally
        {
            scope.Dispose();
        }
    }

    internal static ResilienceContext ResolveEffectiveContext(
        ResilienceContext context,
        CancellationToken cancellationToken)
    {
        if (cancellationToken == default || cancellationToken == context.CancellationToken)
        {
            return context;
        }

        return context.WithCancellationToken(cancellationToken);
    }
}
