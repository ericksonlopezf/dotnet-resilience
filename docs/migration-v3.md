# Migration Guide: v2.0.0 to v3.0.0

## Overview

`EricksonLopez.Resilience` **`3.0.0`** establishes a pure **`.NET 10 LTS` (`net10.0`)** target framework floor, introduces contract-level pipeline disposal semantics, memory-bounded HTTP retry buffering, credential redaction in OpenTelemetry spans, and dependency alignment with **`EricksonLopez.Result` `4.0.0`** and **`EricksonLopez.Mediator` `3.0.0`**.

---

## Summary of Breaking Changes

| ID | Component | Change | Compiler / Runtime Impact |
|---|---|---|---|
| **BC-010** | `IResiliencePipeline`, `IResiliencePipeline<TResult>`, `IResiliencePipelineRegistry` | Now inherit `IDisposable` and `IAsyncDisposable` (`ResiliencePipelineRegistry` throws `ObjectDisposedException` after disposal) | Compile-time (`CS0535`) on custom pipeline implementations / runtime `ObjectDisposedException` |
| **BC-011** | `ResilienceDelegatingHandler`, `ResilienceDelegatingHandlerOptions` | Enforces `MaxBufferSize = 10 MB` default ceiling on buffered HTTP request bodies | Runtime `InvalidOperationException` when buffered request bodies exceed 10 MB |
| **BC-012** | `ResilienceActivitySource` | Non-null `ExceptionSanitizer` (`Func<Exception, (string, string?)>`) defaulting to `DefaultSanitize` with post-sanitizer `SanitizeString` scrubbing | Span attribute redaction & non-null signature change |
| **BC-013** | `ResilienceContext.AttemptNumber` | Init-only (`AttemptNumber` is `{ get; init; } = 1`); use `WithAttemptNumber(int)` | Binary/source breaking (`CP0002` / `CS8852`) for post-construction `context.AttemptNumber = ...` assignments |
| **BC-014** | `ResilienceDelegatingHandler` | 2-arg ctor replaced by `(IResilienceExecutor, string, ResilienceDelegatingHandlerOptions? options = null)` | Binary breaking (`CP0002`) for pre-compiled 2.0.0 callers; source-compatible on recompile |
| **BC-015** | All 7 NuGet Packages (`Directory.Build.props`) | Pure `.NET 10 LTS` (`net10.0`) target framework floor (`net8.0` and `net9.0` multi-targeting dropped) | Consumer projects must target `net10.0` or later |
| **BC-016** | `EricksonLopez.Resilience`, `EricksonLopez.Resilience.Mediator` | Upgraded `EricksonLopez.Result` (`3.0.0 -> 4.0.0`) and `EricksonLopez.Mediator` (`2.0.0 -> 3.0.0`) | Consumer projects must align to `Result 4.0.0` & `Mediator 3.0.0` and migrate off removed `Mediator.Polly` |
| **BC-017** | `ResultRetryClassifier`, `DbExceptionTransientClassifier` | Zero-reflection database classification (`ADR-008`) & refined `FileNotFound`/`Timeout`/`AggregateException` rules | Custom exceptions exposing `.Number`/`.SqlState` require `IDatabaseTransientClassifier` registration |
| **BC-018** | `ResiliencePipelineBuilderExtensions.AddStandardResilience` | Wires `ResultRetryClassifier` into `CircuitBreakerStrategyOptions.ShouldHandleResult` | Frequent transient `Result<T>` failures now open circuit breakers |
| **BC-019** | `ResilienceStrategyValidator`, `PollyPipelineBuilderTranslator` | Rejects undefined `BackoffType`/`RateLimiterType` enums, `SlidingWindow < 4 ticks`, and unsupported strategy option types | Fails fast with `ResilienceConfigurationException` |

---

## Step-by-Step Upgrade Instructions

### 1. BC-010 — Implement `IDisposable` and `IAsyncDisposable` on Custom Pipelines

`IResiliencePipeline` and `IResiliencePipeline<TResult>` now inherit both `IDisposable` and `IAsyncDisposable` so rate-limiter permits and engine-owned resources are deterministically released.

- Built-in implementations (`PollyResiliencePipeline`, `PollyResiliencePipeline<TResult>`, `PassthroughResiliencePipeline`, `PassthroughResiliencePipeline<TResult>`) already implement both interfaces.
- Any custom implementation or manual test double must implement `Dispose()` and `DisposeAsync()`:

```csharp
using System.Threading;
using System.Threading.Tasks;
using EricksonLopez.Resilience;

public sealed class CustomPipeline : IResiliencePipeline
{
    public ValueTask<TResult> ExecuteAsync<TResult>(
        System.Func<ResilienceContext, ValueTask<TResult>> operation,
        ResilienceContext context,
        CancellationToken cancellationToken = default) => operation(context);

    public ValueTask<TResult> ExecuteAsync<TResult>(
        System.Func<CancellationToken, ValueTask<TResult>> operation,
        CancellationToken cancellationToken = default) => operation(cancellationToken);

    public ValueTask ExecuteAsync(
        System.Func<ResilienceContext, ValueTask> operation,
        ResilienceContext context,
        CancellationToken cancellationToken = default) => operation(context);

    public ValueTask ExecuteAsync(
        System.Func<CancellationToken, ValueTask> operation,
        CancellationToken cancellationToken = default) => operation(cancellationToken);

    public void Dispose() { }

    public ValueTask DisposeAsync() => ValueTask.CompletedTask;
}
```

### 2. BC-011 — Configure `ResilienceDelegatingHandlerOptions.MaxBufferSize` for Large HTTP Payloads

`ResilienceDelegatingHandler` now enforces `ResilienceDelegatingHandlerOptions.MaxBufferSize` (default `10 * 1024 * 1024` bytes / 10 MB) when buffering `HttpContent` for retries. If an application retries requests larger than 10 MB, increase the cap explicitly:

```csharp
services.AddHttpClient("resilient-upload")
    .AddResiliencePolicy("upload-policy", options =>
    {
        options.MaxBufferSize = 50 * 1024 * 1024; // 50 MB
    });
```

### 3. BC-012 — OpenTelemetry Exception Message Sanitization

`ResilienceActivitySource.ExceptionSanitizer` is annotated `[AllowNull]` and coerces `null` assignments to `DefaultSanitize`. Furthermore, `ResilienceActivitySource.RecordException` **always** runs `SanitizeString(...)` on the returned `(Message, StackTrace)` tuple post-sanitizer—even when a custom `ExceptionSanitizer` delegate is supplied—preventing accidental credential or bearer-token leaks onto OpenTelemetry spans.

### 4. Upgrading `EricksonLopez.Result` (v4.0.0) and `EricksonLopez.Mediator` (v3.0.0)

1. Upgrade `EricksonLopez.Result` references to `4.0.0`. Note that `EricksonLopez.Result` `4.0.0` removed obsolete `Error` / `Result` compatibility overloads and split `EricksonLopez.Result.Validation` cleanly from `EricksonLopez.Validation`.
2. Upgrade `EricksonLopez.Mediator` references to `3.0.0`.

### 5. Migrating from `EricksonLopez.Mediator.Polly` (`ADR-036`) to `EricksonLopez.Resilience.Mediator`

`EricksonLopez.Mediator` `3.0.0` removed the legacy `EricksonLopez.Mediator.Polly` package (`ADR-036`). All Mediator request resilience must use `EricksonLopez.Resilience.Mediator` paired with `EricksonLopez.Resilience.DependencyInjection`:

1. Remove `EricksonLopez.Mediator.Polly` and direct `Polly` packages from application projects.
2. Add `EricksonLopez.Resilience.Mediator` and `EricksonLopez.Resilience.DependencyInjection`:
   ```bash
   dotnet add package EricksonLopez.Resilience.DependencyInjection
   dotnet add package EricksonLopez.Resilience.Mediator
   ```
3. Mark commands or queries with `IResilientRequest`:
   ```csharp
   using EricksonLopez.Mediator;
   using EricksonLopez.Resilience.Mediator.Contracts;
   using EricksonLopez.Result;

   public sealed record ProcessPaymentCommand(string OrderId)
       : ICommand<Result<string>>, IResilientRequest
   {
       public string ResiliencePolicy => "payment-policy";
   }
   ```
4. Register named policies and the Mediator pipeline behavior in DI:
   ```csharp
   using EricksonLopez.Resilience.DependencyInjection;
   using EricksonLopez.Resilience.Extensions;
   using EricksonLopez.Resilience.Mediator.Extensions;

   services.AddEricksonLopezResilience(options =>
   {
       options.AddPolicy("payment-policy", builder => builder.AddStandardResilience());
   });
   services.AddResiliencePipelineBehavior();
   ```
