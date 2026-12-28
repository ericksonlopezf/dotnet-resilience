# API Reference: EricksonLopez.Resilience

This document provides Microsoft Learn-style reference documentation for the public surface area of `EricksonLopez.Resilience` targeting pure `.NET 10 LTS` (`net10.0`).

---

## `EricksonLopez.Resilience.IResilienceExecutor`

### 1. Signature
```csharp
public interface IResilienceExecutor
{
    ValueTask<TResult> ExecuteAsync<TResult>(
        string policyName,
        Func<ResilienceContext, ValueTask<TResult>> operation,
        ResilienceContext context,
        CancellationToken cancellationToken = default);

    ValueTask<TResult> ExecuteAsync<TResult>(
        string policyName,
        Func<CancellationToken, ValueTask<TResult>> operation,
        CancellationToken cancellationToken = default);

    ValueTask ExecuteAsync(
        string policyName,
        Func<ResilienceContext, ValueTask> operation,
        ResilienceContext context,
        CancellationToken cancellationToken = default);

    ValueTask ExecuteAsync(
        string policyName,
        Func<CancellationToken, ValueTask> operation,
        CancellationToken cancellationToken = default);
}
```

### 2. Parameters
| Parameter | Type | Description | Invariants / Constraints | Default |
|---|---|---|---|---|
| `policyName` | `string` | Logical name of a registered policy in `IResiliencePipelineRegistry`. | Non-null, non-whitespace; matched case-insensitively. | None (Required) |
| `operation` | `Func<ResilienceContext, ValueTask<TResult>>` / `Func<CancellationToken, ValueTask<TResult>>` / void equivalents | Asynchronous delegate executed inside the resolved resilience pipeline. | Non-null. | None (Required) |
| `context` | `ResilienceContext` | Execution context carrying `PolicyName`, `OperationName`, `TenantId`, `CorrelationId`, `AttemptNumber`, and `Properties`. | Non-null on explicit-context overloads; auto-created with `policyName` on `CancellationToken`-only overloads. | None (Required) / Auto-created |
| `cancellationToken` | `CancellationToken` | Cooperative cancellation token linked with `context.CancellationToken`. | Propagated to `ResilienceContext` and downstream timeouts. | `default` |

### 3. Returns
`ValueTask<TResult>` or `ValueTask` completing with the operation outcome (including `Result<T>` domain outcomes) without synchronous thread blocking.

### 4. Exceptions & Failure Contracts
- Guard exceptions: `ArgumentNullException` (`operation`, `context`), `ArgumentException` (`policyName` null/whitespace).
- Operational resilience exceptions: `ResiliencePolicyNotFoundException`, `CircuitBrokenException`, `RateLimitRejectedException`, `ResilienceTimeoutException`.
- Expected domain/business failures returned via `EricksonLopez.Result.Result<T>` do not throw; they flow transparently as return values.

### 5. Remarks
`IResilienceExecutor` is the primary L0 abstraction injected into application services and handlers so domain code never references Polly v8 directly. The concrete L4 `PollyResilienceExecutor` resolves typed (`IResiliencePipeline<TResult>`) or untyped (`IResiliencePipeline`) pipelines, starts `ResilienceActivitySource` spans, emits `ResilienceMeter` telemetry, and logs via `LoggerMessage` delegates.

### 6. Basic Example
```csharp
using System.Threading;
using System.Threading.Tasks;
using EricksonLopez.Resilience;

public static class QuickOrderClient
{
    public static ValueTask<string> FetchStatusAsync(IResilienceExecutor executor, CancellationToken ct) =>
        executor.ExecuteAsync("orders-policy", token => ValueTask.FromResult("Confirmed"), ct);
}
```

### 7. Advanced Example
```csharp
using System.Threading;
using System.Threading.Tasks;
using EricksonLopez.Resilience;
using EricksonLopez.Result;

public static class TenantOrderClient
{
    public static ValueTask<Result<string>> SubmitAsync(
        IResilienceExecutor executor,
        string tenantId,
        string correlationId,
        CancellationToken ct)
    {
        var context = new ResilienceContext("orders-policy", "SubmitOrder", correlationId, tenantId, ct)
            .SetProperty("Channel", "API");

        return executor.ExecuteAsync(
            "orders-policy",
            ctx => ValueTask.FromResult(Result<string>.Success($"{ctx.TenantId}:{ctx.AttemptNumber}")),
            context,
            ct);
    }
}
```

### 8. Best Practices
- Inject `IResilienceExecutor` rather than `Polly.ResiliencePipeline` into application services to preserve Clean Architecture boundaries.

### 9. Performance Profile
`24 B–264 B` steady-state heap allocation depending on configured strategy (`0 B` on raw Polly `ResiliencePipeline.Empty` / `PassthroughResiliencePipeline`, `24 B` on `Retry` / `CircuitBreaker`, `40 B` on `RateLimiter`, `264 B` on `Timeout` due to linked `CancellationTokenSource` isolation; tracked in `benchmarks/results/baseline.json`); lock-free `ConcurrentDictionary` registry lookup and `0 B` telemetry overhead when no listeners are active.

### 10. Common Errors
- Passing a `policyName` that was not registered at startup throws `ResiliencePolicyNotFoundException`.

### 11. When to Use
Any application service, domain coordinator, or HTTP/Mediator boundary invoking named policies registered in DI.

### 12. When NOT to Use
Do not inject `IResilienceExecutor` inside pure unit tests where `PassthroughResiliencePipeline.Instance` or a lightweight mock suffices, or inside pure L0 domain entities.

---

## `EricksonLopez.Resilience.IResiliencePipeline` and `IResiliencePipeline<TResult>`

### 1. Signature
```csharp
public interface IResiliencePipeline : IDisposable, IAsyncDisposable
{
    ValueTask<TResult> ExecuteAsync<TResult>(Func<ResilienceContext, ValueTask<TResult>> operation, ResilienceContext context, CancellationToken cancellationToken = default);
    ValueTask<TResult> ExecuteAsync<TResult>(Func<CancellationToken, ValueTask<TResult>> operation, CancellationToken cancellationToken = default);
    ValueTask ExecuteAsync(Func<ResilienceContext, ValueTask> operation, ResilienceContext context, CancellationToken cancellationToken = default);
    ValueTask ExecuteAsync(Func<CancellationToken, ValueTask> operation, CancellationToken cancellationToken = default);
}

public interface IResiliencePipeline<TResult> : IDisposable, IAsyncDisposable
{
    ValueTask<TResult> ExecuteAsync(Func<ResilienceContext, ValueTask<TResult>> operation, ResilienceContext context, CancellationToken cancellationToken = default);
    ValueTask<TResult> ExecuteAsync(Func<CancellationToken, ValueTask<TResult>> operation, CancellationToken cancellationToken = default);
}
```

### 2. Parameters
| Parameter | Type | Description | Invariants / Constraints | Default |
|---|---|---|---|---|
| `operation` | `Func<ResilienceContext, ValueTask<TResult>>` / `Func<CancellationToken, ValueTask<TResult>>` / void equivalents | Asynchronous delegate executed under the compiled strategies. | Non-null. | None (Required) |
| `context` | `ResilienceContext` | Context containing policy/operation metadata and cancellation token. | Non-null on explicit-context overloads. | None (Required) / Auto-created |
| `cancellationToken` | `CancellationToken` | Cooperative cancellation token linked with `context.CancellationToken`. | Observed before dispatch and during timeout enforcement. | `default` |

### 3. Returns
`ValueTask<TResult>` or `ValueTask`. Disposal releases tracked `RateLimiter` instances deterministically via `Dispose()` or `DisposeAsync()`.

