# Functional Map: EricksonLopez.Resilience (Archetype II)

This document models the end-to-end runtime and compile-time behavior of `EricksonLopez.Resilience` under **Archetype II (Mediation, Cross-Cutting State, Resilience & Data)**, grounded strictly in the AST contracts verified in [`api-inventory.md`](api-inventory.md).

---

## 1. End-to-End Archetype II Flow

```mermaid
flowchart LR
    S1["1. Application Entry and Context Setup (ResilienceContext / IResilientRequest)"]
    S2["2. Pipeline Interception (IResilienceExecutor / ResiliencePipelineBehavior / ResilienceEndpointFilter / ResilienceDelegatingHandler)"]
    S3["3. Registry Lookup and Strategy Ordering (IResiliencePipelineRegistry / Order)"]
    S4["4. Pooled Polly v8 Execution (RateLimiter / Timeout / Retry / CircuitBreaker / Hedging / Fallback)"]
    S5["5. Telemetry, Sanitized Tracing and Outcome Translation (ResilienceMeter / ResilienceActivitySource / ResultRetryClassifier)"]
    S6["6. Scope Restoration and Deterministic Disposal (TokenScope / PollyContextAdapter.Return / DisposeAsync)"]

    S1 --> S2 --> S3 --> S4 --> S5 --> S6
```

---

## 2. Five Formal Invariant Axes

| Axis | Formal Guarantee in `EricksonLopez.Resilience` | Enforcing Types in `src/` |
|---|---|---|
| **(a) Caller Preconditions** | Policy names must be non-null/non-whitespace (`ArgumentException.ThrowIfNullOrWhiteSpace`). Builder options are fail-fast validated (`MaxRetryAttempts >= 0`, `Delay >= 0`, `MaxDelay >= Delay`, finite `FailureRatio` in `(0.0, 1.0]`, `MinimumThroughput > 0`, `SamplingDuration > 0`, `BreakDuration >= 10ms`, `Timeout > 0`, `PermitLimit > 0`, `QueueLimit >= 0`, `FallbackAction != null`). Outbound HTTP request bodies are bounded by `ResilienceDelegatingHandlerOptions.MaxBufferSize` (`10 MiB` default). | `ResiliencePipelineBuilder`, `ResiliencePipelineBuilder<TResult>`, `ResilienceStrategyValidator`, `ResilienceContext`, `ResilienceDelegatingHandler` |
| **(b) Atomicity & Consistency Boundary** | `EricksonLopez.Resilience` wraps each attempt delegate cleanly via `ResilienceExecutionContextScope` (`AsyncLocal<CancellationToken>`) and copy-on-write `ResilienceContext.WithAttemptNumber(...)`, ensuring retries or parallel hedged branches never mutate shared attempt indices or `CancellationToken` state across sibling tasks. Database transactions and Unit-of-Work scopes MUST be opened *inside* the execution delegate per attempt so aborted attempts roll back cleanly without corrupting tracked entities. | `ResilienceContext`, `ResilienceExecutionContextScope`, `PollyResiliencePipeline`, `PollyResiliencePipeline<TResult>`, `PollyPipelineBuilderTranslator` |
| **(c) Failure Model (`Result<T>` vs. Guard Exceptions)** | Expected domain/business rejections returned as `Result<T>` / `Error` flow through `ResultRetryClassifier`: `ErrorRetryability.Transient` or `ErrorType.Unavailable`/`Infrastructure` returns `RetryabilityDecision.Retry`; `Validation`/`Domain`/`Unauthorized`/`Forbidden`/`NotFound`/`Conflict` or `ErrorRetryability.Permanent` returns `RetryabilityDecision.DoNotRetry` without throwing exceptions. Infrastructure boundary rejections throw typed `ResilienceException` subclasses (`CircuitBrokenException`, `RateLimitRejectedException`, `ResilienceTimeoutException`, `ResiliencePolicyNotFoundException`, `ResilienceConfigurationException`). Caller `OperationCanceledException` is never retried unless wrapping a timeout exception. | `ResultRetryClassifier`, `DbExceptionTransientClassifier`, `PollyExceptionTranslator`, `ResilienceException` hierarchy |
| **(d) Temporal Semantics** | Total and per-attempt deadlines are enforced cooperatively via linked `CancellationTokenSource` instances (`TimeoutStrategyOptions.Timeout`). `RateLimiterStrategyOptions` governs `Window`, `SlidingWindow` (4 segments, `Window.Ticks >= 4`), `FixedWindow`, `TokenBucket`, or `Concurrency` permits and propagates `RetryAfter`. `CircuitBreakerStrategyOptions` evaluates rolling `SamplingDuration` windows and opens for `BreakDuration` (`>= 10ms`) before probing in `HalfOpen`. `HedgingStrategyOptions<TResult>` spawns concurrent speculative branches after `Delay`. | `TimeoutStrategyOptions`, `RateLimiterStrategyOptions`, `CircuitBreakerStrategyOptions`, `HedgingStrategyOptions<TResult>` |
| **(e) Safety & Liveness Under Concurrency** | `ResiliencePipelineRegistry` uses `ConcurrentDictionary` lock-free reads and a `System.Threading.Lock` guard for registration/disposal races; replacing a policy disposes the superseded pipeline, and registering on a disposed registry disposes the incoming pipeline and throws `ObjectDisposedException`. `PollyContextAdapter` pools `Polly.ResilienceContext` via `ResilienceContextPool.Shared` and returns it in `finally` blocks. `ResilienceActivitySource` enforces a `250ms` regex timeout against ReDoS when sanitizing secrets, and `ResilienceMeter` bounds metric cardinality (`IncludeTenantIdTag = false`, `MaxOperationNameLength = 64`). | `ResiliencePipelineRegistry`, `PollyContextAdapter`, `ResilienceActivitySource`, `ResilienceMeter`, `ResilienceEndpointFilter`, `ResilienceMiddleware` |

