// Copyright © Erickson Lopez. MIT License.
using System;
using System.Threading;
using System.Threading.Tasks;

namespace EricksonLopez.Resilience.Pipelines;

/// <summary>
/// Represents a fallback typed resilience pipeline that executes delegates directly without additional strategy interceptors.
/// </summary>
/// <typeparam name="TResult">The type of value returned by the operation.</typeparam>
public sealed class PassthroughResiliencePipeline<TResult> : IResiliencePipeline<TResult>
{
    /// <summary>
    /// Initializes a new instance of the <see cref="PassthroughResiliencePipeline{TResult}"/> class.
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
    public ValueTask<TResult> ExecuteAsync(
        Func<ResilienceContext, ValueTask<TResult>> operation,
        ResilienceContext context,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(operation);
        ArgumentNullException.ThrowIfNull(context);

        context.CancellationToken.ThrowIfCancellationRequested();
        cancellationToken.ThrowIfCancellationRequested();

        var effectiveContext = PassthroughResiliencePipeline.ResolveEffectiveContext(context, cancellationToken);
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
    public ValueTask<TResult> ExecuteAsync(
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
}