### 4. Exceptions & Failure Contracts
- Guard exceptions: `ArgumentNullException` on null `operation` or `context`.
- Operational exceptions: `CircuitBrokenException`, `RateLimitRejectedException`, `ResilienceTimeoutException` (translated from Polly exceptions by `PollyResiliencePipeline`).

### 5. Remarks
`IResiliencePipeline<TResult>` unlocks strongly-typed `FallbackStrategyOptions<TResult>` and parallel speculative `HedgingStrategyOptions<TResult>`. Both interfaces inherit `IDisposable` and `IAsyncDisposable` with default no-op implementations for stateless pipelines.

### 6. Basic Example
```csharp
using System.Threading;
using System.Threading.Tasks;
using EricksonLopez.Resilience;
using EricksonLopez.Resilience.Pipelines;

public static class PassthroughDemo
{
    public static ValueTask<int> RunAsync(CancellationToken ct)
    {
        IResiliencePipeline pipeline = PassthroughResiliencePipeline.Instance;
        return pipeline.ExecuteAsync(_ => ValueTask.FromResult(42), ct);
    }
}
```

### 7. Advanced Example
```csharp
using System;
using System.Threading;
using System.Threading.Tasks;
using EricksonLopez.Resilience;
using EricksonLopez.Resilience.Builder;
using EricksonLopez.Resilience.Polly.Registration;

public static class TypedFallbackPipelineDemo
{
    public static async ValueTask<string> QueryWithFallbackAsync(CancellationToken ct)
    {
        PollyResilienceRegistration.RegisterTypedPipeline<string>();
        await using IResiliencePipeline<string> pipeline = new ResiliencePipelineBuilder<string>("catalog")
            .AddFallback(opt => opt.FallbackAction = _ => ValueTask.FromResult("cached-catalog"))
            .Build();

        return await pipeline.ExecuteAsync(_ => throw new TimeoutException(), ct);
    }
}
```

### 8. Best Practices
- Always dispose standalone manually built pipelines (`await using var pipeline = builder.Build();`) when `RateLimiterStrategyOptions` is configured.

### 9. Performance Profile
`PollyResiliencePipeline` uses `ResilienceContextPool.Shared` and a `readonly struct ExecutionState` to avoid closure allocations on the fast synchronous completion path.

### 10. Common Errors
- Calling `ResiliencePipelineBuilder<TResult>.Build()` without `PollyResilienceRegistration.RegisterTypedPipeline<TResult>()` or `PollyResilienceRegistration.Initialize()` throws `InvalidOperationException`.

### 11. When to Use
Direct pipeline execution, typed Fallback/Hedging pipelines, and unit tests using `PassthroughResiliencePipeline.Instance` or `PassthroughResiliencePipeline.For<TResult>()`.

### 12. When NOT to Use
Prefer `IResilienceExecutor` in application services when executing named policies by convention with centralized telemetry and logging.

---

## `EricksonLopez.Resilience.ResilienceContext` and `ResilienceExecutionContextScope`

### 1. Signature
```csharp
public sealed class ResilienceContext
{
    public ResilienceContext(string policyName, string? operationName = null, string? correlationId = null, string? tenantId = null, CancellationToken cancellationToken = default);
    public ResilienceContext(string policyName, string? operationName, string? correlationId, string? tenantId, int attemptNumber, CancellationToken cancellationToken = default);
    public static ResilienceContext Create(string policyName, CancellationToken cancellationToken = default);
    public static ResilienceContext Create(string policyName, int attemptNumber, CancellationToken cancellationToken = default);
    public string PolicyName { get; }
    public string OperationName { get; }
    public string? CorrelationId { get; }
    public string? TenantId { get; }
    public CancellationToken CancellationToken { get; }
    public int AttemptNumber { get; init; }
    public IReadOnlyDictionary<string, object?> Properties { get; }
    public ResilienceContext WithOperationName(string operationName);
    public ResilienceContext WithCorrelationId(string correlationId);
    public ResilienceContext WithTenantId(string tenantId);
    public ResilienceContext WithAttemptNumber(int attemptNumber);
    public ResilienceContext WithCancellationToken(CancellationToken cancellationToken);
    public ResilienceContext SetProperty(string key, object? value);
    public bool TryGetProperty<T>(string key, out T? value);
    public void CopyPropertiesTo(ResilienceContext destination);
}

public static class ResilienceExecutionContextScope
{
    public static CancellationToken CurrentToken { get; }
    public static bool HasCurrentToken { get; }
    public static TokenScope SetCurrentToken(CancellationToken token);
    public static CancellationToken GetCurrentOrDefault(CancellationToken fallback = default);
    public readonly struct TokenScope : IDisposable, IEquatable<TokenScope>
    {
        public void Dispose();
        public bool Equals(TokenScope other);
        public override bool Equals(object? obj);
        public override int GetHashCode();
        public static bool operator ==(TokenScope left, TokenScope right);
        public static bool operator !=(TokenScope left, TokenScope right);
    }
}
```

### 2. Parameters
| Parameter | Type | Description | Invariants / Constraints | Default |
|---|---|---|---|---|
| `policyName` | `string` | Logical policy identifier for the execution context. | Non-null, non-whitespace (`ArgumentException`). | None (Required) |
| `operationName` | `string?` | Optional operation name identifying the logical call site. | When `null` or whitespace, falls back to `policyName` in constructors. | `null` |
| `correlationId` | `string?` | Optional distributed correlation or idempotency identifier. | Propagated to `ResilienceActivitySource` spans if present. | `null` |
| `tenantId` | `string?` | Optional tenant identifier for multi-tenant isolation and metrics. | Emitted on metrics only when `ResilienceMeter.IncludeTenantIdTag == true`. | `null` |
| `attemptNumber` | `int` | 1-based execution attempt index. | Must be `>= 0` (`ArgumentOutOfRangeException`). | `1` |
| `cancellationToken` | `CancellationToken` | Cooperative cancellation token carried by the context. | Linked with executor/timeout cancellation tokens. | `default` |
| `key` / `value` | `string` / `object?` | Case-insensitive custom property entry in `Properties`. | `key` must be non-null and non-whitespace (`ArgumentException`); `value` may be `null`. | None (Required) |
| `token` / `fallback` | `CancellationToken` | Ambient or fallback cancellation token for `ResilienceExecutionContextScope`. | Restored cleanly on `TokenScope.Dispose()`. | `default` |

### 3. Returns
`With*` methods return a copy-on-write `ResilienceContext` (or `this` if unchanged). `SetCurrentToken` returns a stack-allocated `TokenScope`.

### 4. Exceptions & Failure Contracts
`ArgumentException` for blank `policyName` or property `key`; `ArgumentOutOfRangeException` if `attemptNumber < 0`; `ArgumentNullException` for null `destination` in `CopyPropertiesTo`.

### 5. Remarks
`AttemptNumber` is immutable (`get; init;`) to guarantee parallel hedging branches never race on shared state. `ResilienceExecutionContextScope` bridges `AsyncLocal<CancellationToken>` cleanly across interface boundaries that omit a `CancellationToken` parameter.

### 6. Basic Example
```csharp
using System.Threading;
using EricksonLopez.Resilience;

public static class ContextFactoryDemo
{
    public static ResilienceContext Create(CancellationToken ct) =>
        ResilienceContext.Create("payment-policy", ct)
            .WithTenantId("TENANT-01")
            .WithCorrelationId("CORR-100");
}
```

### 7. Advanced Example
```csharp
using System.Threading;
using EricksonLopez.Resilience;

public static class ScopeBridgeDemo
{
    public static CancellationToken InspectAmbientToken(CancellationToken outerToken)
    {
        using var scope = ResilienceExecutionContextScope.SetCurrentToken(outerToken);
        return ResilienceExecutionContextScope.HasCurrentToken
            ? ResilienceExecutionContextScope.CurrentToken
            : ResilienceExecutionContextScope.GetCurrentOrDefault(CancellationToken.None);
    }
}
```

