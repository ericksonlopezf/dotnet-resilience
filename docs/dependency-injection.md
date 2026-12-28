# Dependency Injection & Service Configuration

## Overview

The `EricksonLopez.Resilience.DependencyInjection` package provides clean, idiomatic registration extensions for `Microsoft.Extensions.DependencyInjection`.

## Registered Lifetimes

| Service Contract | Default Lifetime | Implementation Type | Description |
|---|---|---|---|
| `IResiliencePipelineRegistry` | Singleton | `ResiliencePipelineRegistry` | Thread-safe concurrent registry of compiled pipelines. |
| `ResiliencePolicyRegistry` | Concrete class *(optional standalone)* | `ResiliencePolicyRegistry` | Registry of declarative `IResiliencePolicy` definitions (registered directly in DI via `AddResiliencePolicy<TPolicy>()`). |
| `IResultRetryClassifier` | Singleton | `ResultRetryClassifier` | Classifies `Result<T>` and errors for retryability. |
| `IErrorClassifier` | Singleton | `ResultRetryClassifier` | Interface for classifying domain `Error` objects. |
| `IResilienceExecutor` | Singleton | `PollyResilienceExecutor` | High-performance executor delegating to compiled pipelines. |

---

## Registration API

```csharp
using System;
using EricksonLopez.Resilience.DependencyInjection;
using EricksonLopez.Resilience.Extensions;

// 1. Register Core Framework
services.AddEricksonLopezResilience();

// 2. Register Strongly-Typed Policy
services.AddResiliencePolicy<OrderProcessingResiliencePolicy>();

// 3. Register Inline Named Policy
services.AddResiliencePolicy("third-party-api", builder =>
{
    builder
        .AddRetry(opt => opt.MaxRetryAttempts = 3)
        .AddTimeout(TimeSpan.FromSeconds(5));
});

// 4. Register Inline Policy with IServiceProvider Access
services.AddResiliencePolicy("dynamic-partner-api", (builder, sp) =>
{
    var options = sp.GetRequiredService<IOptions<PartnerApiOptions>>().Value;
    builder
        .AddRetry(opt => opt.MaxRetryAttempts = options.MaxRetries)
        .AddTimeout(options.Timeout);
});

// 5. Register Policy from IConfigurationSection (Reflection-Free)
services.AddResiliencePolicyFromConfiguration("payments-api", configuration.GetSection("Resilience:Payments"));
```
