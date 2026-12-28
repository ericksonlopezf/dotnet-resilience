// Copyright © Erickson Lopez. MIT License.
using System;
using System.Runtime.ExceptionServices;
using System.Threading.Tasks;
using EricksonLopez.Resilience.AspNetCore.Filters;
using EricksonLopez.Resilience.AspNetCore.Metadata;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;

namespace EricksonLopez.Resilience.AspNetCore.Middleware;

/// <summary>
/// Middleware that intercepts HTTP requests destined for endpoints decorated with <see cref="ResilienceEndpointMetadata"/>
/// and executes the request delegate through <see cref="IResilienceExecutor"/>.
/// </summary>
public sealed class ResilienceMiddleware
{
    private readonly RequestDelegate _next;

    /// <summary>
    /// Initializes a new instance of the <see cref="ResilienceMiddleware"/> class.
    /// </summary>
    /// <param name="next">The next middleware delegate.</param>
    /// <exception cref="ArgumentNullException"><paramref name="next"/> is <see langword="null"/>.</exception>
    public ResilienceMiddleware(RequestDelegate next)
    {
        _next = next ?? throw new ArgumentNullException(nameof(next));
    }

    /// <summary>
    /// Invokes the middleware.
    /// </summary>
    /// <param name="context">The HTTP context.</param>
    /// <param name="executor">The resilience executor.</param>
    /// <returns>A task representing execution.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="context"/> or <paramref name="executor"/> is <see langword="null"/>.</exception>
    /// <exception cref="InvalidOperationException">A retry attempt was triggered after the HTTP response stream had already started.</exception>
    public async Task InvokeAsync(HttpContext context, IResilienceExecutor executor)
    {
        ArgumentNullException.ThrowIfNull(context);
        ArgumentNullException.ThrowIfNull(executor);

        var endpoint = context.GetEndpoint();
        var metadata = endpoint?.Metadata.GetMetadata<ResilienceEndpointMetadata>();

        if (metadata == null || string.IsNullOrWhiteSpace(metadata.PolicyName))
        {
            await _next(context).ConfigureAwait(false);
            return;
        }

        var reentrancyKey = ResilienceEndpointFilter.ReentrancyKeyPrefix + metadata.PolicyName;
        if (context.Items.ContainsKey(reentrancyKey))
        {
            await _next(context).ConfigureAwait(false);
            return;
        }

        var routeText = (endpoint as RouteEndpoint)?.RoutePattern.RawText;
        var operationName = !string.IsNullOrWhiteSpace(routeText)
            ? $"{context.Request.Method} {routeText}"
            : $"{context.Request.Method} {context.Request.Path}";

        context.Items[reentrancyKey] = true;
        try
        {
            var resilienceContext = new ResilienceContext(
                metadata.PolicyName,
                operationName: operationName,
                cancellationToken: context.RequestAborted);

            await executor.ExecuteAsync(
                metadata.PolicyName,
                async ctx =>
                {
                    if (ctx.AttemptNumber > 1 && context.Response.HasStarted)
                    {
                        throw new InvalidOperationException("Cannot retry an HTTP request after the response stream has already started.");
                    }

                    using var scope = ResilienceExecutionContextScope.SetCurrentToken(ctx.CancellationToken);
                    try
                    {
                        await _next(context).ConfigureAwait(false);
                    }
                    catch (Exception ex) when (context.Response.HasStarted)
                    {
                        throw new ResilienceEndpointFilter.ResponseStartedAbortException(ex);
                    }
                },
                resilienceContext,
                context.RequestAborted).ConfigureAwait(false);
        }
        catch (ResilienceEndpointFilter.ResponseStartedAbortException abortEx)
        {
            ExceptionDispatchInfo.Capture(abortEx.OriginalException).Throw();
        }
        finally
        {
            context.Items.Remove(reentrancyKey);
        }
    }
}