### 8. Best Practices
- Use `ResilienceContext.Create(policyName)` for zero-property operations so the internal `ConcurrentDictionary` stays unallocated.

### 9. Performance Profile
`Properties` is lazily allocated (`ConcurrentDictionary`) on first `SetProperty`; `TokenScope` is a stack-allocated `readonly struct` (`0 B` heap allocation).

### 10. Common Errors
- Sharing a single `ResilienceContext` across unrelated concurrent requests and calling `SetProperty` with colliding keys.

### 11. When to Use
Propagating tenant IDs, correlation IDs, attempt numbers, and ambient timeout tokens through multi-layer pipelines.

### 12. When NOT to Use
Do not store large mutable domain aggregates or `DbContext` instances inside `ResilienceContext.Properties`.

---

## `EricksonLopez.Resilience.Builder.ResiliencePipelineBuilder` and `ResiliencePipelineBuilder<TResult>`

### 1. Signature
```csharp
public sealed class ResiliencePipelineBuilder : IResiliencePipelineBuilder
{
    public ResiliencePipelineBuilder(string name);
    public string Name { get; }
    public IReadOnlyList<ResilienceStrategyOptions> Strategies { get; }
    public static void SetPipelineFactory(Func<IResiliencePipelineBuilder, IResiliencePipeline> factory);
    public static void SetTypedPipelineFactory<TResult>(Func<ResiliencePipelineBuilder<TResult>, IResiliencePipeline<TResult>> factory);
    public static void SetTypedPipelineCompiler(ITypedPipelineCompiler compiler);
    public IResiliencePipelineBuilder AddRetry(RetryStrategyOptions options);
    public IResiliencePipelineBuilder AddRetry(Action<RetryStrategyOptions> configure);
    public IResiliencePipelineBuilder AddCircuitBreaker(CircuitBreakerStrategyOptions options);
    public IResiliencePipelineBuilder AddCircuitBreaker(Action<CircuitBreakerStrategyOptions> configure);
    public IResiliencePipelineBuilder AddTimeout(TimeoutStrategyOptions options);
    public IResiliencePipelineBuilder AddTimeout(Action<TimeoutStrategyOptions> configure);
    public IResiliencePipelineBuilder AddRateLimiter(RateLimiterStrategyOptions options);
    public IResiliencePipelineBuilder AddRateLimiter(Action<RateLimiterStrategyOptions> configure);
    public IResiliencePipelineBuilder AddHedging(HedgingStrategyOptions options);
    public IResiliencePipelineBuilder AddHedging(Action<HedgingStrategyOptions> configure);
    public IResiliencePipeline Build();
}
```

### 2. Parameters
| Parameter | Type | Description | Invariants / Constraints | Default |
|---|---|---|---|---|
| `name` | `string` | Unique logical name assigned to the built pipeline. | Non-null, non-whitespace (`ArgumentException`). | None (Required) |
| `options` / `configure` | Strategy `*Options` or `Action<*Options>` | Strategy configuration instance or configuration delegate. | Non-null; validated eagerly by `ResilienceStrategyValidator` on `Add*`. | None (Required) |
| `factory` / `compiler` | `Func<..., IResiliencePipeline>` / `ITypedPipelineCompiler` | Engine factory or typed pipeline compiler registered at startup. | Non-null (`ArgumentNullException`). | None (Required) |

### 3. Returns
Fluent builder instance (`IResiliencePipelineBuilder` or `ResiliencePipelineBuilder<TResult>`), and `Build()` returns the compiled pipeline.

### 4. Exceptions & Failure Contracts
- `ResilienceConfigurationException` when any option violates invariants (e.g., `MaxRetryAttempts < 0`, `FailureRatio <= 0` or `> 1`, `BreakDuration < 10ms`, `Timeout <= 0`, `PermitLimit <= 0`, `FallbackAction == null`).
- `InvalidOperationException` on `Build()` if Polly engine factories have not been initialized.

### 5. Remarks
`ResiliencePipelineBuilder<TResult>` provides identical fluent `AddRetry`, `AddCircuitBreaker`, `AddTimeout`, `AddRateLimiter` methods plus strongly-typed `AddFallback` (`FallbackStrategyOptions<TResult>`) and parallel `AddHedging` (`HedgingStrategyOptions<TResult>`). `ResiliencePipelineBuilderExtensions` adds `AddResultRetry`, `AddStandardResilience`, `AddDatabaseResilience`, `AddTimeout(TimeSpan)`, `AddBulkhead`, and `AddConcurrencyLimiter` on both untyped and typed builders.

### 6. Basic Example
```csharp
using System;
using EricksonLopez.Resilience.Builder;
using EricksonLopez.Resilience.Extensions;
using EricksonLopez.Resilience.Polly.Registration;

public static class BasicBuilderDemo
{
    public static void BuildPipeline()
    {
        PollyResilienceRegistration.Initialize();
        using var pipeline = new ResiliencePipelineBuilder("orders")
            .AddStandardResilience()
            .Build();
    }
}
```

### 7. Advanced Example
```csharp
using System;
using System.Threading.Tasks;
using EricksonLopez.Resilience.Builder;
using EricksonLopez.Resilience.Options;
using EricksonLopez.Resilience.Polly.Registration;

public static class OrderedTypedBuilderDemo
{
    public static void BuildTypedPipeline()
    {
        PollyResilienceRegistration.RegisterTypedPipeline<string>();
        using var pipeline = new ResiliencePipelineBuilder<string>("search")
            .AddFallback(new FallbackStrategyOptions<string> { Order = 0, FallbackAction = _ => ValueTask.FromResult("fallback") })
            .AddTimeout(new TimeoutStrategyOptions { Order = 1, Timeout = TimeSpan.FromSeconds(2) })
            .AddHedging(new HedgingStrategyOptions<string> { Order = 2, MaxHedgedAttempts = 1, Delay = TimeSpan.FromMilliseconds(50) })
            .Build();
    }
}
```

### 8. Best Practices
- Use `Order` explicitly when assembling strategies dynamically, or chain outer-to-inner: Fallback -> RateLimiter -> Total Timeout -> Retry -> CircuitBreaker -> Hedging.

### 9. Performance Profile
Builder validation and compilation occur once at startup; compiled `PollyResiliencePipeline` instances are cached in `ResiliencePipelineRegistry`.

### 10. Common Errors
- Omitting `FallbackAction` on `FallbackStrategyOptions<TResult>` throws `ResilienceConfigurationException`.

### 11. When to Use
Configuring named or typed resilience pipelines inside `AddEricksonLopezResilience`, `ResiliencePolicy.Configure`, or standalone AOT setups.

### 12. When NOT to Use
Do not rebuild pipelines on every HTTP request; compile once and resolve via `IResiliencePipelineRegistry` or `IResilienceExecutor`.

---

## `EricksonLopez.Resilience.Classification.ResultRetryClassifier` and Database Classifiers

### 1. Signature
```csharp
public interface IDatabaseTransientClassifier
{
    bool IsTransient(Exception exception);
}

public sealed class DbExceptionTransientClassifier : IDatabaseTransientClassifier
{
    public static DbExceptionTransientClassifier Instance { get; }
    public bool IsTransient(Exception exception);
}

public sealed class DelegateDatabaseTransientClassifier : IDatabaseTransientClassifier
{
    public DelegateDatabaseTransientClassifier(Func<Exception, bool> predicate);
    public bool IsTransient(Exception exception);
}

public sealed class ResultRetryClassifier : IResultRetryClassifier, IErrorClassifier
{
    public ResultRetryClassifier();
    public static ResultRetryClassifier Instance { get; }
    public static void RegisterDatabaseClassifier(IDatabaseTransientClassifier classifier);
    public static void RegisterDatabaseClassifier(Func<Exception, bool> predicate);
    public static void ClearDatabaseClassifiers();
    public RetryabilityDecision ClassifyResult<T>(T result);
    public RetryabilityDecision ClassifyError(object? errorInstance);
    public RetryabilityDecision ClassifyException(Exception exception);
}
```

