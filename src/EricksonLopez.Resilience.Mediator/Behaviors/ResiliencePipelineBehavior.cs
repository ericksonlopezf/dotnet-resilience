// Copyright © Erickson Lopez. MIT License.
using System;
using System.Threading;
using System.Threading.Tasks;
using EricksonLopez.Mediator;
using EricksonLopez.Resilience.Mediator.Contracts;

namespace EricksonLopez.Resilience.Mediator.Behaviors;

/// <summary>
/// Provides an open generic pipeline behavior that executes mediator requests declaring resilience requirements through <see cref="IResilienceExecutor"/>.
/// </summary>
/// <typeparam name="TRequest">The type of the request being processed.</typeparam>
/// <typeparam name="TResponse">The type of the response expected from the pipeline.</typeparam>
public sealed class ResiliencePipelineBehavior<TRequest, TResponse> : IPipelineBehavior<TRequest, TResponse>
{
    private readonly IResilienceExecutor _resilienceExecutor;

    /// <summary>
    /// Initializes a new instance of the <see cref="ResiliencePipelineBehavior{TRequest, TResponse}"/> class.
    /// </summary>
    /// <param name="resilienceExecutor">The resilience executor instance.</param>
    /// <exception cref="ArgumentNullException"><paramref name="resilienceExecutor"/> is <see langword="null"/>.</exception>
    public ResiliencePipelineBehavior(IResilienceExecutor resilienceExecutor)
    {
        _resilienceExecutor = resilienceExecutor ?? throw new ArgumentNullException(nameof(resilienceExecutor));
    }

    /// <summary>
    /// Intercepts the mediator request and executes the next pipeline step within the declared <see cref="IResilientRequest.ResiliencePolicy"/>, if configured.
    /// </summary>
    /// <typeparam name="TNext">The value-type continuation struct representing the next step in the mediator pipeline.</typeparam>
    /// <param name="request">The incoming mediator request instance.</param>
    /// <param name="next">The continuation representing the remaining behaviors and request handler.</param>
    /// <param name="cancellationToken">A token to monitor for cancellation requests during the asynchronous operation.</param>
    /// <returns>
    /// A <see cref="ValueTask{TResult}"/> representing the asynchronous (or synchronously completed) operation.
    /// The result contains the <typeparamref name="TResponse"/> produced by the downstream handler.
    /// </returns>
    /// <exception cref="OperationCanceledException"><paramref name="cancellationToken"/> was canceled.</exception>
    public async ValueTask<TResponse> Handle<TNext>(
        TRequest request,
        TNext next,
        CancellationToken cancellationToken)
        where TNext : struct, INext<TResponse>
    {
        cancellationToken.ThrowIfCancellationRequested();

        if (request is IResilientRequest resilientRequest)
        {
            var policyName = resilientRequest.ResiliencePolicy;
            if (!string.IsNullOrWhiteSpace(policyName))
            {
                var context = new ResilienceContext(
                    policyName,
                    operationName: typeof(TRequest).Name,
                    cancellationToken: cancellationToken);

                return await _resilienceExecutor.ExecuteAsync(
                    policyName,
                    async ctx =>
                    {
                        ctx.CancellationToken.ThrowIfCancellationRequested();
                        using var scope = ResilienceExecutionContextScope.SetCurrentToken(ctx.CancellationToken);
                        var vt = next.InvokeAsync();
                        if (vt.IsCompletedSuccessfully)
                        {
                            return vt.Result;
                        }

                        if (ctx.CancellationToken.CanBeCanceled)
                        {
                            return await vt.AsTask().WaitAsync(ctx.CancellationToken).ConfigureAwait(false);
                        }

                        return await vt.ConfigureAwait(false);
                    },
                    context,
                    cancellationToken).ConfigureAwait(false);
            }
        }

        using (ResilienceExecutionContextScope.SetCurrentToken(cancellationToken))
        {
            var vt = next.InvokeAsync();
            if (vt.IsCompletedSuccessfully)
            {
                return vt.Result;
            }

            if (cancellationToken.CanBeCanceled)
            {
                return await vt.AsTask().WaitAsync(cancellationToken).ConfigureAwait(false);
            }

            return await vt.ConfigureAwait(false);
        }
    }
}
