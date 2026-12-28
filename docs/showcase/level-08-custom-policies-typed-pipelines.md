# Level 08: Customization — Typed Policies, Custom Classifiers & Seam Replacement

## 1. Strongly-Typed Reusable Policies (`Level8Customization.cs`)
Encapsulate complex strategy chains into reusable, strongly-typed policy definitions deriving from `ResiliencePolicy`:

```csharp
using System;
using EricksonLopez.Resilience;
using EricksonLopez.Resilience.DependencyInjection;
using EricksonLopez.Resilience.Extensions;
using EricksonLopez.Resilience.Options;
using EricksonLopez.Resilience.Policies;
using Microsoft.Extensions.DependencyInjection;

var services = new ServiceCollection();
services.AddEricksonLopezResilience();
services.AddResiliencePolicy<EnterprisePaymentResiliencePolicy>();

public sealed class EnterprisePaymentResiliencePolicy : ResiliencePolicy
{
    public const string PolicyName = "EnterprisePaymentPolicy";
    public override string Name => PolicyName;

    public override void Configure(IResiliencePipelineBuilder builder)
    {
        builder
            .AddTimeout(TimeSpan.FromSeconds(5))
            .AddRetry(opt =>
            {
                opt.MaxRetryAttempts = 3;
                opt.Delay = TimeSpan.FromMilliseconds(100);
                opt.BackoffType = BackoffType.ExponentialWithJitter;
            })
            .AddCircuitBreaker(opt =>
            {
                opt.FailureRatio = 0.5;
                opt.MinimumThroughput = 10;
                opt.SamplingDuration = TimeSpan.FromSeconds(30);
                opt.BreakDuration = TimeSpan.FromSeconds(15);
            });
    }
}
```

---

## 2. Strongly-Typed Pipelines, Fallback, Hedging & Registry
Use `ResiliencePipelineBuilder<TResult>` with `AddFallback`, `AddHedging` (`HedgedActionGenerator`), and `ResiliencePipelineRegistry` (`DisposeAsync`):

```csharp
using System;
using System.Threading;
using System.Threading.Tasks;
using EricksonLopez.Resilience;
using EricksonLopez.Resilience.Builder;
using EricksonLopez.Resilience.Polly.Registration;
using EricksonLopez.Resilience.Registry;

PollyResilienceRegistration.RegisterTypedPipeline<string>();

var typedPipeline = new ResiliencePipelineBuilder<string>("CatalogSearchPipeline")
    .AddFallback(opt => opt.FallbackAction = _ => ValueTask.FromResult("Cached Catalog Results [Offline Mode]"))
    .AddTimeout(TimeSpan.FromSeconds(2))
    .Build();

await using var registry = new ResiliencePipelineRegistry();
registry.Register("catalog-search", typedPipeline);
```

---

## 3. Passthrough Testing, Custom Classifiers & Custom `RateLimiter`
- **Unit Testing**: `PassthroughResiliencePipeline.Instance`, `new PassthroughResiliencePipeline<string>("TypedUnitTestingPipeline")`, and `PassthroughResiliencePipeline.For<int>()`.
- **Policy Registry**: `ResiliencePolicyRegistry.Register` / `TryGetPolicy`.
- **Custom Classifiers**: Implement `IResultRetryClassifier` and `IDatabaseTransientClassifier` (`DbExceptionTransientClassifier.Instance`, `DelegateDatabaseTransientClassifier`, `ResultRetryClassifier.RegisterDatabaseClassifier`).
- **Custom RateLimiter & DI**: `RateLimiterStrategyOptions.CustomRateLimiter`, `AddResiliencePolicy(name, (b, sp) => ...)`, and `AddResiliencePipeline<TResult>(name, (b, sp) => ...)`.