### 2. Parameters
| Parameter | Type | Description | Invariants / Constraints | Default |
|---|---|---|---|---|
| `result` | `T` | Operation outcome instance evaluated by `ClassifyResult<T>`. | Checked against `IResultOutcome` (`IsSuccess`, `Errors`). | None (Required) |
| `errorInstance` | `object?` | Domain error (`EricksonLopez.Result.Error`) or custom error payload. | `null` yields `RetryabilityDecision.DoNotRetry`. | None (Required) |
| `exception` | `Exception` | Runtime exception evaluated by `ClassifyException` or `IsTransient`. | Non-null (`ArgumentNullException`); inner/aggregate traversal bounded to depth `16`. | None (Required) |
| `classifier` / `predicate` | `IDatabaseTransientClassifier` / `Func<Exception, bool>` | AOT-safe database transient fault detector passed to `RegisterDatabaseClassifier`. | Non-null (`ArgumentNullException`). | None (Required) |

### 3. Returns
`RetryabilityDecision` (`Undetermined`, `Retry`, or `DoNotRetry`), or `bool` from `IDatabaseTransientClassifier.IsTransient` and `TransientExceptionClassifier.IsTransient`.

### 4. Exceptions & Failure Contracts
`ArgumentNullException` on null `classifier` or `predicate` passed to `RegisterDatabaseClassifier`. Never throws during classification.

### 5. Remarks
`DbExceptionTransientClassifier` inspects `DbException.IsTransient`, `DbException.SqlState` (`40P01`, `40001`, `08000`, `08003`, `08006`, `53300`, `53400`, `57P01`, `57P03`), and `DbException.ErrorCode` (`1205`, `1213`, `3960`, `10053`, `10054`, `10060`, `40613`, `40197`, `40501`, `49918`, `49919`, `49920`) with zero reflection.

### 6. Basic Example
```csharp
using System;
using EricksonLopez.Resilience.Classification;
using EricksonLopez.Result;

public static class ClassifierBasicDemo
{
    public static RetryabilityDecision Evaluate() =>
        ResultRetryClassifier.Instance.ClassifyError(Error.Unavailable("Db.Busy", "Temporary overload"));
}
```

### 7. Advanced Example
```csharp
using System;
using EricksonLopez.Resilience.Classification;

public static class CustomDbClassifierDemo
{
    public static void RegisterCustom()
    {
        ResultRetryClassifier.RegisterDatabaseClassifier(ex => ex.Message.Contains("40P01", StringComparison.Ordinal));
        _ = ResultRetryClassifier.Instance.ClassifyException(new InvalidOperationException("SQLSTATE 40P01"));
        ResultRetryClassifier.ClearDatabaseClassifiers();
    }
}
```

### 8. Best Practices
- Prefer `IDatabaseTransientClassifier` implementations over reflection so Native AOT trimming preserves all fault rules.

### 9. Performance Profile
Zero reflection and zero heap allocations during `ClassifyResult`, `ClassifyError`, and `ClassifyException`; copy-on-write array snapshot for registered database classifiers.

### 10. Common Errors
- Assuming `OperationCanceledException` is always `DoNotRetry`: `ResultRetryClassifier` returns `Retry` when `OperationCanceledException.InnerException` is a `TimeoutException` (such as `HttpClient.Timeout`).

### 11. When to Use
Any retry or circuit-breaker strategy evaluating `Result<T>`, `Error`, or database/network exceptions.

### 12. When NOT to Use
Do not register stateful per-request delegates via `RegisterDatabaseClassifier` because registered classifiers are process-wide singletons.

---

## `EricksonLopez.Resilience.Registry.ResiliencePipelineRegistry` and `ResiliencePolicyRegistry`

### 1. Signature
```csharp
public sealed class ResiliencePipelineRegistry : IResiliencePipelineRegistry, IDisposable, IAsyncDisposable
{
    public ResiliencePipelineRegistry();
    public ResiliencePipelineRegistry Register(string policyName, IResiliencePipeline pipeline);
    public ResiliencePipelineRegistry Register<TResult>(string policyName, IResiliencePipeline<TResult> pipeline);
    public IResiliencePipeline GetPipeline(string policyName);
    public IResiliencePipeline<TResult> GetPipeline<TResult>(string policyName);
    public bool TryGetPipeline(string policyName, [NotNullWhen(true)] out IResiliencePipeline? pipeline);
    public bool TryGetPipeline<TResult>(string policyName, [NotNullWhen(true)] out IResiliencePipeline<TResult>? pipeline);
    public void Dispose();
    public ValueTask DisposeAsync();
}

public sealed class ResiliencePolicyRegistry
{
    public ResiliencePolicyRegistry();
    public IReadOnlyCollection<IResiliencePolicy> Policies { get; }
    public ResiliencePolicyRegistry Register(IResiliencePolicy policy);
    public bool TryGetPolicy(string policyName, [NotNullWhen(true)] out IResiliencePolicy? policy);
}
```

### 2. Parameters
| Parameter | Type | Description | Invariants / Constraints | Default |
|---|---|---|---|---|
| `policyName` | `string` | Logical policy key used for storage and lookup. | Non-null, non-whitespace; compared with `StringComparer.OrdinalIgnoreCase`. | None (Required) |
| `pipeline` | `IResiliencePipeline` / `IResiliencePipeline<TResult>` | Compiled pipeline instance registered and owned by the registry. | Non-null; replacing an existing key deterministically disposes the previous pipeline. | None (Required) |
| `policy` | `IResiliencePolicy` | Declarative policy instance registered in `ResiliencePolicyRegistry`. | Non-null (`ArgumentNullException`) with non-whitespace `Name`. | None (Required) |

### 3. Returns
`Register` returns `this` for fluent chaining; `GetPipeline` returns the resolved pipeline; `TryGetPipeline` / `TryGetPolicy` returns `bool`.

### 4. Exceptions & Failure Contracts
`ResiliencePolicyNotFoundException` from `GetPipeline` on missing keys; `ObjectDisposedException` when accessing or registering on a disposed `ResiliencePipelineRegistry`.

### 5. Remarks
Replacing an existing pipeline key disposes the previous instance deterministically. `Dispose()` / `DisposeAsync()` aggregates exceptions if multiple stored pipelines fail disposal.

### 6. Basic Example
```csharp
using EricksonLopez.Resilience.Pipelines;
using EricksonLopez.Resilience.Registry;

public static class BasicRegistryDemo
{
    public static void Lookup()
    {
        using var registry = new ResiliencePipelineRegistry();
        registry.Register("unit-test", PassthroughResiliencePipeline.Instance);
        _ = registry.GetPipeline("unit-test");
    }
}
```

### 7. Advanced Example
```csharp
using System.Threading.Tasks;
using EricksonLopez.Resilience.Pipelines;
using EricksonLopez.Resilience.Registry;

public static class TypedRegistryDemo
{
    public static async ValueTask RunAsync()
    {
        await using var registry = new ResiliencePipelineRegistry();
        registry.Register<string>("typed", PassthroughResiliencePipeline.For<string>());
        if (registry.TryGetPipeline<string>("typed", out var pipeline))
        {
            _ = await pipeline.ExecuteAsync(_ => ValueTask.FromResult("ok"));
        }
    }
}
```

