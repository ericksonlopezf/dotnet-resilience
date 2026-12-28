# Cookbook: Production Recipes Collection

This cookbook provides ready-to-use resilience recipes for `.NET 10 LTS` (`net10.0`) systems using `EricksonLopez.Resilience`. Every recipe below mirrors the compiled, executable implementations in `samples/Showcase/Cookbook/CookbookRecipes.cs`.

---

## Index of Recipes

1. [Recipe 1: Automatic Retry of Transient Errors with Result<T>](#recipe-1-automatic-retry-of-transient-errors-with-resultt)
2. [Recipe 2: Cascading Failure Prevention with Circuit Breaker & Fallback](#recipe-2-cascading-failure-prevention-with-circuit-breaker--fallback)
3. [Recipe 3: Transactional Boundary & Idempotency across Retries](#recipe-3-transactional-boundary--idempotency-across-retries)
4. [Recipe 4: Resilient Pipeline Behavior with Mediator](#recipe-4-resilient-pipeline-behavior-with-mediator)
5. [Recipe 5: Resilient HttpClient with DelegatingHandler & OpenTelemetry](#recipe-5-resilient-httpclient-with-delegatinghandler--opentelemetry)
6. [Recipe 6: Reusable Strongly-Typed Resilience Policies](#recipe-6-reusable-strongly-typed-resilience-policies)
7. [Recipe 7: Traffic Spike Protection with Sliding Window Rate Limiter](#recipe-7-traffic-spike-protection-with-sliding-window-rate-limiter)
8. [Recipe 8: Strongly-Typed Fallback with Custom Value Generation](#recipe-8-strongly-typed-fallback-with-custom-value-generation)
9. [Recipe 9: Zero-Code Dynamic Policy Configuration from IConfiguration](#recipe-9-zero-code-dynamic-policy-configuration-from-iconfiguration)
10. [Recipe 10: Speculative Parallel Hedging for Idempotent Reads](#recipe-10-speculative-parallel-hedging-for-idempotent-reads)
11. [Recipe 11: RateLimitRejectedException Handling & Retry-After Extraction](#recipe-11-ratelimitrejectedexception-handling--retry-after-extraction)
12. [Recipe 12: BackoffType Algorithm Variants](#recipe-12-backofftype-algorithm-variants)
13. [Recipe 13: RateLimiterType Variants](#recipe-13-ratelimitertype-variants)
14. [Recipe 14: Immutable ResilienceContext Builder Chain](#recipe-14-immutable-resiliencecontext-builder-chain)
15. [Recipe 15: Advanced Fallback — OnFallback Callback and Conditional Triggers](#recipe-15-advanced-fallback--onfallback-callback-and-conditional-triggers)
16. [Recipe 16: Direct Options-Object Overloads — AddRateLimiter and AddHedging](#recipe-16-direct-options-object-overloads--addratelimiter-and-addhedging)
17. [Recipe 17: Dynamic Policy Configuration via IServiceProvider](#recipe-17-dynamic-policy-configuration-via-iserviceprovider)
18. [Recipe 18: Privacy-Compliant Tracing with ExceptionSanitizer](#recipe-18-privacy-compliant-tracing-with-exceptionsanitizer)
19. [Recipe 19: Speculative Hedging across Alternate Replicas with HedgedActionGenerator](#recipe-19-speculative-hedging-across-alternate-replicas-with-hedgedactiongenerator)

---

## Recipe 1: Automatic Retry of Transient Errors with Result<T>

### Problem
Exception-only retry strategies fail to handle transient failures modeled functionally as `Result<T>.Failure(Error.Unavailable(...))`, causing transient infrastructure glitches to propagate prematurely without retry.

### Solution
Use `AddResultRetry()` on `IResiliencePipelineBuilder` so `ResultRetryClassifier` evaluates both CLR exceptions and `IResultOutcome` (`Result` / `Result<T>` / `Error`) instances deterministically.

### Complete Code
```csharp
using System;
using System.Threading.Tasks;
using EricksonLopez.Resilience;
using EricksonLopez.Resilience.DependencyInjection;
using EricksonLopez.Resilience.Extensions;
using EricksonLopez.Resilience.Options;
using EricksonLopez.Result;
using Microsoft.Extensions.DependencyInjection;

var services = new ServiceCollection();
services.AddEricksonLopezResilience();
services.AddResiliencePolicy("payment-policy", builder =>
{
    builder.AddResultRetry(opt =>
    {
        opt.MaxRetryAttempts = 2;
        opt.Delay = TimeSpan.FromMilliseconds(50);
        opt.BackoffType = BackoffType.ExponentialWithJitter;
        opt.OnRetry = ctx =>
        {
            Console.WriteLine($"Retry #{ctx.AttemptNumber}");
            return ValueTask.CompletedTask;
        };
    });
});

await using var sp = services.BuildServiceProvider();
var executor = sp.GetRequiredService<IResilienceExecutor>();

var attempt = 0;
var result = await executor.ExecuteAsync(
    "payment-policy",
    async ctx =>
    {
        attempt++;
        if (attempt == 1)
        {
            return Result<string>.Failure(Error.Unavailable("Svc.Busy", "Service temporarily unavailable"));
        }

        return await ValueTask.FromResult(Result<string>.Success("Data synchronized"));
    },
    ResilienceContext.Create("payment-policy"));
```

### Explanation
`AddResultRetry` hooks `ResultRetryClassifier.Instance.ClassifyResult` and `ClassifyException` into `RetryStrategyOptions`. `Error.Unavailable` carries `ErrorType.Unavailable` (`RetryabilityDecision.Retry`), so attempt 1 triggers `OnRetry` and retries cleanly, while `Error.Validation` returns `RetryabilityDecision.DoNotRetry` and exits immediately.

### Best Practices
- Assign `ErrorRetryability.Transient` or `ErrorType.Unavailable`/`ErrorType.Infrastructure` only to recoverable infrastructure faults.

### Common Pitfalls
- Retrying domain validation failures (`Error.Validation`, `Error.Conflict`), which wastes latency and downstream quota.

---

## Recipe 2: Cascading Failure Prevention with Circuit Breaker & Fallback

### Problem
Repeatedly invoking a persistently unhealthy downstream dependency ties up sockets, threads, and timeout budgets across upstream callers.

### Solution
Configure `AddCircuitBreaker()` with calibrated `FailureRatio`, `MinimumThroughput`, `SamplingDuration`, and `BreakDuration`, and intercept `CircuitBrokenException` to return a degraded fallback response.

### Complete Code
```csharp
using System;
using System.Net.Http;
using System.Threading.Tasks;
using EricksonLopez.Resilience;
using EricksonLopez.Resilience.DependencyInjection;
using EricksonLopez.Resilience.Exceptions;
using Microsoft.Extensions.DependencyInjection;

var services = new ServiceCollection();
services.AddEricksonLopezResilience();
services.AddResiliencePolicy("inventory-circuit", builder =>
{
    builder.AddCircuitBreaker(opt =>
    {
        opt.FailureRatio = 0.5;
        opt.MinimumThroughput = 2;
        opt.SamplingDuration = TimeSpan.FromSeconds(5);
        opt.BreakDuration = TimeSpan.FromSeconds(2);
        opt.OnCircuitOpened = ctx =>
        {
            Console.WriteLine($"Circuit opened for {ctx.BreakDuration?.TotalSeconds}s");
            return ValueTask.CompletedTask;
        };
    });
});

await using var sp = services.BuildServiceProvider();
var executor = sp.GetRequiredService<IResilienceExecutor>();

string response;
try
{
    response = await executor.ExecuteAsync("inventory-circuit", ct => ValueTask.FromResult("Live response"));
}
catch (CircuitBrokenException ex)
{
    response = $"Cached fallback (retry after {ex.RetryAfter?.TotalSeconds:F1}s)";
}
```

### Explanation
When failures within `SamplingDuration` reach `MinimumThroughput` and meet `FailureRatio`, the breaker transitions from `Closed` to `Open` and invokes `OnCircuitOpened`. Subsequent executions throw `CircuitBrokenException` immediately without calling the target delegate until `BreakDuration` elapses.

### Best Practices
- Tune `MinimumThroughput` (`>= 10` in production) to avoid false-positive trips during low traffic.

### Common Pitfalls
- Setting `SamplingDuration` too short for infrequent traffic, preventing the breaker from observing enough samples.

---

## Recipe 3: Transactional Boundary & Idempotency across Retries

### Problem
Retrying a database operation inside an already-open `DbContext` or aborted transaction corrupts change tracking and fails with transaction-state errors.

### Solution
Use `AddDatabaseResilience()` and open a fresh Unit of Work / database transaction *inside* the execution delegate on every attempt while keeping the correlation/idempotency key constant in `ResilienceContext`.

### Complete Code
```csharp
using System;
using System.Threading;
using System.Threading.Tasks;
using EricksonLopez.Resilience;
using EricksonLopez.Resilience.DependencyInjection;
using EricksonLopez.Resilience.Extensions;
using EricksonLopez.Result;
using Microsoft.Extensions.DependencyInjection;

var services = new ServiceCollection();
services.AddEricksonLopezResilience();
services.AddResiliencePolicy("db-tx", builder =>
    builder.AddDatabaseResilience(TimeSpan.FromSeconds(5), maxRetries: 2));

await using var sp = services.BuildServiceProvider();
var executor = sp.GetRequiredService<IResilienceExecutor>();

var idempotencyKey = "IDEM-RECIPE-9001";
var context = ResilienceContext.Create("db-tx").WithCorrelationId(idempotencyKey);
var attempt = 0;

var result = await executor.ExecuteAsync(
    "db-tx",
    async ctx =>
    {
        attempt++;
        if (attempt == 1)
        {
            return Result<string>.Failure(Error.Infrastructure("Db.ConcurrencyConflict", "Retryable conflict"));
        }

        await Task.Delay(5, ctx.CancellationToken);
        return Result<string>.Success($"Committed with key {ctx.CorrelationId}");
    },
    context,
    CancellationToken.None);
```

### Explanation
`AddDatabaseResilience` layers a `Timeout` outside `AddResultRetry` with `200ms` exponential jitter. Because each retry invocation creates a new transaction scope and passes the immutable `CorrelationId` via `ResilienceContext`, attempt 2 reloads fresh state and commits idempotently.

### Best Practices
- Always scope `using var transaction` inside the `ExecuteAsync` callback, never outside it.

### Common Pitfalls
- Reusing a faulted `DbContext` or regenerating a new idempotency key inside the retry callback.

---

## Recipe 4: Resilient Pipeline Behavior with Mediator

### Problem
Invoking `IResilienceExecutor` manually in every CQRS command and query handler introduces repetitive infrastructure boilerplate.

### Solution
Implement `IResilientRequest` on commands/queries and register `services.AddResiliencePipelineBehavior()` so `ResiliencePipelineBehavior<TRequest, TResponse>` wraps execution with zero-allocation struct continuations (`where TNext : struct, INext<TResponse>`).

### Complete Code
```csharp
using System;
using System.Threading;
using System.Threading.Tasks;
using EricksonLopez.Mediator;
using EricksonLopez.Resilience;
using EricksonLopez.Resilience.DependencyInjection;
using EricksonLopez.Resilience.Extensions;
using EricksonLopez.Resilience.Mediator.Behaviors;
using EricksonLopez.Resilience.Mediator.Contracts;
using EricksonLopez.Resilience.Mediator.Extensions;
using EricksonLopez.Result;
using Microsoft.Extensions.DependencyInjection;

var services = new ServiceCollection();
services.AddEricksonLopezResilience();
services.AddResiliencePolicy("create-customer-policy", builder => builder.AddStandardResilience());
services.AddResiliencePipelineBehavior();

await using var sp = services.BuildServiceProvider();
var executor = sp.GetRequiredService<IResilienceExecutor>();
var behavior = new ResiliencePipelineBehavior<CreateCustomerCommand, Result<string>>(executor);
var command = new CreateCustomerCommand("Acme Corp", "create-customer-policy");
var next = new StructContinuation<Result<string>>(() => ValueTask.FromResult(Result<string>.Success("CUST-2026")));
var response = await behavior.Handle(command, next, CancellationToken.None);

public sealed record CreateCustomerCommand(string Name, string ResiliencePolicy)
    : ICommand<Result<string>>, IResilientRequest;

public readonly struct StructContinuation<T> : INext<T>
{
    private readonly Func<ValueTask<T>> _callback;
    public StructContinuation(Func<ValueTask<T>> callback) => _callback = callback;
    public ValueTask<T> InvokeAsync() => _callback();
}
```

### Explanation
`ResiliencePipelineBehavior<TRequest, TResponse>` checks `request is IResilientRequest` without reflection. When `ResiliencePolicy` is non-whitespace, it creates a `ResilienceContext` named after `typeof(TRequest).Name`, invokes `IResilienceExecutor.ExecuteAsync`, and sets `ResilienceExecutionContextScope` for inner handlers.

### Best Practices
- Centralize policy name constants in shared application contracts to prevent mismatches between requests and DI setup.

### Common Pitfalls
- Implementing `IResilientRequest` without registering the named policy in `IServiceCollection`, which throws `ResiliencePolicyNotFoundException`.

---

## Recipe 5: Resilient HttpClient with DelegatingHandler & OpenTelemetry

### Problem
Manual retry loops around `HttpClient` calls duplicate error handling, risk leaking intermediate `HttpResponseMessage` sockets, and lack bounded request content buffering.

### Solution
Attach `AddResiliencePolicy(policyName, configureOptions)` or `AddStandardResilienceHandler()` to `IHttpClientBuilder`.

### Complete Code
```csharp
using System;
using System.Net;
using System.Net.Http;
using System.Threading;
using System.Threading.Tasks;
using EricksonLopez.Resilience.AspNetCore.Extensions;
using EricksonLopez.Resilience.AspNetCore.Http;
using EricksonLopez.Resilience.DependencyInjection;
using EricksonLopez.Resilience.Extensions;
using Microsoft.Extensions.DependencyInjection;

var services = new ServiceCollection();
services.AddEricksonLopezResilience();
services.AddResiliencePolicy("billing-api-policy", builder =>
{
    builder.AddTimeout(TimeSpan.FromSeconds(2))
           .AddRetry(opt => { opt.MaxRetryAttempts = 2; opt.Delay = TimeSpan.FromMilliseconds(50); });
});

services.AddHttpClient("BillingClient", c => c.BaseAddress = new Uri("https://billing.example.com/"))
    .AddResiliencePolicy("billing-api-policy", opt =>
    {
        opt.MaxBufferSize = ResilienceDelegatingHandlerOptions.DefaultMaxBufferSize;
        opt.BufferRequestContent = true;
    })
    .ConfigurePrimaryHttpMessageHandler(() => new StubHttpHandler());

await using var sp = services.BuildServiceProvider();
var client = sp.GetRequiredService<IHttpClientFactory>().CreateClient("BillingClient");
using var response = await client.GetAsync("invoices/latest");

internal sealed class StubHttpHandler : HttpMessageHandler
{
    protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken) =>
        Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK));
}
```

### Explanation
`ResilienceDelegatingHandler` buffers request content up to `MaxBufferSize` (`10 MiB` default) before retrying, disposes any intermediate `HttpResponseMessage` from failed attempts, and forwards `ResilienceExecutionContextScope` tokens to the inner `HttpMessageHandler`.

### Best Practices
- Disable `BufferRequestContent` or bypass `ResilienceDelegatingHandler` for large streaming uploads exceeding `MaxBufferSize`.

### Common Pitfalls
- Retrying non-idempotent `POST`/`PATCH` calls without an idempotency key header.

---

## Recipe 6: Reusable Strongly-Typed Resilience Policies

### Problem
Repeating inline policy lambdas with string literals across services causes configuration drift and typos.

### Solution
Subclass `ResiliencePolicy` and register it with `services.AddResiliencePolicy<TPolicy>()`.

### Complete Code
```csharp
using System;
using System.Threading.Tasks;
using EricksonLopez.Resilience;
using EricksonLopez.Resilience.DependencyInjection;
using EricksonLopez.Resilience.Extensions;
using EricksonLopez.Resilience.Policies;
using Microsoft.Extensions.DependencyInjection;

var services = new ServiceCollection();
services.AddResiliencePolicy<ReportingServicePolicy>();

await using var sp = services.BuildServiceProvider();
var executor = sp.GetRequiredService<IResilienceExecutor>();
var report = await executor.ExecuteAsync(
    ReportingServicePolicy.PolicyName,
    ct => ValueTask.FromResult("Consolidated enterprise report"));

public sealed class ReportingServicePolicy : ResiliencePolicy
{
    public const string PolicyName = "ReportingServicePolicy";
    public override string Name => PolicyName;

    public override void Configure(IResiliencePipelineBuilder builder)
    {
        builder.AddTimeout(TimeSpan.FromSeconds(10))
               .AddRetry(opt => { opt.MaxRetryAttempts = 2; opt.Delay = TimeSpan.FromMilliseconds(100); });
    }
}
```

### Explanation
`AddResiliencePolicy<TPolicy>()` registers `TPolicy` as an `IResiliencePolicy` singleton supporting DI constructor injection. At first `IResiliencePipelineRegistry` resolution, `PolicyRegistry` stores the definition and `ResiliencePipelineBuilder` compiles it via Polly.

### Best Practices
- Expose `public const string PolicyName` on each `ResiliencePolicy` subclass so callers reference a compile-time constant.

### Common Pitfalls
- Injecting scoped services into a `ResiliencePolicy` constructor (policies are compiled as singletons).

---

## Recipe 7: Traffic Spike Protection with Sliding Window Rate Limiter

### Problem
Unbounded traffic bursts exhaust downstream database connection pools and degrade latency across all tenants.

### Solution
Configure `AddRateLimiter()` with `RateLimiterType.SlidingWindow`, `PermitLimit`, `QueueLimit`, and `OnRejected`.

### Complete Code
```csharp
using System;
using System.Threading.Tasks;
using EricksonLopez.Resilience;
using EricksonLopez.Resilience.DependencyInjection;
using EricksonLopez.Resilience.Options;
using Microsoft.Extensions.DependencyInjection;

var services = new ServiceCollection();
services.AddEricksonLopezResilience();
services.AddResiliencePolicy("sliding-rate-policy", builder =>
{
    builder.AddRateLimiter(opt =>
    {
        opt.LimiterType = RateLimiterType.SlidingWindow;
        opt.PermitLimit = 10;
        opt.QueueLimit = 2;
        opt.Window = TimeSpan.FromSeconds(1);
        opt.OnRejected = ctx =>
        {
            Console.WriteLine($"Rejected. Retry-After: {ctx.RetryAfter?.TotalSeconds:F1}s");
            return ValueTask.CompletedTask;
        };
    });
});

await using var sp = services.BuildServiceProvider();
var executor = sp.GetRequiredService<IResilienceExecutor>();
await executor.ExecuteAsync("sliding-rate-policy", ct => ValueTask.CompletedTask);
```

### Explanation
`PollyPipelineBuilderTranslator` constructs a 4-segment `SlidingWindowRateLimiter` (`Window.Ticks >= 4`), tracks it in the pipeline's disposable list, and rejects excess requests with `RateLimitRejectedException` after invoking `OnRejected`.

### Best Practices
- Keep `QueueLimit = 0` on latency-sensitive edge APIs so overload sheds immediately with HTTP 429.

### Common Pitfalls
- Setting an excessively large `QueueLimit`, which converts fast overload rejection into queued timeout cascades.

---

## Recipe 8: Strongly-Typed Fallback with Custom Value Generation

### Problem
Read-only queries that exhaust retries or encounter downstream outages should return safe degraded data instead of failing the caller.

### Solution
Register the typed pipeline via `PollyResilienceRegistration.RegisterTypedPipeline<TResult>()` (or DI `AddResiliencePipeline<TResult>`) and configure `ResiliencePipelineBuilder<TResult>.AddFallback(...)`.

### Complete Code
```csharp
using System;
using System.Net.Http;
using System.Threading.Tasks;
using EricksonLopez.Resilience;
using EricksonLopez.Resilience.Builder;
using EricksonLopez.Resilience.Extensions;
using EricksonLopez.Resilience.Polly.Registration;

PollyResilienceRegistration.RegisterTypedPipeline<string>();

await using var pipeline = new ResiliencePipelineBuilder<string>("user-profile-query")
    .AddFallback(opt =>
    {
        opt.FallbackAction = ctx => ValueTask.FromResult("Anonymous Guest Profile [Degraded]");
    })
    .AddTimeout(TimeSpan.FromSeconds(2))
    .AddRetry(opt =>
    {
        opt.MaxRetryAttempts = 1;
        opt.Delay = TimeSpan.FromMilliseconds(50);
    })
    .Build();

var profile = await pipeline.ExecuteAsync(
    ctx => throw new HttpRequestException("Identity provider unreachable"),
    ResilienceContext.Create("user-profile-query"));
```

### Explanation
`AddFallback` wraps inner `Timeout` and `Retry` strategies. When retries exhaust, `FallbackAction` receives `FallbackContext` (`Context`, `Exception`, `Result`) and produces the degraded `string` result.

### Best Practices
- Restrict fallback responses strictly to idempotent read queries where stale or default data is acceptable.

### Common Pitfalls
- Applying silent fallback defaults to state-mutating commands or security authorization checks.

---

## Recipe 9: Zero-Code Dynamic Policy Configuration from IConfiguration

### Problem
Hardcoding timeouts, retry counts, and circuit thresholds requires code changes and redeployments to tune production behavior.

### Solution
Use `services.AddResiliencePolicyFromConfiguration(policyName, section)` for reflection-free, Native AOT-safe binding from `IConfigurationSection`.

### Complete Code
```csharp
using System.Collections.Generic;
using System.Threading.Tasks;
using EricksonLopez.Resilience;
using EricksonLopez.Resilience.DependencyInjection;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

var settings = new Dictionary<string, string?>
{
    ["Resilience:NotificationPolicy:Timeout:TimeoutSeconds"] = "3",
    ["Resilience:NotificationPolicy:Retry:MaxRetryAttempts"] = "2",
    ["Resilience:NotificationPolicy:Retry:DelayMilliseconds"] = "100",
    ["Resilience:NotificationPolicy:Retry:BackoffType"] = "ExponentialWithJitter",
    ["Resilience:NotificationPolicy:CircuitBreaker:FailureRatio"] = "0.5",
    ["Resilience:NotificationPolicy:CircuitBreaker:MinimumThroughput"] = "4",
    ["Resilience:NotificationPolicy:CircuitBreaker:SamplingDurationSeconds"] = "15",
    ["Resilience:NotificationPolicy:CircuitBreaker:BreakDurationSeconds"] = "10"
};

var config = new ConfigurationBuilder().AddInMemoryCollection(settings).Build();
var services = new ServiceCollection();
services.AddEricksonLopezResilience();
services.AddResiliencePolicyFromConfiguration("notification-policy", config.GetSection("Resilience:NotificationPolicy"));

await using var sp = services.BuildServiceProvider();
var executor = sp.GetRequiredService<IResilienceExecutor>();
var result = await executor.ExecuteAsync("notification-policy", ct => ValueTask.FromResult("Queued"));
```

### Explanation
`ResilienceConfigurationExtensions` binds `RateLimiter`, `Timeout`, `Retry`, and `CircuitBreaker` sub-sections using invariant scalar parsers (`int.TryParse`, `double.TryParse`, `TimeSpan.TryParse` requiring `:`) and typed `Enum.TryParse<T>` without `ConfigurationBinder` reflection.

### Best Practices
- Use explicit `Timeout` (`00:00:03`) or `TimeoutSeconds` (`3`) keys rather than bare integers in `TimeSpan` fields.

### Common Pitfalls
- Supplying out-of-range configuration values (e.g. `FailureRatio = 0` or `BreakDuration < 10ms`), which fails fast with `ResilienceConfigurationException` during pipeline compilation.

---

## Recipe 10: Speculative Parallel Hedging for Idempotent Reads

### Problem
Occasional tail-latency spikes (`P99`) on read replicas degrade caller SLAs even when average latency is low.

### Solution
Configure `ResiliencePipelineBuilder<TResult>.AddHedging(...)` with `MaxHedgedAttempts` and `Delay` to spawn concurrent speculative attempts when the primary call stalls.

### Complete Code
```csharp
using System;
using System.Threading.Tasks;
using EricksonLopez.Resilience;
using EricksonLopez.Resilience.Builder;
using EricksonLopez.Resilience.Extensions;
using EricksonLopez.Resilience.Polly.Registration;

PollyResilienceRegistration.RegisterTypedPipeline<string>();

await using var pipeline = new ResiliencePipelineBuilder<string>("geo-dns-lookup")
    .AddTimeout(TimeSpan.FromSeconds(3))
    .AddHedging(opt =>
    {
        opt.MaxHedgedAttempts = 2;
        opt.Delay = TimeSpan.FromMilliseconds(200);
        opt.OnHedging = ctx =>
        {
            Console.WriteLine($"Speculative attempt #{ctx.AttemptNumber}");
            return ValueTask.CompletedTask;
        };
    })
    .Build();

var resolved = await pipeline.ExecuteAsync(
    async ctx =>
    {
        await Task.Delay(20, ctx.CancellationToken);
        return "192.168.1.100";
    },
    ResilienceContext.Create("geo-dns-lookup"));
```

### Explanation
If the primary attempt does not complete within `Delay`, Polly v8 launches up to `MaxHedgedAttempts` concurrent branches and cancels slower losing branches once a valid outcome wins.

### Best Practices
- Restrict parallel hedging strictly to idempotent, side-effect-free read queries.

### Common Pitfalls
- Enabling hedging on untyped `IResiliencePipelineBuilder` expecting parallel execution (untyped hedging falls back to sequential retries).

---

## Recipe 11: RateLimitRejectedException Handling & Retry-After Extraction

### Problem
Unhandled rate-limiter rejections surface as generic `500` errors without advising callers when permits replenish.

### Solution
Catch `RateLimitRejectedException` and read `PolicyName` and `RetryAfter` to emit accurate retry hints or HTTP `429` headers.

### Complete Code
```csharp
using System;
using System.Threading.Tasks;
using EricksonLopez.Resilience;
using EricksonLopez.Resilience.DependencyInjection;
using EricksonLopez.Resilience.Exceptions;
using Microsoft.Extensions.DependencyInjection;

var services = new ServiceCollection();
services.AddEricksonLopezResilience();
services.AddResiliencePolicy("strict-rate", builder =>
{
    builder.AddRateLimiter(opt =>
    {
        opt.PermitLimit = 1;
        opt.QueueLimit = 0;
        opt.Window = TimeSpan.FromMinutes(1);
    });
});

await using var sp = services.BuildServiceProvider();
var executor = sp.GetRequiredService<IResilienceExecutor>();
await executor.ExecuteAsync("strict-rate", ct => ValueTask.CompletedTask);

string outcome;
try
{
    outcome = await executor.ExecuteAsync("strict-rate", ct => ValueTask.FromResult("OK"));
}
catch (RateLimitRejectedException ex)
{
    outcome = $"Rejected by '{ex.PolicyName}', retry after {ex.RetryAfter?.TotalSeconds ?? 1.0:F0}s";
}
```

### Explanation
When all permits and queue slots are exhausted, `PollyResiliencePipeline` translates Polly's `RateLimiterRejectedException` into first-party `RateLimitRejectedException`, preserving `RetryAfter` metadata from the underlying `RateLimitLease`.

### Best Practices
- Map `RateLimitRejectedException` to HTTP `429 Too Many Requests` with a `Retry-After` response header at API boundaries.

### Common Pitfalls
- Retrying `RateLimitRejectedException` immediately in an inner retry loop, amplifying saturation.

---

## Recipe 12: BackoffType Algorithm Variants

### Problem
Fixed retry delays synchronize client retries into correlated thundering-herd waves against recovering services.

### Solution
Choose the `BackoffType` variant (`Constant`, `Linear`, `Exponential`, or `ExponentialWithJitter`) tailored to the downstream workload.

### Complete Code
```csharp
using System;
using System.Threading.Tasks;
using EricksonLopez.Resilience;
using EricksonLopez.Resilience.DependencyInjection;
using EricksonLopez.Resilience.Options;
using Microsoft.Extensions.DependencyInjection;

var services = new ServiceCollection();
services.AddEricksonLopezResilience();

foreach (var backoff in new[] { BackoffType.Constant, BackoffType.Linear, BackoffType.Exponential, BackoffType.ExponentialWithJitter })
{
    services.AddResiliencePolicy($"backoff-{backoff}", builder =>
        builder.AddRetry(opt =>
        {
            opt.MaxRetryAttempts = 2;
            opt.Delay = TimeSpan.FromMilliseconds(25);
            opt.MaxDelay = TimeSpan.FromSeconds(1);
            opt.BackoffType = backoff;
        }));
}

await using var sp = services.BuildServiceProvider();
var executor = sp.GetRequiredService<IResilienceExecutor>();
await executor.ExecuteAsync("backoff-ExponentialWithJitter", ct => ValueTask.FromResult("ok"));
```

### Explanation
`PollyPipelineBuilderTranslator.MapBackoffType` maps `Constant`, `Linear`, and `Exponential` to Polly's `DelayBackoffType` and enables `UseJitter = true` specifically for `BackoffType.ExponentialWithJitter` (the default).

### Best Practices
- Default to `BackoffType.ExponentialWithJitter` with an explicit `MaxDelay` cap for distributed RPC and database calls.

### Common Pitfalls
- Using `BackoffType.Constant` across high-concurrency clients, producing synchronized retry spikes.

---

## Recipe 13: RateLimiterType Variants

### Problem
Selecting an unsuitable rate-limiting algorithm allows boundary double-bursts or fails to cap concurrent in-flight work.

### Solution
Pick `RateLimiterType.SlidingWindow`, `FixedWindow`, `TokenBucket`, or `Concurrency` based on traffic smoothing vs. concurrency-bounding needs.

### Complete Code
```csharp
using System;
using System.Threading.Tasks;
using EricksonLopez.Resilience;
using EricksonLopez.Resilience.DependencyInjection;
using EricksonLopez.Resilience.Options;
using Microsoft.Extensions.DependencyInjection;

var services = new ServiceCollection();
services.AddEricksonLopezResilience();
services.AddResiliencePolicy("rate-sliding", b => b.AddRateLimiter(o => { o.LimiterType = RateLimiterType.SlidingWindow; o.PermitLimit = 100; o.Window = TimeSpan.FromSeconds(1); }));
services.AddResiliencePolicy("rate-fixed", b => b.AddRateLimiter(o => { o.LimiterType = RateLimiterType.FixedWindow; o.PermitLimit = 100; o.Window = TimeSpan.FromSeconds(1); }));
services.AddResiliencePolicy("rate-token", b => b.AddRateLimiter(o => { o.LimiterType = RateLimiterType.TokenBucket; o.PermitLimit = 100; o.Window = TimeSpan.FromSeconds(1); }));
services.AddResiliencePolicy("rate-concurrency", b => b.AddRateLimiter(o => { o.LimiterType = RateLimiterType.Concurrency; o.PermitLimit = 50; o.QueueLimit = 5; }));

await using var sp = services.BuildServiceProvider();
var executor = sp.GetRequiredService<IResilienceExecutor>();
await executor.ExecuteAsync("rate-concurrency", ct => ValueTask.CompletedTask);
```

### Explanation
`PollyPipelineBuilderTranslator.ResolveRateLimiter` instantiates the matching `System.Threading.RateLimiting.RateLimiter` (`SlidingWindowRateLimiter`, `FixedWindowRateLimiter`, `TokenBucketRateLimiter`, or `ConcurrencyLimiter`) and registers it for deterministic pipeline disposal.

### Best Practices
- Use `RateLimiterType.Concurrency` (or `AddBulkhead`) to bound finite resources such as database connection pools.

### Common Pitfalls
- Using `FixedWindow` on public endpoints where double-rate spikes can occur across window boundaries.

---

## Recipe 14: Immutable ResilienceContext Builder Chain

### Problem
Mutating a shared context across concurrent branches or retries introduces race conditions and corrupted tenant/correlation telemetry.

### Solution
Use `ResilienceContext.Create(...)` and copy-on-write `With*` methods (`WithOperationName`, `WithCorrelationId`, `WithTenantId`, `WithAttemptNumber`, `WithCancellationToken`) which return fresh isolated instances while copying custom properties.

### Complete Code
```csharp
using System;
using System.Threading;
using EricksonLopez.Resilience;

var original = ResilienceContext.Create("order-policy", CancellationToken.None);
var enriched = original
    .WithOperationName("FetchUserProfile")
    .WithCorrelationId("CORR-20260101")
    .WithTenantId("TENANT-ACME")
    .WithAttemptNumber(1)
    .SetProperty("RequestId", "REQ-7799");

if (enriched.TryGetProperty<string>("RequestId", out var requestId))
{
    Console.WriteLine($"Tenant={enriched.TenantId}, RequestId={requestId}, OriginalTenant={original.TenantId}");
}
```

### Explanation
Each `With*` method allocates a new `ResilienceContext` only when the field value differs from the current instance and calls `CopyPropertiesTo` so existing property entries travel safely to the derived snapshot.

### Best Practices
- Create or derive a dedicated `ResilienceContext` per operation rather than sharing mutable state across concurrent tasks.

### Common Pitfalls
- Calling `SetProperty` concurrently on the same `ResilienceContext` instance across parallel hedging branches with conflicting keys.

---

## Recipe 15: Advanced Fallback — OnFallback Callback and Conditional Triggers

### Problem
An unconditional fallback masks deterministic programming errors (`ArgumentException`, `UnauthorizedAccessException`) instead of surfacing them.

### Solution
Configure `ShouldHandleException`, `ShouldHandleResult`, and `OnFallback` on `FallbackStrategyOptions<TResult>`.

### Complete Code
```csharp
using System;
using System.Net.Http;
using System.Threading.Tasks;
using EricksonLopez.Resilience;
using EricksonLopez.Resilience.Builder;
using EricksonLopez.Resilience.Polly.Registration;

PollyResilienceRegistration.RegisterTypedPipeline<string>();

await using var pipeline = new ResiliencePipelineBuilder<string>("advanced-fallback")
    .AddFallback(opt =>
    {
        opt.ShouldHandleException = ex => ex is HttpRequestException or TimeoutException;
        opt.ShouldHandleResult = result => result == null || result.StartsWith("ERROR:", StringComparison.Ordinal);
        opt.OnFallback = ctx =>
        {
            Console.WriteLine($"Fallback triggered. Exception={ctx.Exception?.GetType().Name}, Result={ctx.Result}");
            return ValueTask.CompletedTask;
        };
        opt.FallbackAction = _ => ValueTask.FromResult("Cached Response v1.2 [Fallback]");
    })
    .Build();

var value = await pipeline.ExecuteAsync(
    ctx => ValueTask.FromResult("ERROR: Degraded"),
    ResilienceContext.Create("advanced-fallback"));
```

### Explanation
`PollyPipelineBuilderTranslator.AddFallbackTyped` builds a `PredicateBuilder<TResult>` combining `ShouldHandleException` and `ShouldHandleResult`, invokes `OnFallback` with `FallbackContext`, and awaits `FallbackAction`.

### Best Practices
- Always emit structured telemetry or logs inside `OnFallback` so degraded executions remain observable.

### Common Pitfalls
- Catching `Exception` indiscriminately in `ShouldHandleException`, hiding authorization or schema bugs.

---

## Recipe 16: Direct Options-Object Overloads — AddRateLimiter and AddHedging

### Problem
Rebuilding identical strategy lambdas across multiple pipelines creates unnecessary boilerplate.

### Solution
Construct validated `*Options` objects once and pass them directly to the `AddRateLimiter(RateLimiterStrategyOptions)` and `AddHedging(HedgingStrategyOptions)` overloads.

### Complete Code
```csharp
using System;
using System.Threading.Tasks;
using EricksonLopez.Resilience;
using EricksonLopez.Resilience.DependencyInjection;
using EricksonLopez.Resilience.Extensions;
using EricksonLopez.Resilience.Options;
using Microsoft.Extensions.DependencyInjection;

var sharedRateLimiter = new RateLimiterStrategyOptions
{
    Name = "SharedRateLimiter",
    PermitLimit = 50,
    QueueLimit = 5,
    Window = TimeSpan.FromSeconds(10),
    LimiterType = RateLimiterType.TokenBucket
};

var sharedHedging = new HedgingStrategyOptions
{
    Name = "SharedHedging",
    MaxHedgedAttempts = 2,
    Delay = TimeSpan.FromMilliseconds(200),
    ShouldHandleException = ex => ex is TimeoutException
};

var services = new ServiceCollection();
services.AddEricksonLopezResilience();
services.AddResiliencePolicy("shared-options-policy", builder =>
{
    builder
        .AddRateLimiter(sharedRateLimiter)
        .AddTimeout(TimeSpan.FromSeconds(5))
        .AddHedging(sharedHedging);
});

await using var sp = services.BuildServiceProvider();
var executor = sp.GetRequiredService<IResilienceExecutor>();
var result = await executor.ExecuteAsync("shared-options-policy", ct => ValueTask.FromResult("Processed"));
```

### Explanation
All `IResiliencePipelineBuilder` and `ResiliencePipelineBuilder<TResult>` strategy methods provide both direct options-object and `Action<TOptions>` delegate overloads, validating options immediately upon registration.

### Best Practices
- Treat shared options instances as immutable after passing them to any pipeline builder.

### Common Pitfalls
- Mutating a shared `RateLimiterStrategyOptions` or `RetryStrategyOptions` instance after one pipeline has already been built.

---

## Recipe 17: Dynamic Policy Configuration via IServiceProvider

### Problem
Resilience parameters often depend on `IOptions<T>` or environment services registered in the DI container.

### Solution
Use `AddResiliencePolicy(policyName, (builder, sp) => ...)` or `AddResiliencePipeline<TResult>(policyName, (builder, sp) => ...)` to resolve singleton configuration dependencies at pipeline compilation time.

### Complete Code
```csharp
using System;
using System.Threading.Tasks;
using EricksonLopez.Resilience;
using EricksonLopez.Resilience.DependencyInjection;
using EricksonLopez.Resilience.Extensions;
using EricksonLopez.Resilience.Options;
using Microsoft.Extensions.DependencyInjection;

var services = new ServiceCollection();
services.AddSingleton(new GatewaySettings(TimeoutSeconds: 3, MaxRetries: 2));
services.AddEricksonLopezResilience();
services.AddResiliencePolicy("dynamic-gateway-policy", (builder, sp) =>
{
    var settings = sp.GetRequiredService<GatewaySettings>();
    builder
        .AddTimeout(TimeSpan.FromSeconds(settings.TimeoutSeconds))
        .AddRetry(opt =>
        {
            opt.MaxRetryAttempts = settings.MaxRetries;
            opt.Delay = TimeSpan.FromMilliseconds(50);
            opt.BackoffType = BackoffType.Linear;
        });
});

await using var sp = services.BuildServiceProvider();
var executor = sp.GetRequiredService<IResilienceExecutor>();
var outcome = await executor.ExecuteAsync("dynamic-gateway-policy", ct => ValueTask.FromResult("Configured via DI"));

public sealed record GatewaySettings(int TimeoutSeconds, int MaxRetries);
```

### Explanation
`NamedPolicyRegistration` and `NamedTypedPolicyRegistration<TResult>` store `(builder, IServiceProvider)` delegates and invoke them when `ResiliencePipelineRegistry` compiles pipelines from the root `IServiceProvider`.

### Best Practices
- Resolve singleton configuration objects (`IOptions<T>`) rather than scoped services inside policy configuration delegates.

### Common Pitfalls
- Resolving scoped EF Core `DbContext` instances during singleton pipeline registration, which throws scope validation errors.

---

## Recipe 18: Privacy-Compliant Tracing with ExceptionSanitizer

### Problem
Exceptions recorded onto distributed tracing spans may contain bearer tokens, passwords, or API keys in messages or stack traces.

### Solution
Rely on `ResilienceActivitySource.DefaultSanitize` (active by default) or configure a custom `ResilienceActivitySource.ExceptionSanitizer` delegate for domain-specific secret patterns.

### Complete Code
```csharp
using System;
using System.Threading.Tasks;
using EricksonLopez.Resilience.OpenTelemetry;

var previous = ResilienceActivitySource.ExceptionSanitizer;
try
{
    ResilienceActivitySource.ExceptionSanitizer = ex =>
    {
        var message = ex.Message.Replace("ApiKey=SECRET-KEY", "ApiKey=[REDACTED]", StringComparison.OrdinalIgnoreCase);
        return (message, ex.StackTrace);
    };

    using var activity = ResilienceActivitySource.StartExecutionActivity("secure-policy", "PaymentDispatch");
    ResilienceActivitySource.RecordException(activity, new InvalidOperationException("Failed with ApiKey=SECRET-KEY"));
}
finally
{
    ResilienceActivitySource.ExceptionSanitizer = previous;
}
```

### Explanation
`ResilienceActivitySource.RecordException` runs `ExceptionSanitizer` inside a fault-isolated `try/catch` and also applies `SanitizeString` (`UriUserInfoPattern`, `AuthHeaderPattern`, `KeyValueCredentialPattern`, `QueryCredentialPattern`) to custom sanitizer outputs so credentials cannot leak onto spans.

### Best Practices
- Restore `ResilienceActivitySource.ExceptionSanitizer` in test cleanup blocks and keep `EnrichWithPayload = false` in production unless payloads are sanitized.

### Common Pitfalls
- Assigning a sanitizer that throws exceptions or echoes unredacted query strings.

---

## Recipe 19: Speculative Hedging across Alternate Replicas with HedgedActionGenerator

### Problem
Retrying or hedging against the same overloaded replica cannot bypass node-specific GC pauses or host-level degradation.

### Solution
Configure `HedgingStrategyOptions<TResult>.HedgedActionGenerator` to route speculative attempts to secondary availability zones or alternate read replicas.

### Complete Code
```csharp
using System;
using System.Threading.Tasks;
using EricksonLopez.Resilience;
using EricksonLopez.Resilience.Builder;
using EricksonLopez.Resilience.Polly.Registration;

PollyResilienceRegistration.RegisterTypedPipeline<string>();

await using var pipeline = new ResiliencePipelineBuilder<string>("active-active-hedging")
    .AddHedging(opt =>
    {
        opt.MaxHedgedAttempts = 1;
        opt.Delay = TimeSpan.FromMilliseconds(50);
        opt.HedgedActionGenerator = ctx =>
        {
            return async () =>
            {
                await Task.Delay(10, ctx.ResilienceContext.CancellationToken);
                return $"Secondary replica response (attempt {ctx.AttemptNumber})";
            };
        };
    })
    .Build();

var result = await pipeline.ExecuteAsync(
    async ctx =>
    {
        await Task.Delay(150, ctx.CancellationToken);
        return "Primary replica response";
    },
    ResilienceContext.Create("active-active-hedging"));
```

### Explanation
`PollyPipelineBuilderTranslator.AddHedgingParallel` creates an isolated per-branch `ResilienceContext` via `WithCancellationToken` and `WithAttemptNumber(args.AttemptNumber + 1)`, sets `ResilienceExecutionContextScope`, and invokes `HedgedActionGenerator` when the primary execution exceeds `Delay`.

### Best Practices
- Target independent availability zones or read replicas from `HedgedActionGenerator` for idempotent read queries.

### Common Pitfalls
- Using `HedgedActionGenerator` for non-idempotent financial writes, risking duplicate side effects when both primary and secondary branches execute concurrently.
