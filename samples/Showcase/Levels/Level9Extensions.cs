// Copyright © Erickson Lopez. MIT License.
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Diagnostics.CodeAnalysis;
using System.Net;
using System.Net.Http;
using System.Threading;
using System.Threading.Tasks;
using EricksonLopez.Resilience.AspNetCore.Extensions;
using EricksonLopez.Resilience.AspNetCore.Filters;
using EricksonLopez.Resilience.AspNetCore.Http;
using EricksonLopez.Resilience.AspNetCore.Metadata;
using EricksonLopez.Resilience.DependencyInjection;
using EricksonLopez.Resilience.Extensions;
using EricksonLopez.Resilience.OpenTelemetry;
using EricksonLopez.Resilience.OpenTelemetry.Extensions;
using EricksonLopez.Resilience.Options;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.DependencyInjection;

namespace EricksonLopez.Resilience.Showcase.Levels;

public sealed class Level9Extensions : ILevel
{
    private const string WeatherPolicyName = "http-weather-service";
    private const string ForecastOperation = "FetchForecastAsync";
    private const string SampleTenantId = "TENANT-01";

    public int LevelNumber => 9;

    public string Title => "Satellite Packages: ASP.NET Core, HttpClient & OpenTelemetry";

    Task ILevel.RunAsync() => RunAsync().AsTask();