### 8. Best Practices
- Let the DI container manage `ResiliencePipelineRegistry` as a singleton so host shutdown calls `DisposeAsync()`.

### 9. Performance Profile
Reads use lock-free `ConcurrentDictionary` lookups (`OrdinalIgnoreCase`); registrations serialize via `System.Threading.Lock`.

### 10. Common Errors
- Registering an untyped pipeline under `"orders"` and calling `GetPipeline<OrderDto>("orders")`: typed and untyped dictionaries are keyed separately by `(Name, typeof(TResult))`.

### 11. When to Use
Storing compiled pipelines at composition root or inspecting registered `IResiliencePolicy` definitions.

### 12. When NOT to Use
Do not register transient per-request policies dynamically inside an unbounded `ResiliencePipelineRegistry`, as each entry remains rooted until replaced or disposed.

---

## `EricksonLopez.Resilience.DependencyInjection` (`ResilienceServiceCollectionExtensions` & `ResilienceConfigurationExtensions`)

### 1. Signature
```csharp
public static class ResilienceServiceCollectionExtensions
{
    public static IServiceCollection AddEricksonLopezResilience(this IServiceCollection services, Action<ResilienceOptions>? configure = null);
    public static IServiceCollection AddResiliencePolicy<TPolicy>(this IServiceCollection services) where TPolicy : class, IResiliencePolicy;
    public static IServiceCollection AddResiliencePolicy(this IServiceCollection services, string policyName, Action<IResiliencePipelineBuilder> configure);
    public static IServiceCollection AddResiliencePolicy(this IServiceCollection services, string policyName, Action<IResiliencePipelineBuilder, IServiceProvider> configure);
    public static IServiceCollection AddResiliencePipeline<TResult>(this IServiceCollection services, string policyName, Action<ResiliencePipelineBuilder<TResult>> configure);
    public static IServiceCollection AddResiliencePipeline<TResult>(this IServiceCollection services, string policyName, Action<ResiliencePipelineBuilder<TResult>, IServiceProvider> configure);
}

public static class ResilienceConfigurationExtensions
{
    public static IServiceCollection AddResiliencePolicyFromConfiguration(this IServiceCollection services, string policyName, IConfigurationSection section);
    public static RetryStrategyOptions BindRetryOptions(this IConfigurationSection section);
    public static CircuitBreakerStrategyOptions BindCircuitBreakerOptions(this IConfigurationSection section);
    public static TimeoutStrategyOptions BindTimeoutOptions(this IConfigurationSection section);
    public static RateLimiterStrategyOptions BindRateLimiterOptions(this IConfigurationSection section);
}
```

### 2. Parameters
| Parameter | Type | Description | Invariants / Constraints | Default |
|---|---|---|---|---|
| `services` | `IServiceCollection` | Dependency injection service collection. | Non-null (`ArgumentNullException`). | None (Required) |
| `policyName` | `string` | Unique logical name for the registered policy or typed pipeline. | Non-null, non-whitespace (`ArgumentException`). | None (Required) |
| `configure` | `Action<ResilienceOptions>?` / `Action<...>` | Builder or options configuration delegate. | Optional (`null` OK) on `AddEricksonLopezResilience`; required (non-null) on `AddResiliencePolicy` / `AddResiliencePipeline`. | `null` (on `AddEricksonLopezResilience`) / Required |
| `section` | `IConfigurationSection` | Configuration section containing `RateLimiter`, `Timeout`, `Retry`, and `CircuitBreaker` sub-sections or option keys. | Non-null (`ArgumentNullException`); parsed reflection-free for Native AOT. | None (Required) |

### 3. Returns
`IServiceCollection` for fluent chaining, or strongly-typed `*StrategyOptions` from `Bind*Options`.

### 4. Exceptions & Failure Contracts
`ArgumentNullException` for null `services`, `configure`, or `section`; `ArgumentException` for blank `policyName`; `ResilienceConfigurationException` when bound values fail validation at pipeline build time.

### 5. Remarks
`AddEricksonLopezResilience` initializes `PollyResilienceRegistration.Initialize()` automatically and registers `ResiliencePipelineRegistry`, `IResiliencePipelineRegistry`, `ResultRetryClassifier`, and `IResilienceExecutor`. `AddResiliencePipeline<TResult>` registers both direct and keyed `IResiliencePipeline<TResult>` singletons. `Bind*Options` methods are 100% reflection-free for Native AOT.

### 6. Basic Example
```csharp
using System;
using EricksonLopez.Resilience.DependencyInjection;
using EricksonLopez.Resilience.Extensions;
using Microsoft.Extensions.DependencyInjection;

public static class DiSetupDemo
{
    public static ServiceProvider Build()
    {
        var services = new ServiceCollection();
        services.AddEricksonLopezResilience(opt =>
            opt.AddPolicy("default", b => b.AddStandardResilience()));
        return services.BuildServiceProvider();
    }
}
```

### 7. Advanced Example
```csharp
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using EricksonLopez.Resilience.DependencyInjection;

public static class ConfigDiDemo
{
    public static void RegisterFromConfig(IServiceCollection services, IConfiguration configuration)
    {
        services.AddEricksonLopezResilience();
        services.AddResiliencePolicyFromConfiguration("payments", configuration.GetSection("Resilience:Payments"));
    }
}
```

### 8. Best Practices
- Use `ResilienceConfigurationExtensions` instead of `Microsoft.Extensions.Configuration.Binder` in Native AOT services.

### 9. Performance Profile
Pipelines are lazily compiled once on first singleton `ResiliencePipelineRegistry` resolution and cached for the application lifetime.

### 10. Common Errors
- Using bare integer strings like `"30"` in `TimeSpan` keys (`Delay`, `Timeout`): `TryParseFormattedTimeSpan` requires `:` (use `"00:00:30"` or `TimeoutSeconds` / `DelayMilliseconds`).

### 11. When to Use
All DI-hosted .NET 10 applications and Worker Services using `EricksonLopez.Resilience`.

### 12. When NOT to Use
Do not resolve scoped services inside `(builder, sp) => ...` delegates, which execute against the root provider.

---

## `EricksonLopez.Resilience.Mediator` (`IResilientRequest`, `ResiliencePipelineBehavior<TRequest, TResponse>`, `MediatorResilienceExtensions`)

### 1. Signature
```csharp
public interface IResilientRequest
{
    string ResiliencePolicy { get; }
}

public sealed class ResiliencePipelineBehavior<TRequest, TResponse> : IPipelineBehavior<TRequest, TResponse>
{
    public ResiliencePipelineBehavior(IResilienceExecutor resilienceExecutor);
    public ValueTask<TResponse> Handle<TNext>(TRequest request, TNext next, CancellationToken cancellationToken) where TNext : struct, INext<TResponse>;
}

public static class MediatorResilienceExtensions
{
    public static IServiceCollection AddResiliencePipelineBehavior(this IServiceCollection services);
}
```

### 2. Parameters
| Parameter | Type | Description | Invariants / Constraints | Default |
|---|---|---|---|---|
| `resilienceExecutor` | `IResilienceExecutor` | Executor resolved from DI to wrap matching `IResilientRequest` dispatches. | Non-null (`ArgumentNullException`). | None (Required) |
| `request` | `TRequest` | Dispatched Mediator request or query. | Intercepted when implementing `IResilientRequest` with non-whitespace `ResiliencePolicy`; otherwise passed directly to `next`. | None (Required) |
| `next` | `TNext` | Next handler continuation in the Mediator pipeline. | Constrained `struct` (`where TNext : struct, INext<TResponse>`) avoiding closure/delegate boxing. | None (Required) |
| `cancellationToken` | `CancellationToken` | Cooperative cancellation token propagated via `ResilienceExecutionContextScope`. | Checked via `ThrowIfCancellationRequested()` on dispatch. | None (Required) |

