# Architecture & Design Principles

## 1. Architectural Mission

The primary objective of `EricksonLopez.Resilience` is to provide a decoupled resilience library for .NET 10 LTS (`net10.0`) microservices and modular monoliths.

In many legacy systems, Polly is injected directly into domain services, application handlers, and HTTP clients. This creates severe architectural coupling:
- Application handlers become dependent on third-party infrastructure abstractions (`Polly.ResiliencePipeline`, `Polly.ResilienceContext`).
- Testing requires mocking complex third-party execution delegates.
- Upgrading or replacing resilience engines requires rewriting business logic across dozens of modules.

`EricksonLopez.Resilience` completely decouples application and domain code from Polly through strict Clean Architecture layering.

```mermaid
flowchart TD
    subgraph Presentation ["Presentation Layer (L3)"]
        API["ASP.NET Core Minimal APIs / Controllers"]
        DelegatingHandler["ResilienceDelegatingHandler"]
    end

    subgraph Application ["Application Layer (L2 / L3)"]
        Mediator["EricksonLopez.Mediator"]
        PipelineBehavior["ResiliencePipelineBehavior"]
        Services["Application Services"]
        Abstractions["IResilienceExecutor / IResiliencePipeline / IResiliencePolicy"]
    end

    subgraph Core ["EricksonLopez.Resilience (Domain/Application Boundary - L2)"]
        Builder["ResiliencePipelineBuilder"]
        Classifier["ResultRetryClassifier"]
        Registry["ResiliencePipelineRegistry"]
    end

    subgraph Infrastructure ["Infrastructure Layer (EricksonLopez.Resilience.Polly - L4)"]
        PollyAdapter["PollyResiliencePipeline"]
        PollyTranslator["PollyPipelineBuilderTranslator"]
        PollyEngine["Polly v8 Core Engine"]
    end

    API --> DelegatingHandler
    API --> Mediator
    Mediator --> PipelineBehavior
    PipelineBehavior --> Abstractions
    Services --> Abstractions
    DelegatingHandler --> Abstractions
    Abstractions --> Core
    Core --> Infrastructure
    Infrastructure --> PollyEngine
```

---

## 2. Layer Segregation Matrix

| Package | Clean Architecture Layer | Allowed Dependencies | Prohibited Elements |
|---|---|---|---|
| `EricksonLopez.Resilience.Abstractions` | L0 Foundation | .NET BCL, `System.Threading.RateLimiting` | Polly, ASP.NET Core, EF Core, direct third-party SDKs |
| `EricksonLopez.Resilience` | L2 Application / Core | `Resilience.Abstractions`, `EricksonLopez.Result` | Polly, ASP.NET Core, Third-party SDKs |
| `EricksonLopez.Resilience.Polly` | L4 Infrastructure Adapter | `Resilience.Abstractions`, `Resilience` (Core), `Resilience.OpenTelemetry`, `Polly.Core`, `Polly.RateLimiting` | Presentation logic, Domain business rules |
| `EricksonLopez.Resilience.DependencyInjection` | L3 Integration / Composition | `Resilience.Abstractions`, `Resilience` (Core), `Resilience.Polly`, `Microsoft.Extensions.DependencyInjection.Abstractions`, `Microsoft.Extensions.Options`, `Microsoft.Extensions.Configuration.Abstractions` | Presentation UI, Direct DB persistence |
| `EricksonLopez.Resilience.Mediator` | L3 Integration | `EricksonLopez.Mediator`, `Resilience.Abstractions`, `Microsoft.Extensions.DependencyInjection.Abstractions` | Direct Polly types |
| `EricksonLopez.Resilience.OpenTelemetry` | L3 Observability | `Resilience.Abstractions`, `OpenTelemetry.Api`, `System.Diagnostics` | Direct DB persistence, UI rendering |
| `EricksonLopez.Resilience.AspNetCore` | L3 Presentation / Web | `Microsoft.AspNetCore.App`, `Resilience.Abstractions`, `Resilience` (Core), `Resilience.DependencyInjection` | Business invariant validation |

---

## 2.1 Package Dependency Graph

```mermaid
flowchart TD
    Abstractions["EricksonLopez.Resilience.Abstractions (L0)"]
    Core["EricksonLopez.Resilience (L2 Core)"]
    Polly["EricksonLopez.Resilience.Polly (L4)"]
    DI["EricksonLopez.Resilience.DependencyInjection (L3)"]
    Mediator["EricksonLopez.Resilience.Mediator (L3)"]
    OTel["EricksonLopez.Resilience.OpenTelemetry (L3)"]
    AspNetCore["EricksonLopez.Resilience.AspNetCore (L3)"]

    Core --> Abstractions
    Polly --> Abstractions
    Polly --> Core
    Polly --> OTel
    DI --> Abstractions
    DI --> Core
    DI --> Polly
    Mediator --> Abstractions
    OTel --> Abstractions
    AspNetCore --> Abstractions
    AspNetCore --> Core
    AspNetCore --> DI
```