    [SuppressMessage("Minor Code Smell", "S1075:URIs should not be hardcoded", Justification = "Showcase sample base URIs")]
    public static async ValueTask RunAsync()
    {
        Console.WriteLine("================================================================================");
        Console.WriteLine(" [LEVEL 9] EXTENSIONS: ASP.NET CORE, HTTPCLIENT AND OPENTELEMETRY");
        Console.WriteLine("================================================================================");

        var services = new ServiceCollection();
        services.AddEricksonLopezResilience();

        // 1. Policy with OpenTelemetry telemetry hooks (WithTelemetry)
        services.AddResiliencePolicy(WeatherPolicyName, builder =>
        {
            var timeoutOpt = new TimeoutStrategyOptions { Timeout = TimeSpan.FromSeconds(3) }.WithTelemetry();
            var retryOpt = new RetryStrategyOptions { MaxRetryAttempts = 2, Delay = TimeSpan.FromMilliseconds(50) }.WithTelemetry();
            var cbOpt = new CircuitBreakerStrategyOptions { FailureRatio = 0.5, SamplingDuration = TimeSpan.FromSeconds(10) }.WithTelemetry();

            builder
                .AddTimeout(timeoutOpt)
                .AddRetry(retryOpt)
                .AddCircuitBreaker(cbOpt);
        });

        // 2. Typed HttpClient configuration with resilient Delegating Handler + in-memory deterministic primary handler
        services.AddHttpClient("WeatherApi", client =>
        {
            client.BaseAddress = new Uri("https://api.weather.example.com/");
        })
        .AddResiliencePolicy(WeatherPolicyName, handlerOptions =>
        {
            handlerOptions.MaxBufferSize = ResilienceDelegatingHandlerOptions.DefaultMaxBufferSize;
            handlerOptions.BufferRequestContent = true;
        })
        .ConfigurePrimaryHttpMessageHandler(() => new DeterministicTransientHttpHandler());

        // 3. Typed HttpClient configuration with Standard Resilience Handler preset
        services.AddHttpClient("PaymentGatewayApi", client =>
        {
            client.BaseAddress = new Uri("https://api.payments.example.com/");
        })
        .AddStandardResilienceHandler("http-standard-payments", builder =>
        {
            // Fine-tune timeout if necessary
            builder.AddTimeout(TimeSpan.FromSeconds(15));
        })
        .ConfigurePrimaryHttpMessageHandler(() => new DeterministicTransientHttpHandler());

        await using var sp = services.BuildServiceProvider();
        var httpFactory = sp.GetRequiredService<IHttpClientFactory>();
        var weatherClient = httpFactory.CreateClient("WeatherApi");
        using var httpRequest = new HttpRequestMessage(HttpMethod.Post, "forecast")
        {
            Content = new StringContent("{\"city\":\"SantoDomingo\"}")
        };
        using var httpResponse = await weatherClient.SendAsync(httpRequest, CancellationToken.None);
        var httpBody = await httpResponse.Content.ReadAsStringAsync();
        Console.WriteLine($"\n [✓] ResilienceDelegatingHandler executed deterministic HTTP retry: Status={(int)httpResponse.StatusCode}, Body='{httpBody}'");

        // 3. OpenTelemetry Instrumentation Demonstration (ActivitySource & Meters)
        Console.WriteLine("\n --- 1. OpenTelemetry Instrumentation ---");
        Console.WriteLine($"    ActivitySource Name: {ResilienceActivitySource.SourceName} (Version: {ResilienceActivitySource.SourceVersion})");
        Console.WriteLine($"    Meter Name:          {ResilienceMeter.MeterName} (Version: {ResilienceMeter.MeterVersion})");

        using (var activity = ResilienceActivitySource.StartExecutionActivity(WeatherPolicyName, ForecastOperation, tenantId: SampleTenantId, correlationId: "CORR-9988"))
        {
            Console.WriteLine($"    [Activity Created] Id: {activity?.Id ?? "LocalActivity"}, TraceId: {activity?.TraceId.ToString() ?? "N/A"}");

            // RecordExecution — operation duration and success/failure outcome
            ResilienceMeter.RecordExecution(WeatherPolicyName, ForecastOperation, 45.2, isSuccess: true, tenantId: SampleTenantId);
            Console.WriteLine("    [✓] RecordExecution emitted.");

            // RecordRetry — tracks individual retry attempts
            ResilienceMeter.RecordRetry(WeatherPolicyName, ForecastOperation, 1, tenantId: SampleTenantId);
            Console.WriteLine("    [✓] RecordRetry emitted.");

            // RecordCircuitStateChange — tracks circuit breaker transitions (Closed/Open/HalfOpen)
            ResilienceMeter.RecordCircuitStateChange(WeatherPolicyName, CircuitBreakerState.Open, tenantId: SampleTenantId);
            ResilienceMeter.RecordCircuitStateChange(WeatherPolicyName, CircuitBreakerState.HalfOpen, tenantId: SampleTenantId);
            ResilienceMeter.RecordCircuitStateChange(WeatherPolicyName, CircuitBreakerState.Closed, tenantId: SampleTenantId);
            Console.WriteLine("    [✓] RecordCircuitStateChange (Open, HalfOpen, Closed) emitted.");

            // RecordTimeout — tracks timeout rejections
            ResilienceMeter.RecordTimeout(WeatherPolicyName, ForecastOperation, tenantId: SampleTenantId);
            Console.WriteLine("    [✓] RecordTimeout emitted.");

            // RecordRateLimitRejection — tracks rate limiter rejections
            ResilienceMeter.RecordRateLimitRejection(WeatherPolicyName, ForecastOperation, tenantId: SampleTenantId);
            Console.WriteLine("    [✓] RecordRateLimitRejection emitted.");
        }

        // Summary: All three WithTelemetry() extension targets shown explicitly
        Console.WriteLine("\n --- 1b. WithTelemetry() Extension Targets (all three strategy types) ---");
        var retryWithTelemetry = new RetryStrategyOptions { MaxRetryAttempts = 2, Delay = TimeSpan.FromMilliseconds(50) }.WithTelemetry();
        var cbWithTelemetry = new CircuitBreakerStrategyOptions { MinimumThroughput = 5, SamplingDuration = TimeSpan.FromSeconds(10) }.WithTelemetry();
        var timeoutWithTelemetry = new TimeoutStrategyOptions { Timeout = TimeSpan.FromSeconds(3) }.WithTelemetry();

        Console.WriteLine($"    RetryStrategyOptions.WithTelemetry()         -> OnRetry hooked: {retryWithTelemetry.OnRetry != null}");
        Console.WriteLine($"    CircuitBreakerStrategyOptions.WithTelemetry() -> OnCircuitOpened hooked: {cbWithTelemetry.OnCircuitOpened != null}");
        Console.WriteLine($"    TimeoutStrategyOptions.WithTelemetry()        -> OnTimeout hooked: {timeoutWithTelemetry.OnTimeout != null}");

        // 1c. Multi-Tenant Metrics Tagging (IncludeTenantIdTag)
        Console.WriteLine("\n --- 1c. Multi-Tenant Metrics Tagging (ResilienceMeter.IncludeTenantIdTag) ---");
        var previousTenantTagSetting = ResilienceMeter.IncludeTenantIdTag;
        try
        {
            ResilienceMeter.IncludeTenantIdTag = true;
            Console.WriteLine($"    ResilienceMeter.IncludeTenantIdTag enabled: {ResilienceMeter.IncludeTenantIdTag}");
            ResilienceMeter.RecordExecution(WeatherPolicyName, "MultiTenantForecast", 32.1, isSuccess: true, tenantId: "TENANT-GLOBAL-ENTERPRISE");
            Console.WriteLine("    [✓] Recorded execution with explicit multi-tenant dimension tag 'resilience.tenant_id'.");
        }
        finally
        {
            ResilienceMeter.IncludeTenantIdTag = previousTenantTagSetting;
        }

        // 1d. Trace Exception Sanitization (ResilienceActivitySource.ExceptionSanitizer)
        Console.WriteLine("\n --- 1d. Trace Exception Sanitization (ResilienceActivitySource.ExceptionSanitizer) ---");
        var previousSanitizer = ResilienceActivitySource.ExceptionSanitizer;
        try
        {
            ResilienceActivitySource.ExceptionSanitizer = ex =>
            {
                var sanitizedMessage = ex.Message.Replace("Bearer secret-token-12345", "[REDACTED-TOKEN]", StringComparison.OrdinalIgnoreCase);
                return (sanitizedMessage, ex.StackTrace ?? string.Empty);
            };

            using var traceActivity = ResilienceActivitySource.StartExecutionActivity(WeatherPolicyName, "SecuredHttpCall", SampleTenantId);
            var sensitiveEx = new HttpRequestException("Call failed with auth header: Bearer secret-token-12345");
            ResilienceActivitySource.RecordException(traceActivity, sensitiveEx);
            Console.WriteLine("    [✓] Recorded exception with sanitized credentials via ExceptionSanitizer.");
        }
        finally
        {
            ResilienceActivitySource.ExceptionSanitizer = previousSanitizer;
        }

        // 1e. Cardinality Bounds & Payload Enrichment Flags
        var prevOpTag = ResilienceMeter.IncludeOperationNameTag;
        var prevMaxOpLen = ResilienceMeter.MaxOperationNameLength;
        var prevEnrichPayload = ResilienceActivitySource.EnrichWithPayload;
        try
        {
            ResilienceMeter.IncludeOperationNameTag = true;
            ResilienceMeter.MaxOperationNameLength = 48;
            ResilienceActivitySource.EnrichWithPayload = true;

            using var payloadActivity = ResilienceActivitySource.StartExecutionActivity(WeatherPolicyName, "EnrichedCall", SampleTenantId);
            ResilienceActivitySource.AttachRequestPayload(payloadActivity, "{\"apiKey\":\"secret-value\",\"orderId\":10}");
            ResilienceActivitySource.AttachResponsePayload(payloadActivity, "{\"status\":\"ok\"}");
            Console.WriteLine($"    [✓] OpenTelemetry cardinality & payload flags verified (MaxLen={ResilienceMeter.MaxOperationNameLength}, Enrich={ResilienceActivitySource.EnrichWithPayload}).");
        }
        finally
        {
            ResilienceMeter.IncludeOperationNameTag = prevOpTag;
            ResilienceMeter.MaxOperationNameLength = prevMaxOpLen;
            ResilienceActivitySource.EnrichWithPayload = prevEnrichPayload;
        }

        // 2. Minimal API Endpoint Metadata & Endpoint Filter Demonstration
        Console.WriteLine("\n --- 2. ASP.NET Core Endpoint Metadata & ResilienceEndpointFilter ---");
        var metadata = new ResilienceEndpointMetadata(WeatherPolicyName);
        Console.WriteLine($"    ResilienceEndpointMetadata configured for endpoint: PolicyName='{metadata.PolicyName}', ToString='{metadata}'");

        var webBuilder = WebApplication.CreateSlimBuilder();
        webBuilder.Services.AddEricksonLopezResilience();
        webBuilder.Services.AddResiliencePolicy("minimal-endpoint-policy", b => b.AddTimeout(TimeSpan.FromSeconds(2)));
        await using var app = webBuilder.Build();
        RequestDelegate healthDelegate = static ctx =>
        {
            ctx.Response.StatusCode = StatusCodes.Status200OK;
            return Task.CompletedTask;
        };
        app.MapGet("/health/resilient", healthDelegate).RequireResilience("minimal-endpoint-policy");

        var filter = new ResilienceEndpointFilter();
        var endpoint = new RouteEndpoint(
            _ => Task.CompletedTask,
            Microsoft.AspNetCore.Routing.Patterns.RoutePatternFactory.Parse("/api/orders/{id}"),
            0,
            new EndpointMetadataCollection(new ResilienceEndpointMetadata("minimal-endpoint-policy")),
            "ShowcaseEndpoint");
        var httpContext = new DefaultHttpContext { RequestServices = app.Services };
        httpContext.Request.Method = HttpMethods.Get;
        httpContext.Request.Path = "/api/orders/42";
        httpContext.SetEndpoint(endpoint);

        var filterInvocation = new DefaultEndpointFilterInvocationContext(httpContext);
        var filterResult = await filter.InvokeAsync(filterInvocation, _ => ValueTask.FromResult<object?>("EndpointFilterExecuted"));
        Console.WriteLine($"    [✓] RouteHandlerBuilder.RequireResilience & ResilienceEndpointFilter.InvokeAsync verified: '{filterResult}'");

        Console.WriteLine("\n [✓] Level 9 Completed successfully.");
        Console.WriteLine("--------------------------------------------------------------------------------\n");
    }

    private sealed class DeterministicTransientHttpHandler : HttpMessageHandler
    {
        private int _calls;

        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            var attempt = Interlocked.Increment(ref _calls);
            if (attempt == 1)
            {
                throw new HttpRequestException("Simulated transient gateway error", null, HttpStatusCode.ServiceUnavailable);
            }

            return Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK)
            {
                Content = new StringContent("Forecast: Sunny 28C")
            });
        }
    }
}