### 3. Returns
`ValueTask<TResponse>` (or `IServiceCollection` from `AddResiliencePipelineBehavior`).

### 4. Exceptions & Failure Contracts
`ArgumentNullException` if `resilienceExecutor` is null; `OperationCanceledException` if `cancellationToken` is canceled before/during execution; `ResiliencePolicyNotFoundException` if `ResiliencePolicy` is not registered.

### 5. Remarks
Requests that do not implement `IResilientRequest` pass directly through `next.InvokeAsync()` within `ResilienceExecutionContextScope` with zero resilience overhead.

### 6. Basic Example
```csharp
using EricksonLopez.Mediator;
using EricksonLopez.Resilience.Mediator.Contracts;
using EricksonLopez.Resilience.Mediator.Extensions;
using EricksonLopez.Result;
using Microsoft.Extensions.DependencyInjection;

public sealed record GetOrderQuery(string OrderId) : IQuery<Result<string>>, IResilientRequest
{
    public string ResiliencePolicy => "orders-read";
}

public static class MediatorDiDemo
{
    public static void Register(IServiceCollection services) => services.AddResiliencePipelineBehavior();
}
```

### 7. Advanced Example
```csharp
using System.Threading;
using System.Threading.Tasks;
using EricksonLopez.Mediator;
using EricksonLopez.Resilience;
using EricksonLopez.Resilience.Mediator.Behaviors;

public static class DirectBehaviorDemo
{
    public static ValueTask<TResponse> ExecuteAsync<TRequest, TResponse, TNext>(
        IResilienceExecutor executor,
        TRequest request,
        TNext next,
        CancellationToken ct)
        where TNext : struct, INext<TResponse>
    {
        var behavior = new ResiliencePipelineBehavior<TRequest, TResponse>(executor);
        return behavior.Handle(request, next, ct);
    }
}
```

### 8. Best Practices
- Register `AddResiliencePipelineBehavior()` alongside `AddEricksonLopezResilience()` in the application's DI composition root.

### 9. Performance Profile
Struct continuation constraint (`where TNext : struct, INext<TResponse>`) eliminates heap boxing of the continuation state; `ResilienceExecutionContextScope` uses stack-allocated `TokenScope`.

### 10. Common Errors
- Forgetting to propagate `ResilienceExecutionContextScope.GetCurrentOrDefault(ct)` inside downstream repositories when `INext` does not carry per-attempt timeout tokens.

### 11. When to Use
CQRS commands and queries dispatched via `EricksonLopez.Mediator`.

### 12. When NOT to Use
Do not use for non-Mediator endpoints; use `RequireResilience()` / `ResilienceEndpointFilter` for Minimal APIs and `AddResiliencePolicy()` on `IHttpClientBuilder` for HTTP clients.

---

## `EricksonLopez.Resilience.OpenTelemetry` (`ResilienceActivitySource`, `ResilienceMeter`, `OpenTelemetryResilienceExtensions`)

### 1. Signature
```csharp
public static partial class ResilienceActivitySource
{
    public const string SourceName = "EricksonLopez.Resilience";
    public const string SourceVersion = "3.0.0";
    public static bool EnrichWithPayload { get; set; }
    public static Func<Exception, (string Message, string? StackTrace)> ExceptionSanitizer { get; set; }
    public static Activity? StartExecutionActivity(string policyName, string operationName, string? tenantId = null, string? correlationId = null);
    public static (string Message, string? StackTrace) DefaultSanitize(Exception ex);
    public static string? SanitizeString(string? input);
    public static void RecordException(Activity? activity, Exception exception);
    public static void AttachRequestPayload(Activity? activity, string? payload, int maxPayloadLength = 1024);
    public static void AttachResponsePayload(Activity? activity, string? payload, int maxPayloadLength = 1024);
}

public static partial class ResilienceMeter
{
    public const string MeterName = "EricksonLopez.Resilience";
    public const string MeterVersion = "3.0.0";
    public static bool IncludeTenantIdTag { get; set; }
    public static bool IncludeOperationNameTag { get; set; }
    public static int MaxOperationNameLength { get; set; }
    public static string NormalizeOperationName(string? operationName);
    public static void RecordExecution(string policyName, string operationName, double durationMs, bool isSuccess, string? tenantId = null);
    public static void RecordRetry(string policyName, string operationName, int attemptNumber, string? tenantId = null);
    public static void RecordCircuitStateChange(string policyName, CircuitBreakerState state, string? tenantId = null);
    public static void RecordTimeout(string policyName, string operationName, string? tenantId = null);
    public static void RecordRateLimitRejection(string policyName, string operationName, string? tenantId = null);
    public static void RecordCircuitBreakerRejection(string policyName, string operationName, string? tenantId = null);
}
```

### 2. Parameters
| Parameter | Type | Description | Invariants / Constraints | Default |
|---|---|---|---|---|
| `policyName` / `operationName` | `string` | Logical policy and operation identifiers emitted as telemetry tags. | Normalized (`"unspecified"` if blank); `operationName` strips queries, replaces GUIDs/numeric IDs, and truncates to `MaxOperationNameLength`. | `MaxOperationNameLength = 64` |
| `durationMs` | `double` | Elapsed execution latency in milliseconds. | Recorded in `resilience.execution.duration` histogram when listener enabled. | None (Required) |
| `isSuccess` | `bool` | Execution success outcome indicator. | Emitted as `resilience.execution.success` tag. | None (Required) |
| `tenantId` / `correlationId` | `string?` | Optional multi-tenant and correlation identifiers. | `tenantId` emitted on metrics only when `IncludeTenantIdTag == true`. | `null` |
| `activity` / `exception` | `Activity?` / `Exception` | Active OpenTelemetry span and fault exception to record. | Null-safe (`activity == null` is no-op; sanitizer exceptions fall back to `SanitizeString`). | None (Required) |

### 3. Returns
`StartExecutionActivity` returns `Activity?`; `SanitizeString` and `NormalizeOperationName` return sanitized/bounded strings; `WithTelemetry` extension methods return the mutated strategy options for chaining.

### 4. Exceptions & Failure Contracts
Never throws on null `Activity` or sanitizer failures (`RecordException` catches custom sanitizer exceptions and falls back to `SanitizeString`). Regex matching enforces a `250ms` timeout returning `"[REDACTED_TIMEOUT]"`.

### 5. Remarks
`DefaultSanitize` uses `[GeneratedRegex]` source-generated patterns (Native AOT safe) to mask URI userinfo, `Authorization` headers, key-value secrets, and query-string credentials.

### 6. Basic Example
```csharp
using EricksonLopez.Resilience.OpenTelemetry;
using EricksonLopez.Resilience.OpenTelemetry.Extensions;
using EricksonLopez.Resilience.Options;

public static class TelemetryBasicDemo
{
    public static RetryStrategyOptions Configure() =>
        new RetryStrategyOptions { MaxRetryAttempts = 3 }.WithTelemetry();
}
```

### 7. Advanced Example
```csharp
using EricksonLopez.Resilience.OpenTelemetry;

public static class TelemetrySanitizeDemo
{
    public static string? Scrub(string raw)
    {
        ResilienceMeter.IncludeTenantIdTag = false;
        ResilienceMeter.MaxOperationNameLength = 64;
        return ResilienceActivitySource.SanitizeString(raw);
    }
}
```

### 8. Best Practices
- Keep `IncludeTenantIdTag = false` and `EnrichWithPayload = false` by default in high-cardinality or regulated production environments.

