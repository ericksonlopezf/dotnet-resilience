# Quickstart — EricksonLopez.Resilience

Get started with **EricksonLopez.Resilience** in .NET 10 in under 5 minutes. This guide walks through package installation, dependency injection registration, `Result<T>`-aware retry classification, and executing resilient operations.

---

## 1. Installation

Install the core resilience packages into your .NET 10 project:

```bash
dotnet add package EricksonLopez.Resilience.Abstractions
dotnet add package EricksonLopez.Resilience
dotnet add package EricksonLopez.Resilience.Polly
dotnet add package EricksonLopez.Resilience.DependencyInjection
```

Optional ecosystem packages:

```bash
dotnet add package EricksonLopez.Resilience.AspNetCore
dotnet add package EricksonLopez.Resilience.Mediator
dotnet add package EricksonLopez.Resilience.OpenTelemetry
```

---

## 2. Minimal Dependency Injection Setup

Register the resilience engine and configure named or strongly-typed policies during application startup:

```csharp
using System;
using EricksonLopez.Resilience;
using EricksonLopez.Resilience.DependencyInjection;
using EricksonLopez.Resilience.Extensions;
using EricksonLopez.Resilience.Options;
using Microsoft.Extensions.DependencyInjection;

var services = new ServiceCollection();

// 1. Register core resilience infrastructure & Polly v8 adapter
services.AddEricksonLopezResilience(options =>
{
    // Standard resilience preset (30s timeout + 3 exponential jitter retries + circuit breaker)
    options.AddPolicy("external-billing-api", builder =>
    {
        builder.AddStandardResilience();
    });

    // Typed pipeline with fallback and speculative hedging
    options.AddPipeline<string>("catalog-search-pipeline", builder =>
    {
        builder
            .AddTimeout(TimeSpan.FromSeconds(2))
            .AddResultRetry(retry =>
            {
                retry.MaxRetryAttempts = 2;
                retry.Delay = TimeSpan.FromMilliseconds(100);
                retry.BackoffType = BackoffType.ExponentialWithJitter;
            })
            .AddFallback(fallback =>
            {
                fallback.FallbackAction = static ct => new ValueTask<string>("cached-catalog-fallback");
            });
    });
});

var provider = services.BuildServiceProvider();
```

---

## 3. Executing Resilient Operations

Resolve `IResilienceExecutor` for named policies or `IResiliencePipelineRegistry` for strongly-typed pipelines:

```csharp
using System;
using System.Threading;
using System.Threading.Tasks;
using EricksonLopez.Resilience;
using EricksonLopez.Result;
using Microsoft.Extensions.DependencyInjection;

var executor = provider.GetRequiredService<IResilienceExecutor>();

// Execute an operation Returning Result<T> (transient ErrorType.Unavailable automatically triggers retry)
var result = await executor.ExecuteAsync<Result<string>>(
    policyName: "external-billing-api",
    operation: async ct =>
    {
        await Task.Delay(10, ct);
        return Result<string>.Success("INV-2026-001");
    },
    cancellationToken: CancellationToken.None);

Console.WriteLine($"Billing Result Success: {result.IsSuccess}, Value: {result.Value}");
```

---

## 4. ASP.NET Core & HttpClient Integration

Attach resilience policies directly to Minimal API endpoints and typed `HttpClient` registrations:

```csharp
using System;
using EricksonLopez.Resilience.AspNetCore.Extensions;
using EricksonLopez.Resilience.DependencyInjection;
using EricksonLopez.Resilience.OpenTelemetry.Extensions;
using EricksonLopez.Resilience.Options;
using Microsoft.AspNetCore.Builder;
using Microsoft.Extensions.DependencyInjection;

var builder = WebApplication.CreateBuilder(args);

builder.Services.AddEricksonLopezResilience();
builder.Services.AddResiliencePolicy("weather-gateway", pipeline =>
{
    pipeline
        .AddTimeout(new TimeoutStrategyOptions { Timeout = TimeSpan.FromSeconds(3) }.WithTelemetry())
        .AddRetry(new RetryStrategyOptions { MaxRetryAttempts = 3, Delay = TimeSpan.FromMilliseconds(100) }.WithTelemetry())
        .AddCircuitBreaker(new CircuitBreakerStrategyOptions { FailureRatio = 0.5 }.WithTelemetry());
});

builder.Services.AddHttpClient("WeatherClient", client =>
{
    client.BaseAddress = new Uri("https://api.weather.example.com/");
})
.AddResiliencePolicy("weather-gateway");

var app = builder.Build();

app.UseResilience();

app.MapGet("/weather", () => "Sunny, 24C")
   .RequireResilience("weather-gateway");
```

---

## 5. Next Steps

- **[Best Practices](best-practices.md)**: Production strategy ordering, retry budgets, and idempotency rules.
- **[Resilience Policies](policies.md)**: Strongly-typed `ResiliencePolicy` classes and presets.
- **[Result Integration](result-integration.md)**: How `ResultRetryClassifier` evaluates `Result<T>` and `Error` without throwing exceptions.
- **[Transaction Integration](transaction-integration.md)**: Enforcing atomic database rollback on retry across `EricksonLopez.Transaction` boundaries.