---

## 3. Per-Transition Contracts

| Transition | Input Type | Responsible Component | Observable Mutation / Effect | Output Type |
|---|---|---|---|---|
| `1 -> 2` Application Entry -> Interception | `ResilienceContext` / `IResilientRequest` / `HttpRequestMessage` / `HttpContext` | `ResiliencePipelineBehavior<TRequest, TResponse>`, `ResilienceDelegatingHandler`, `ResilienceEndpointFilter`, `ResilienceMiddleware` | Enforces reentrancy key (`__EricksonLopez_Resilience_Enforced_{Policy}`), `Response.HasStarted` guard, bounded HTTP content buffering (`LoadIntoBufferAsync`), and builds `ResilienceContext`. | `ResilienceContext` + `Func<ResilienceContext, ValueTask<TResult>>` |
| `2 -> 3` Interception -> Registry Lookup | `string policyName` | `PollyResilienceExecutor`, `ResiliencePipelineRegistry` | Resolves `IResiliencePipeline<TResult>` or `IResiliencePipeline` lock-free from `ConcurrentDictionary`; starts `Activity` (`Resilience.Execute`) and emits Trace log. | `IResiliencePipeline` or `IResiliencePipeline<TResult>` (or throws `ResiliencePolicyNotFoundException`) |
| `3 -> 4` Pipeline -> Polly Adapter Dispatch | `ResilienceContext`, `CancellationToken` | `PollyResiliencePipeline`, `PollyResiliencePipeline<TResult>`, `PollyContextAdapter` | Links caller & context `CancellationToken`, checks out pooled `Polly.ResilienceContext`, sets `ResilienceExecutionContextScope`, orders strategies by `Order`, and executes Polly pipeline. | `Polly.Outcome<TResult>` |
| `4 -> 5` Execution -> Classification & Telemetry | `Outcome<TResult>` / `Exception` | `ResultRetryClassifier`, `PollyExceptionTranslator`, `ResilienceMeter`, `ResilienceActivitySource` | Evaluates `RetryabilityDecision`, triggers `OnRetry`/`OnTimeout`/`OnRejected`/`OnFallback`/`OnHedging`/`OnCircuit*`, translates Polly exceptions to `ResilienceException`, scrubs secrets, and records metrics/events. | `TResult` / `Result<T>` or typed `ResilienceException` |
| `5 -> 6` Completion -> Cleanup & Disposal | `Polly.ResilienceContext`, `CancellationTokenSource?`, `TokenScope`, `ResiliencePipelineRegistry` | `PollyContextAdapter.Return`, `TokenScope.Dispose`, `ResiliencePipelineRegistry.DisposeAsync` | Restores prior `AsyncLocal<CancellationToken>`, returns pooled `Polly.ResilienceContext`, disposes linked CTS and intermediate HTTP responses, and disposes underlying `RateLimiter` instances on host shutdown. | Clean completion / `ValueTask` |

---

## 4. Runtime Sequence & State Transitions

```mermaid
sequenceDiagram
    autonumber
    participant Caller as "Application / Endpoint / Handler"
    participant Exec as "PollyResilienceExecutor"
    participant Reg as "IResiliencePipelineRegistry"
    participant Pipe as "PollyResiliencePipeline"
    participant Polly as "Polly v8 Engine"
    participant Tel as "ResilienceMeter / ResilienceActivitySource"

    Caller->>Exec: "ExecuteAsync(policyName, operation, context, ct)"
    Exec->>Reg: "TryGetPipeline<TResult>() / GetPipeline()"
    Reg-->>Exec: "IResiliencePipeline"
    Exec->>Tel: "StartExecutionActivity()"
    Exec->>Pipe: "ExecuteAsync(operation, context, ct)"
    Pipe->>Polly: "ExecuteOutcomeAsync(callback, pollyContext, state)"
    Polly-->>Pipe: "Outcome<TResult>"
    Pipe-->>Exec: "Result or translated ResilienceException"
    Exec->>Tel: "RecordExecution() / RecordException()"
    Exec-->>Caller: "ValueTask<TResult>"
```

```mermaid
stateDiagram-v2
    [*] --> Closed : "Initialize CircuitBreakerStrategyOptions"
    Closed --> Open : "FailureRatio >= threshold and throughput >= MinimumThroughput"
    Open --> HalfOpen : "BreakDuration elapsed"
    HalfOpen --> Closed : "Probe execution succeeds"
    HalfOpen --> Open : "Probe execution fails"
    Closed --> Isolated : "Manual isolation"
    Open --> Isolated : "Manual isolation"
    HalfOpen --> Isolated : "Manual isolation"
    Isolated --> Closed : "Manual reset"
```