### 9. Performance Profile
`0 B` overhead when no OpenTelemetry `ActivityListener` or `MeterListener` is enabled (`_source.HasListeners()` and `Instrument.Enabled` fast-path guards).

### 10. Common Errors
- Forgetting `.AddMeter(ResilienceMeter.MeterName)` and `.AddSource(ResilienceActivitySource.SourceName)` when configuring `OpenTelemetry`.

### 11. When to Use
All production services exporting OpenTelemetry traces and metrics.

### 12. When NOT to Use
Do not enable `EnrichWithPayload = true` on endpoints carrying unredacted binary or regulated PII payloads.

---

## `EricksonLopez.Resilience.AspNetCore` (`AspNetCoreResilienceExtensions`, `HttpClientResilienceExtensions`, `CircuitBreakerHealthCheckExtensions`, `ResilienceDelegatingHandler`, `ResilienceEndpointFilter`, `ResilienceMiddleware`)

### 1. Signature
```csharp
public static class AspNetCoreResilienceExtensions
{
    public static TBuilder RequireResilience<TBuilder>(this TBuilder builder, string policyName) where TBuilder : IEndpointConventionBuilder;
    public static RouteHandlerBuilder RequireResilience(this RouteHandlerBuilder builder, string policyName);
    public static IApplicationBuilder UseResilience(this IApplicationBuilder app);
}

public static class HttpClientResilienceExtensions
{
    public static IHttpClientBuilder AddResiliencePolicy(this IHttpClientBuilder builder, string policyName);
    public static IHttpClientBuilder AddResiliencePolicy(this IHttpClientBuilder builder, string policyName, Action<ResilienceDelegatingHandlerOptions>? configureOptions);
    public static IHttpClientBuilder AddStandardResilienceHandler(this IHttpClientBuilder builder, string? policyName = null, Action<IResiliencePipelineBuilder>? configure = null);
}

public static class CircuitBreakerHealthCheckExtensions
{
    public static IHealthChecksBuilder AddCircuitBreakerCheck(this IHealthChecksBuilder builder, string name, string policyName, Func<CircuitBreakerState> stateAccessor, HealthStatus? failureStatus = null, IEnumerable<string>? tags = null);
}
```

### 2. Parameters
| Parameter | Type | Description | Invariants / Constraints | Default |
|---|---|---|---|---|
| `builder` / `app` | `IEndpointConventionBuilder` / `RouteHandlerBuilder` / `IApplicationBuilder` / `IHttpClientBuilder` / `IHealthChecksBuilder` | Target ASP.NET Core endpoint, application, HTTP client, or health-check builder. | Non-null (`ArgumentNullException`). | None (Required) |
| `policyName` | `string` / `string?` | Logical name of the configured resilience policy. | Non-null, non-whitespace on `RequireResilience`/`AddResiliencePolicy`/`AddCircuitBreakerCheck`; optional on `AddStandardResilienceHandler`. | `"http-standard-{builder.Name}"` (on `AddStandardResilienceHandler`) |
| `configureOptions` / `configure` | `Action<ResilienceDelegatingHandlerOptions>?` / `Action<IResiliencePipelineBuilder>?` | Optional delegate customizing request buffering or the standard resilience builder. | Optional; `MaxBufferSize` must be `>= 0`. | `null` (`10 MiB` buffer, `BufferRequestContent = true`) |
| `stateAccessor` | `Func<CircuitBreakerState>` | Delegate returning the current circuit breaker state for health probes. | Non-null (`ArgumentNullException`). | None (Required) |
| `failureStatus` / `tags` | `HealthStatus?` / `IEnumerable<string>?` | Optional reported failure status and health check tags. | Maps `Closed` -> `Healthy`, `HalfOpen` -> `Degraded`, `Open`/`Isolated` -> `failureStatus ?? Unhealthy`. | `null` (`HealthStatus.Unhealthy`) |

### 3. Returns
Returns the original builder (`TBuilder`, `RouteHandlerBuilder`, `IApplicationBuilder`, `IHttpClientBuilder`, `IHealthChecksBuilder`) for fluent chaining.

### 4. Exceptions & Failure Contracts
- `InvalidOperationException` when `ResilienceDelegatingHandler` receives a request body larger than `MaxBufferSize` while buffering is enabled, or when `ResilienceEndpointFilter` / `ResilienceMiddleware` attempts to retry after `HttpResponse.HasStarted` is `true`.
- `ArgumentOutOfRangeException` if `ResilienceDelegatingHandlerOptions.MaxBufferSize < 0`.

### 5. Remarks
`ResilienceEndpointFilter` and `ResilienceMiddleware` share a per-policy `HttpContext.Items` reentrancy guard so registering both `UseResilience()` and `RequireResilience()` never double-wraps the same policy. `ResilienceDelegatingHandler` disposes intermediate `HttpResponseMessage` objects discarded on retry.

### 6. Basic Example
```csharp
using EricksonLopez.Resilience.AspNetCore.Extensions;
using Microsoft.AspNetCore.Builder;
using Microsoft.Extensions.DependencyInjection;

public static class AspNetCoreBasicDemo
{
    public static void Configure(IServiceCollection services)
    {
        services.AddHttpClient("Catalog").AddStandardResilienceHandler();
    }
}
```

### 7. Advanced Example
```csharp
using EricksonLopez.Resilience.AspNetCore.Extensions;
using EricksonLopez.Resilience.Options;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.DependencyInjection;

public static class AspNetCoreAdvancedDemo
{
    public static void Configure(WebApplicationBuilder builder)
    {
        builder.Services.AddHttpClient("Billing")
            .AddResiliencePolicy("billing-policy", opt => opt.MaxBufferSize = 1024 * 1024);
        builder.Services.AddHealthChecks()
            .AddCircuitBreakerCheck("billing-cb", "billing-policy", () => CircuitBreakerState.Closed);

        var app = builder.Build();
        app.UseResilience();
        app.MapGet("/ping", (HttpContext ctx) => System.Threading.Tasks.Task.CompletedTask)
            .RequireResilience("ingress-policy");
    }
}
```

### 8. Best Practices
- Disable `BufferRequestContent` (`opt.BufferRequestContent = false`) for non-retryable large streaming uploads.

### 9. Performance Profile
`ResilienceEndpointFilter` and `ResilienceMiddleware` allocate no closure per pass-through request when no metadata is attached; `ResilienceDelegatingHandler` enforces a `10 MiB` memory cap on buffered retries.

### 10. Common Errors
- Registering `RequireResilience("policy")` without calling `AddEricksonLopezResilience()` causes `GetRequiredService<IResilienceExecutor>()` to fail at request time.

### 11. When to Use
Protecting ASP.NET Core Minimal API endpoints, `IHttpClientFactory` outbound HTTP clients, and readiness/liveness health probes.

### 12. When NOT to Use
Do not enable `BufferRequestContent = true` on multi-gigabyte streaming endpoints, and do not retry HTTP endpoints that begin streaming response bodies immediately before failures occur.

---

## Additional Consumer-Facing & L4 Adapter Types

To ensure complete coverage of all **73 public types** across the 7 packages (`docs/showcase/api-inventory.md`), the remaining enums, strategy callback context payloads, base exception, ASP.NET Core endpoint/health types, and L4 Polly adapter plumbing types are documented below.

### `EricksonLopez.Resilience.Exceptions.ResilienceException`

#### 1. Signature
```csharp
public class ResilienceException : Exception
{
    public ResilienceException();
    public ResilienceException(string message);
    public ResilienceException(string message, Exception innerException);
}
```

#### 2. Parameters
| Parameter | Type | Description | Invariants / Constraints | Default |
|---|---|---|---|---|
| `message` | `string` | Human-readable failure description. | Passed to base `Exception(message)` constructor. | `"A resilience fault occurred during operation execution."` |
| `innerException` | `Exception` | Underlying exception that caused this fault. | Passed to `Exception(message, innerException)`. | `null` |