---

## 3. Resilience Strategy Pipeline Order

Resilience strategies must be ordered logically to avoid cascading failures and resource exhaustion:

```mermaid
sequenceDiagram
    autonumber
    actor Client
    participant RateLimiter as "Rate Limiter (Shed Overload)"
    participant Timeout as "Total Timeout (SLA Bound)"
    participant Retry as "Retry with Jitter (Transient Recovery)"
    participant CircuitBreaker as "Circuit Breaker (Fail-Fast)"
    participant Target as "Target Operation / Resource"

    Client->>RateLimiter: "ExecuteAsync()"
    RateLimiter->>Timeout: "Allowed Throughput"
    Timeout->>Retry: "Budget Clock Active"
    Retry->>CircuitBreaker: "Attempt 1"
    CircuitBreaker->>Target: "Circuit Closed"
    Target-->>CircuitBreaker: "Transient Failure"
    CircuitBreaker-->>Retry: "Record Failure & Propagate"
    Retry->>CircuitBreaker: "Attempt 2 (Backoff + Jitter)"
    CircuitBreaker->>Target: "Circuit Closed"
    Target-->>CircuitBreaker: "Success (200 OK / Result.Success)"
    CircuitBreaker-->>Retry: "Record Success"
    Retry-->>Timeout: "Pass Outcome"
    Timeout-->>RateLimiter: "Within SLA Budget"
    RateLimiter-->>Client: "Result<T>"
```

1. **Rate Limiting (Outer)**: Reject requests immediately when concurrency or rate limits are exceeded before consuming execution threads or timeout budgets.
2. **Total Timeout**: Enforce strict upper-bound SLA execution time across all retry attempts.
3. **Retry with Jitter**: Recover from transient hiccups with decorrelated jitter backoff while short-circuiting immediately on `CircuitBrokenException`.
4. **Circuit Breaker (Inner Guard)**: Observe per-attempt health and fail fast if the downstream system is unhealthy.
5. **Target Operation**: Protected domain or infrastructure operation.

---

## 4. Key Architectural Invariants

1. **Pure Asynchrony**: All execution APIs return `ValueTask` or `ValueTask<TResult>`. Synchronous blocking APIs (`.Execute()`) are strictly forbidden to eliminate threadpool starvation risks (`ADR-006`).
2. **Deterministic Context Lifecycle**: `ResilienceContext` is a copy-on-write identity carrier. Updating `OperationName`, `CorrelationId`, `TenantId`, `AttemptNumber`, or `CancellationToken` via `With*` returns an isolated snapshot without mutating sibling contexts.
3. **Domain Error vs Infrastructure Error Segregation**: Business validation failures (`ErrorType.Validation`), security rejections (`Unauthorized`, `Forbidden`), and domain conflicts are never retried. Only transient infrastructure faults (`ErrorType.Unavailable`, `ErrorType.Infrastructure`, transient exceptions) participate in retry loops.
4. **Zero Runtime Reflection**: All pipeline registrations, strategy translations, and configuration bindings use static factories or reflection-free explicit binders (`ResilienceConfigurationExtensions`) to ensure 100% Native AOT and trimming safety (`ADR-005`, `ADR-009`).

---

## 5. Circuit Breaker State Machine

The Circuit Breaker transitions deterministically through four lifecycle states defined in `CircuitBreakerState`:

```mermaid
stateDiagram-v2
    [*] --> Closed : "Initialization"

    Closed --> Open : "FailureRatio >= Threshold (MinimumThroughput met)"
    note right of Closed : "Normal operation. All calls pass through."

    Open --> HalfOpen : "BreakDuration expires"
    note right of Open : "Fail-fast. Throws CircuitBrokenException immediately."

    HalfOpen --> Closed : "Trial executions succeed"
    HalfOpen --> Open : "Trial execution fails"

    Closed --> Isolated : "Manual administrative isolation"
    Open --> Isolated : "Manual administrative isolation"
    HalfOpen --> Isolated : "Manual administrative isolation"
    Isolated --> Closed : "Manual reset / health check recovery"
    note right of Isolated : "Circuit forced permanently open for emergency mitigation."
```

---

## 6. Error Classification & Decision Flow

The error handling architecture decouples business results from low-level network exceptions via `IResultRetryClassifier` and `RetryabilityDecision`:

```mermaid
flowchart TD
    Start(["Execution Outcome"]) --> CheckType{"Is Exception or Result?"}

    CheckType -- "Exception" --> ExClassifier["TransientExceptionClassifier"]
    ExClassifier --> ExTransient{"Is Transient Exception?"}
    ExTransient -- "Yes (Socket, Timeout, 503)" --> DecisionRetry["RetryabilityDecision.Retry"]
    ExTransient -- "No (Argument, Validation, Security)" --> DecisionNoRetry["RetryabilityDecision.DoNotRetry"]

    CheckType -- "Result<T>" --> ResultClassifier["ResultRetryClassifier"]
    ResultClassifier --> IsSuccess{"Result.IsSuccess?"}
    IsSuccess -- "Yes" --> SuccessOutcome(["Return Successful Result"])
    IsSuccess -- "No" --> ErrClassifier["Evaluate Error.Type and Retryability"]
    ErrClassifier --> ErrTransient{"Is Unavailable or Infrastructure?"}
    ErrTransient -- "Yes" --> DecisionRetry
    ErrTransient -- "No (Validation, Domain, Conflict)" --> DecisionNoRetry

    DecisionRetry --> CheckAttempts{"AttemptCount < MaxRetries?"}
    CheckAttempts -- "Yes" --> ComputeBackoff["Calculate Backoff Delay + Jitter"]
    ComputeBackoff --> NextAttempt(["Execute Next Attempt"])
    CheckAttempts -- "No" --> Exhausted(["Retry Budget Exhausted"])

    DecisionNoRetry --> StopRetry(["Propagate Failure Immediately"])
```

---

## 7. End-to-End Processing & Dispatch Flow

From client presentation request to target execution and telemetry recording:

```mermaid
flowchart TD
    ClientReq["Client / HTTP / Mediator Request"] --> ContextInit["Create ResilienceContext with Operation and Tenant"]
    ContextInit --> RegLookup["Resolve IResiliencePipeline from IResiliencePipelineRegistry"]
    RegLookup --> StrategyStack["Execute via Strategy Stack"]

    subgraph StrategyStack ["Compiled Strategy Stack (Outer to Inner)"]
        FallbackStrat["1. Fallback Handler: Outer Degraded Contingency"]
        RL["2. Rate Limiter: SlidingWindow / TokenBucket / Concurrency"]
        TO["3. Total SLA Timeout"]
        RetryPolicy["4. Jittered Retry Loop"]
        CB["5. Circuit Breaker: Closed / HalfOpen"]
        Hedging["6. Speculative Hedging / Parallel Replicas"]
    end

    StrategyStack --> TargetResource[("Downstream API / Database / Microservice")]
    TargetResource --> Telemetry["Record ResilienceMeter and ResilienceActivitySource Metrics/Spans"]
    Telemetry --> ClientResp["Return Typed Result&lt;T&gt; / Outcome to Caller"]
```

---

## 8. Distributed Retry & Hedging Boundaries `(a)–(e)`

`EricksonLopez.Resilience` provides **bounded at-least-once retry and speculative hedging**—never distributed *exactly-once* guarantees (`ADR-004`):

1. **(a) Preconditions**: Policies must be registered in `IResiliencePipelineRegistry` before execution; mutating operations wrapped in retries/hedging must supply a stable `CorrelationId`/`IdempotencyKey` via `ResilienceContext` and instantiate a fresh database transaction / Unit of Work inside each attempt delegate.
2. **(b) Consistency Boundary**: Each execution attempt runs against an isolated copy-on-write `ResilienceContext` snapshot (`OperationName`, `TenantId`, `CorrelationId`, `AttemptNumber`, linked `CancellationToken`); state consistency across attempts relies on external idempotency (`EricksonLopez.Idempotency`) and optimistic concurrency (`EricksonLopez.Concurrency`).
3. **(c) Failure Model (`Result` vs Fatal)**: `ResultRetryClassifier` inspects `Result<T>` (`ErrorType.Unavailable` / `ErrorType.Infrastructure` retry; `Validation`, `Conflict`, `Unauthorized`, `Forbidden`, `NotFound` short-circuit immediately) and `DbExceptionTransientClassifier` evaluates `DbException` without reflection. Policy rejections throw structured exceptions (`CircuitBrokenException`, `ResilienceTimeoutException`, `RateLimitRejectedException`, `ResiliencePolicyNotFoundException`).
4. **(d) Temporal & Lease Semantics**: Total SLA deadlines (`TimeoutStrategyOptions`), decorrelated exponential jitter backoff (`RetryStrategyOptions`), circuit break windows (`CircuitBreakerStrategyOptions.BreakDuration` + `SamplingDuration`), and speculative hedge delays (`HedgingStrategyOptions.Delay`) are governed via `TimeProvider` and cooperative `CancellationToken` links.
5. **(e) Safety & Liveness Guarantees**: **Safety** — permanent domain rejections never trigger duplicate retries, and `CircuitBreakerState.Isolated` provides deterministic emergency load shedding; **Liveness** — bounded `MaxRetryAttempts`, `Timeout`, `QueueLimit`, and `HalfOpen` trial probes prevent unbounded retry storms and threadpool starvation.
