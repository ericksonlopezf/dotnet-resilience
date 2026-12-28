# Level 10: Enterprise Architecture — Mission-Critical Reference Solution

## 1. End-to-End Clean Architecture Overview (`Level10EnterpriseArchitecture.cs`)
In an enterprise microservice, resilience spans Presentation, Mediator, Application, Persistence, and Telemetry without leaking Polly v8 into Domain or Application contracts:

```mermaid
flowchart TD
    Client["Client / API Gateway"] -- "HTTP POST" --> Ingress["ASP.NET Core Endpoint (RequireResilience)"]
    Ingress -- "Handle" --> Mediator["ResiliencePipelineBehavior&lt;CheckoutOrderCommand, Result&lt;CheckoutReceipt&gt;&gt;"]
    Mediator -- "Intercept" --> Executor["IResilienceExecutor (enterprise-checkout-policy)"]
    Executor --> RateLimiter["1. Ingress Rate Limiter"]
    RateLimiter --> Timeout["2. Operation Timeout"]
    Timeout --> ResultRetry["3. ResultRetry (Exponential Jitter)"]
    ResultRetry --> CircuitBreaker["4. Circuit Breaker"]
    CircuitBreaker --> Handler["5. CheckoutOrderCommandHandler (Fresh UoW + Idempotency)"]
    Handler --> Snapshot["6. ShowcaseJsonContext Native AOT Snapshot + ResilienceMeter"]
```

---

## 2. Ingress to Persistence & AOT Snapshot Flow
1. **Presentation & Tracing**: `ResilienceActivitySource.StartExecutionActivity` opens a trace span carrying `TenantId` and `CorrelationId`.
2. **Mediator Struct Behavior**: `ResiliencePipelineBehavior<CheckoutOrderCommand, Result<CheckoutReceipt>>` intercepts `IResilientRequest` using `StructContinuation<T>` (`INext<T>`).
3. **Resilience Strategies**: Rate Limiter -> Timeout (`5s`) -> `AddResultRetry` -> Circuit Breaker.
4. **Application Handler**: Opens a fresh transactional Unit of Work per retry attempt, preserves `IdempotencyKey`, and returns `Result<CheckoutReceipt>`.
5. **Native AOT Snapshot & Metrics**: Serializes `ShowcaseCheckoutSnapshotDto` via `ShowcaseJsonContext.Default.ShowcaseCheckoutSnapshotDto` and records `ResilienceMeter.RecordExecution`.
