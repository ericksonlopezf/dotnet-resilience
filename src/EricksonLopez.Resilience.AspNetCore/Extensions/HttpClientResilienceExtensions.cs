// Copyright © Erickson Lopez. MIT License.
using System;
using System.Net;
using System.Net.Http;
using EricksonLopez.Resilience.AspNetCore.Http;
using EricksonLopez.Resilience.Classification;
using EricksonLopez.Resilience.DependencyInjection;
using EricksonLopez.Resilience.Extensions;
using Microsoft.Extensions.DependencyInjection;

namespace EricksonLopez.Resilience.AspNetCore.Extensions;

/// <summary>
/// Provides extension methods for configuring resilience policies on named and typed <see cref="HttpClient"/> instances.
/// </summary>
public static class HttpClientResilienceExtensions
{
    /// <summary>
    /// Adds a <see cref="ResilienceDelegatingHandler"/> configured with the specified policy name to the HTTP client pipeline.
    /// </summary>
    /// <param name="builder">The HTTP client builder.</param>
    /// <param name="policyName">The name of the registered resilience policy to apply.</param>
    /// <returns>The HTTP client builder for method chaining.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="builder"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentException"><paramref name="policyName"/> is <see langword="null"/> or whitespace.</exception>
    public static IHttpClientBuilder AddResiliencePolicy(
        this IHttpClientBuilder builder,
        string policyName)
    {
        return builder.AddResiliencePolicy(policyName, configureOptions: null);
    }

    /// <summary>
    /// Adds a <see cref="ResilienceDelegatingHandler"/> configured with the specified policy name and options to the HTTP client pipeline.
    /// </summary>
    /// <param name="builder">The HTTP client builder.</param>
    /// <param name="policyName">The name of the registered resilience policy to apply.</param>
    /// <param name="configureOptions">An optional delegate to configure <see cref="ResilienceDelegatingHandlerOptions"/>.</param>
    /// <returns>The HTTP client builder for method chaining.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="builder"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentException"><paramref name="policyName"/> is <see langword="null"/> or whitespace.</exception>
    public static IHttpClientBuilder AddResiliencePolicy(
        this IHttpClientBuilder builder,
        string policyName,
        Action<ResilienceDelegatingHandlerOptions>? configureOptions)
    {
        ArgumentNullException.ThrowIfNull(builder);
        ArgumentException.ThrowIfNullOrWhiteSpace(policyName);

        var options = new ResilienceDelegatingHandlerOptions();
        configureOptions?.Invoke(options);

        return builder.AddHttpMessageHandler(sp =>
        {
            var executor = sp.GetRequiredService<IResilienceExecutor>();
            return new ResilienceDelegatingHandler(executor, policyName, options);
        });
    }

    /// <summary>
    /// Adds a standard comprehensive resilience pipeline to the HTTP client comprising outer rate limiting, total timeout, retry with exponential jitter, and circuit breaker.
    /// </summary>
    /// <param name="builder">The HTTP client builder.</param>
    /// <param name="policyName">The optional custom policy name. If omitted, defaults to a name derived from the client.</param>
    /// <param name="configure">An optional delegate to customize the standard HTTP resilience pipeline.</param>
    /// <returns>The HTTP client builder for method chaining.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="builder"/> is <see langword="null"/>.</exception>
    public static IHttpClientBuilder AddStandardResilienceHandler(
        this IHttpClientBuilder builder,
        string? policyName = null,
        Action<IResiliencePipelineBuilder>? configure = null)
    {
        ArgumentNullException.ThrowIfNull(builder);

        var effectivePolicyName = string.IsNullOrWhiteSpace(policyName)
            ? $"http-standard-{builder.Name}"
            : policyName;

        builder.Services.AddResiliencePolicy(effectivePolicyName, pipelineBuilder =>
        {
            pipelineBuilder
                .AddRateLimiter(opt =>
                {
                    opt.PermitLimit = 1000;
                    opt.QueueLimit = 100;
                    opt.Window = TimeSpan.FromMinutes(1);
                })
                .AddTimeout(TimeSpan.FromSeconds(30))
                .AddResultRetry(opt =>
                {
                    opt.MaxRetryAttempts = 3;
                    opt.Delay = TimeSpan.FromMilliseconds(500);
                    opt.BackoffType = Options.BackoffType.ExponentialWithJitter;
                    opt.MaxDelay = TimeSpan.FromSeconds(5);
                    opt.ShouldHandleResult = IsTransientHttpOrResultFailure;
                })
                .AddCircuitBreaker(opt =>
                {
                    opt.FailureRatio = 0.5;
                    opt.MinimumThroughput = 10;
                    opt.SamplingDuration = TimeSpan.FromSeconds(30);
                    opt.BreakDuration = TimeSpan.FromSeconds(15);
                    opt.ShouldHandleResult = IsTransientHttpOrResultFailure;
                });

            configure?.Invoke(pipelineBuilder);
        });

        return builder.AddResiliencePolicy(effectivePolicyName);
    }

    internal static bool IsTransientHttpOrResultFailure(object? result)
    {
        if (result is HttpResponseMessage response)
        {
            return IsTransientHttpStatusCode(response.StatusCode);
        }

        return ResultRetryClassifier.Instance.ClassifyResult(result) == RetryabilityDecision.Retry;
    }

    internal static bool IsTransientHttpStatusCode(HttpStatusCode statusCode)
    {
        var code = (int)statusCode;
        return code is 408 or 429 or 500 or 502 or 503 or 504;
    }
}