#### 3. Remarks
Base exception hierarchy type for `CircuitBrokenException`, `RateLimitRejectedException`, `ResilienceConfigurationException`, `ResiliencePolicyNotFoundException`, and `ResilienceTimeoutException`.

---

### `EricksonLopez.Resilience.Options.BackoffType` and `RateLimiterType`

#### 1. Signature
```csharp
public enum BackoffType : byte
{
    Constant = 0,
    Linear = 1,
    Exponential = 2,
    ExponentialWithJitter = 3
}

public enum RateLimiterType
{
    SlidingWindow = 0,
    FixedWindow = 1,
    TokenBucket = 2,
    Concurrency = 3
}
```

#### 2. Remarks
- `BackoffType` controls delay scaling in `RetryStrategyOptions`; validated via `Enum.IsDefined` in `ResilienceStrategyValidator` (`BC-019`).
- `RateLimiterType` selects the algorithm in `RateLimiterStrategyOptions`; `SlidingWindow` requires `Window >= 4 ticks`.

---

### `EricksonLopez.Resilience.Options` Callback Context Types (`RetryAttemptContext`, `CircuitBreakerStateContext`, `TimeoutContext`, `RateLimiterContext`, `FallbackContext`, `HedgingContext`)

#### 1. Signature
```csharp
public sealed class RetryAttemptContext
{
    public RetryAttemptContext(ResilienceContext resilienceContext, int attemptNumber, TimeSpan delay, Exception? exception = null, object? result = null);
    public ResilienceContext ResilienceContext { get; }
    public int AttemptNumber { get; }
    public TimeSpan Delay { get; }
    public Exception? Exception { get; }
    public object? Result { get; }
}

public sealed class CircuitBreakerStateContext
{
    public CircuitBreakerStateContext(ResilienceContext? resilienceContext, CircuitBreakerState state, TimeSpan? breakDuration = null, Exception? lastException = null);
    public ResilienceContext? ResilienceContext { get; }
    public CircuitBreakerState State { get; }
    public TimeSpan? BreakDuration { get; }
    public Exception? LastException { get; }
}

public sealed class TimeoutContext
{
    public TimeoutContext(ResilienceContext resilienceContext, TimeSpan timeout);
    public ResilienceContext ResilienceContext { get; }
    public TimeSpan Timeout { get; }
}

public sealed class RateLimiterContext
{
    public RateLimiterContext(ResilienceContext resilienceContext, TimeSpan? retryAfter = null);
    public ResilienceContext ResilienceContext { get; }
    public TimeSpan? RetryAfter { get; }
}

public sealed class FallbackContext
{
    public FallbackContext(ResilienceContext context, Exception? exception = null, object? result = null);
    public ResilienceContext Context { get; }
    public Exception? Exception { get; }
    public object? Result { get; }
}

public sealed class HedgingContext
{
    public HedgingContext(ResilienceContext resilienceContext, int attemptNumber);
    public ResilienceContext ResilienceContext { get; }
    public int AttemptNumber { get; }
}
```

#### 2. Parameters
| Parameter | Type | Description | Invariants / Constraints | Default |
|---|---|---|---|---|
| `resilienceContext` / `context` | `ResilienceContext` / `ResilienceContext?` | Execution context associated with the strategy event. | Non-null (`ArgumentNullException`) on all constructors except `CircuitBreakerStateContext`, where transition hooks may have `null` context. | None (Required) |
| `attemptNumber` | `int` | Attempt index delivered to `RetryAttemptContext` or `HedgingContext`. | 0-based or 1-based retry index (`RetryAttemptContext`); 1-based speculative index (`HedgingContext`). | None (Required) |
| `delay` / `timeout` / `breakDuration` / `retryAfter` | `TimeSpan` / `TimeSpan?` | Strategy delay, configured timeout SLA, break interval, or `Retry-After` hint. | Non-negative duration (`RetryAttemptContext.Delay`, `TimeoutContext.Timeout`). | `null` (optional `breakDuration`, `retryAfter`) |
| `state` | `CircuitBreakerState` | Target state (`Closed`, `Open`, `HalfOpen`, `Isolated`) during circuit transition. | Defined enum member. | None (Required) |
| `exception` / `lastException` / `result` | `Exception?` / `object?` | Failure exception or boxed result outcome that triggered the hook. | Mutually populated depending on exception vs `Result<T>` failure path. | `null` |

---

### `EricksonLopez.Resilience.AspNetCore` Metadata & HealthCheck (`ResilienceEndpointMetadata`, `ResilienceCircuitBreakerHealthCheck`)

#### 1. Signature
```csharp
public sealed class ResilienceEndpointMetadata
{
    public ResilienceEndpointMetadata(string policyName);
    public string PolicyName { get; }
    public override string ToString();
}

public sealed class ResilienceCircuitBreakerHealthCheck : IHealthCheck
{
    public ResilienceCircuitBreakerHealthCheck(string policyName, Func<CircuitBreakerState> stateAccessor);
    public Task<HealthCheckResult> CheckHealthAsync(HealthCheckContext context, CancellationToken cancellationToken = default);
}
```

#### 2. Parameters
| Parameter | Type | Description | Invariants / Constraints | Default |
|---|---|---|---|---|
| `policyName` | `string` | Logical policy name associated with the endpoint or circuit breaker health check. | Non-null, non-whitespace (`ArgumentException`). | None (Required) |
| `stateAccessor` | `Func<CircuitBreakerState>` | Synchronous delegate supplying the current `CircuitBreakerState`. | Non-null (`ArgumentNullException`). | None (Required) |
| `context` | `HealthCheckContext` | ASP.NET Core health check registration context. | Provides `Registration.FailureStatus` fallback (`HealthStatus.Unhealthy` if null). | None (Required) |
| `cancellationToken` | `CancellationToken` | Cancellation token accepted to satisfy `IHealthCheck`. | Accepted by contract; synchronous evaluation does not block. | `default` |

---

### `EricksonLopez.Resilience.Polly` Low-Level Engine Plumbing (`PollyContextAdapter`, `PollyPipelineBuilderTranslator`)

#### 1. Signature
```csharp
public static class PollyContextAdapter
{
    public static global::Polly.ResilienceContext ToPollyContext(ResilienceContext ecosystemContext);
    public static ResilienceContext? GetEcosystemContext(global::Polly.ResilienceContext pollyContext);
    public static void Return(global::Polly.ResilienceContext pollyContext);
}

public static class PollyPipelineBuilderTranslator
{
    public static IResiliencePipeline TranslateAndBuild(IResiliencePipelineBuilder builder);
    public static IResiliencePipeline<TResult> TranslateAndBuild<TResult>(ResiliencePipelineBuilder<TResult> builder);
}
```

#### 2. Parameters
| Parameter | Type | Description | Invariants / Constraints | Default |
|---|---|---|---|---|
| `ecosystemContext` | `ResilienceContext` | Ecosystem context to wrap inside a pooled Polly context. | Non-null (`ArgumentNullException`). | None (Required) |
| `pollyContext` | `global::Polly.ResilienceContext` | Pooled Polly context being unwrapped or returned to `ResilienceContextPool.Shared`. | Non-null on `GetEcosystemContext`; `Return` is null-safe (no-op if `null`). | None (Required) |
| `builder` | `IResiliencePipelineBuilder` / `ResiliencePipelineBuilder<TResult>` | Validated builder whose strategies are sorted by `Order` and compiled. | Non-null (`ArgumentNullException`); throws `ResilienceConfigurationException` on unsupported or invalid strategies. | None (Required) |
