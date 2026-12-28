// Copyright © Erickson Lopez. MIT License.
using System;
using EricksonLopez.Resilience.AspNetCore.Filters;
using EricksonLopez.Resilience.AspNetCore.Metadata;
using EricksonLopez.Resilience.AspNetCore.Middleware;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;

namespace EricksonLopez.Resilience.AspNetCore.Extensions;

/// <summary>
/// Provides extension methods for attaching resilience metadata and filters to ASP.NET Core endpoint builders and applications.
/// </summary>
public static class AspNetCoreResilienceExtensions
{
    /// <summary>
    /// Attaches resilience policy metadata to the endpoint convention builder.
    /// </summary>
    /// <typeparam name="TBuilder">The type of the endpoint convention builder.</typeparam>
    /// <param name="builder">The endpoint builder.</param>
    /// <param name="policyName">The name of the resilience policy.</param>
    /// <returns>The builder instance for method chaining.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="builder"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentException"><paramref name="policyName"/> is <see langword="null"/> or whitespace.</exception>
    public static TBuilder RequireResilience<TBuilder>(
        this TBuilder builder,
        string policyName)
        where TBuilder : IEndpointConventionBuilder
    {
        ArgumentNullException.ThrowIfNull(builder);
        var metadata = new ResilienceEndpointMetadata(policyName);

        builder.WithMetadata(metadata);
        if (builder is Microsoft.AspNetCore.Routing.RouteGroupBuilder groupBuilder)
        {
            groupBuilder.AddEndpointFilter<ResilienceEndpointFilter>();
        }

        return builder;
    }

    /// <summary>
    /// Attaches resilience policy metadata and registers <see cref="ResilienceEndpointFilter"/> on the route handler builder.
    /// </summary>
    /// <param name="builder">The route handler builder.</param>
    /// <param name="policyName">The name of the resilience policy.</param>
    /// <returns>The builder instance for method chaining.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="builder"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentException"><paramref name="policyName"/> is <see langword="null"/> or whitespace.</exception>
    public static RouteHandlerBuilder RequireResilience(
        this RouteHandlerBuilder builder,
        string policyName)
    {
        ArgumentNullException.ThrowIfNull(builder);
        var metadata = new ResilienceEndpointMetadata(policyName);

        builder.WithMetadata(metadata);
        builder.AddEndpointFilter<ResilienceEndpointFilter>();
        return builder;
    }

    /// <summary>
    /// Adds <see cref="ResilienceMiddleware"/> to the application request execution pipeline.
    /// </summary>
    /// <param name="app">The application builder.</param>
    /// <returns>The application builder for method chaining.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="app"/> is <see langword="null"/>.</exception>
    public static IApplicationBuilder UseResilience(this IApplicationBuilder app)
    {
        ArgumentNullException.ThrowIfNull(app);
        return app.UseMiddleware<ResilienceMiddleware>();
    }
}
