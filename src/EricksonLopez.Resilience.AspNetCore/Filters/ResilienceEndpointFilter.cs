// Copyright © Erickson Lopez. MIT License.
using System;
using System.Runtime.ExceptionServices;
using System.Threading.Tasks;
using EricksonLopez.Resilience.AspNetCore.Metadata;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.DependencyInjection;

namespace EricksonLopez.Resilience.AspNetCore.Filters;

/// <summary>
/// Executes HTTP endpoints within a configured resilience policy as an endpoint filter.
/// </summary>
public sealed class ResilienceEndpointFilter : IEndpointFilter
{
    internal const string ReentrancyKeyPrefix = "__EricksonLopez_Resilience_Enforced_";

    internal sealed class ResponseStartedAbortException : Exception
    {
        public Exception OriginalException { get; }

        public ResponseStartedAbortException(Exception originalException)
            : base(originalException.Message, originalException)
        {
            OriginalException = originalException;
        }
    }

    /// <summary>
    /// Executes the endpoint delegate within the resilience policy declared by <see cref="ResilienceEndpointMetadata"/>, if present.
    /// </summary>
    /// <param name="context">The endpoint filter invocation context.</param>
    /// <param name="next">The next endpoint filter or handler delegate in the pipeline.</param>
    /// <returns>
    /// A <see cref="ValueTask{TResult}"/> representing the asynchronous (or synchronously completed) endpoint invocation.
    /// The result contains the response object produced by the endpoint.
    /// </returns>
    /// <exception cref="ArgumentNullException"><paramref name="context"/> or <paramref name="next"/> is <see langword="null"/>.</exception>
    /// <exception cref="InvalidOperationException">A retry attempt was triggered after the HTTP response stream had already started.</exception>
    public async ValueTask<object?> InvokeAsync(
        EndpointFilterInvocationContext context,
        EndpointFilterDelegate next)
    {
        ArgumentNullException.ThrowIfNull(context);
        ArgumentNullException.ThrowIfNull(next);

        var httpContext = context.HttpContext;
        var endpoint = httpContext.GetEndpoint();
        var metadata = endpoint?.Metadata.GetMetadata<ResilienceEndpointMetadata>();

        if (metadata == null || string.IsNullOrWhiteSpace(metadata.PolicyName))
        {
            return await next(context).ConfigureAwait(false);
        }

        var reentrancyKey = ReentrancyKeyPrefix + metadata.PolicyName;
        if (httpContext.Items.ContainsKey(reentrancyKey))
        {
            return await next(context).ConfigureAwait(false);
        }

        var routeText = (endpoint as RouteEndpoint)?.RoutePattern.RawText;
        var operationName = !string.IsNullOrWhiteSpace(routeText)
            ? $"{httpContext.Request.Method} {routeText}"
            : $"{httpContext.Request.Method} {httpContext.Request.Path}";

        httpContext.Items[reentrancyKey] = true;
        try
        {
            var executor = httpContext.RequestServices.GetRequiredService<IResilienceExecutor>();
            var resilienceContext = new ResilienceContext(
                metadata.PolicyName,
                operationName: operationName,
                cancellationToken: httpContext.RequestAborted);

            return await executor.ExecuteAsync(
                metadata.PolicyName,
                async ctx =>
                {
                    if (ctx.AttemptNumber > 1 && httpContext.Response.HasStarted)
                    {
                        throw new InvalidOperationException("Cannot retry an HTTP endpoint after the response stream has already started.");
                    }

                    using var scope = ResilienceExecutionContextScope.SetCurrentToken(ctx.CancellationToken);
                    try
                    {
                        return await next(context).ConfigureAwait(false);
                    }
                    catch (Exception ex) when (httpContext.Response.HasStarted)
                    {
                        throw new ResponseStartedAbortException(ex);
                    }
                },
                resilienceContext,
                httpContext.RequestAborted).ConfigureAwait(false);
        }
        catch (ResponseStartedAbortException abortEx)
        {
            ExceptionDispatchInfo.Capture(abortEx.OriginalException).Throw();
            return null;
        }
        finally
        {
            httpContext.Items.Remove(reentrancyKey);
        }
    }
}
