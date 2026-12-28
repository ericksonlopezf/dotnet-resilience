# Best Practices — EricksonLopez.Resilience

This guide establishes the architectural invariants and operational best practices for deploying **EricksonLopez.Resilience** in high-throughput, mission-critical .NET 10 systems.

---

## 1. Strategy Ordering in Composite Pipelines

When composing multiple resilience strategies inside a single pipeline, strategy order determines how timeouts, retries, circuit breakers, and bulkheads interact.

### Recommended Outer-to-Inner Order

```text
[Outer]  1. Fallback (Typed Pipelines)      -> Catches terminal exhaustion and returns degraded value
         2. Total Timeout                   -> Caps overall wall-clock latency across all retries
         3. Rate Limiter / Bulkhead         -> Sheds excess load before entering retry loops
         4. Retry (Exponential + Jitter)    -> Retries transient faults when the circuit is closed
         5. Circuit Breaker                 -> Fast-fails when downstream dependency is unhealthy
[Inner]  6. Attempt Timeout / Hedging       -> Bounds individual attempt execution latency
```

### Example Configuration

```csharp
builder
    .AddTimeout(TimeSpan.FromSeconds(15))               // 1. Overall operation deadline
    .AddBulkhead(maxConcurrency: 50, maxQueue: 25)      // 2. Concurrency isolation
    .AddResultRetry(opt =>                              // 3. Jittered exponential retry
    {
        opt.MaxRetryAttempts = 3;
        opt.Delay = TimeSpan.FromMilliseconds(100);
        opt.BackoffType = BackoffType.ExponentialWithJitter;
    })
    .AddCircuitBreaker(cb =>                            // 4. Downstream health protection
    {
        cb.FailureRatio = 0.5;
        cb.MinimumThroughput = 20;
        cb.SamplingDuration = TimeSpan.FromSeconds(30);
        cb.BreakDuration = TimeSpan.FromSeconds(15);
    })
    .AddTimeout(TimeSpan.FromSeconds(3));               // 5. Per-attempt timeout
```

---

## 2. Always Use Exponential Backoff with Jitter

Never use `BackoffType.Constant` or unjittered `BackoffType.Exponential` against shared network dependencies or databases. Synchronous retry waves cause **retry storms** (thundering herd) that prevent recovering services from stabilizing.

- **Do**: Use `BackoffType.ExponentialWithJitter` (the default in `AddStandardResilience()` and `AddDatabaseResilience()`).
- **Do**: Bound `MaxDelay` (e.g., `TimeSpan.FromSeconds(5)`) so exponential growth does not exceed caller SLAs.

---

## 3. Functional Error Classification (`Result<T>`) Over Exceptions

In Clean Architecture and DDD, expected operational failures should be modeled via `EricksonLopez.Result` (`Result<T>` and `Error`) rather than throwing exceptions for control flow:

- Use `.AddResultRetry()` instead of raw exception-only retry when your handlers return `Result<T>`.
- Mark transient domain or infrastructure errors explicitly with `ErrorRetryability.Transient` or `ErrorType.Unavailable` / `ErrorType.Infrastructure`.
- Permanent errors (`ErrorType.Validation`, `ErrorType.NotFound`, `ErrorType.Conflict`, `ErrorType.Unauthorized`, `ErrorType.Forbidden`) are classified as `RetryabilityDecision.DoNotRetry` and bypass retry loops immediately.

---

## 4. Transactional Boundaries and Idempotency

Retrying a database or command operation that partially mutated state without rolling back corrupts domain invariants.

1. **Wrap Entire Unit of Work**: Always place the resilience retry boundary *outside* the database transaction scope (for example, wrapping the transaction inside the retried operation or using `ResiliencePipelineBehavior` around a transactional handler) so each retry attempt begins with a fresh, clean transaction.
2. **Enforce Idempotency**: Ensure retried or hedged operations carry an idempotency key or `CorrelationId` via `ResilienceContext`.
3. **Never Speculatively Hedge Non-Idempotent Mutations**: Only apply `AddHedging<TResult>` to idempotent queries or side-effect-free reads.

---

## 5. Native AOT & Zero-Allocation Execution

To preserve zero-reflection Native AOT compatibility (`PublishAot=true`) and minimal GC pressure:

- **Pre-Register Typed Pipelines**: Call `PollyResilienceRegistration.RegisterTypedPipeline<TResult>()` or `services.AddResiliencePipeline<TResult>(...)` at startup so generic pipeline factories are statically rooted for the trimmer.
- **Use `ResilienceExecutionContextScope` for Ambient Cancellation**: When crossing interfaces that cannot accept a `CancellationToken` parameter, use `using var scope = ResilienceExecutionContextScope.SetCurrentToken(ct);` (a stack-allocated `readonly struct`) and read `ResilienceExecutionContextScope.GetCurrentOrDefault()`.
- **Bind Configuration via `ResilienceConfigurationExtensions`**: Use `.BindRetryOptions()`, `.BindCircuitBreakerOptions()`, `.BindTimeoutOptions()`, and `.BindRateLimiterOptions()` instead of reflection-based `ConfigurationBinder.Get<T>()`.

---

## 6. Observability & Cardinality Protection

High-cardinality tags in OpenTelemetry metrics can overwhelm time-series databases (Prometheus, Datadog, OTLP):

- **Normalize Operation Names**: `ResilienceMeter.NormalizeOperationName` automatically strips query strings and replaces GUIDs (`{guid}`) and numeric IDs (`{id}`).
- **Keep `ResilienceMeter.IncludeTenantIdTag = false` by Default**: Only enable tenant-level metric tags when your tenant count is bounded and your metrics backend is sized for the cardinality.
- **Keep `ResilienceActivitySource.EnrichWithPayload = false` in Production**: Never attach raw request/response payloads in production unless scrubbed; rely on `ResilienceActivitySource.DefaultSanitize` and `ResilienceActivitySource.SanitizeString` to redact `Bearer` tokens, passwords, and API keys from exception traces.

---

## 7. Contractual Boundaries & Anti-Patterns (When NOT to Use Resilience)

Resilience mechanisms must obey the Hippocratic principle: **never amplify load, corrupt state, or fabricate transactional success**.

1. **Retry and Hedging Do NOT Provide `Exactly-Once` Semantics**: Every retry or hedged attempt is a potential `at-least-once` execution. If a remote payment gateway or electronic fiscal invoicing endpoint commits on attempt 1 and drops the TCP response before `200 OK` arrives, attempt 2 will execute again. Always propagate an immutable `CorrelationId` / `IdempotencyKey` via `ResilienceContext` and enforce atomic server-side idempotency deduplication (`ADR-004`).
2. **`TimeoutStrategyOptions` Is Cooperative, Not a Thread Abort**: Throwing `ResilienceTimeoutException` unblocks the caller when the time budget expires and signals the linked `CancellationToken` on both `ResilienceContext.CancellationToken` and `ResilienceExecutionContextScope.CurrentToken`. However, .NET cannot forcibly terminate a background task or native syscall that ignores `CancellationToken`; non-cooperative operations continue occupying background resources (including `ConcurrencyLimiter` permits) until they return.
3. **Never Fabricate Financial, Fiscal, or Security Confirmations via `Fallback`**: `FallbackStrategyOptions<TResult>` is strictly for degraded read substitutes (e.g., stale catalog cache, empty recommendations). Never return a synthetic `Result.Success` for payment capture, ledger posting, tax-authority stamping, or `Unauthorized`/`Forbidden` security checks.
4. **Never Retry Inside an Open Database Transaction or After `HttpResponse.HasStarted`**: Always open a fresh `DbContext` / `UnitOfWork` / SQL transaction *inside* the retry delegate so failed attempts roll back and discard dirty entity state. For inbound ASP.NET Core endpoints (`UseResilience()` / `RequireResilience()`), retries automatically abort once `HttpContext.Response.HasStarted` becomes `true` to prevent HTTP response stream corruption.
5. **Never Hedge State-Mutating Writes or CPU-Saturated Cluster Collapses**: Parallel speculative `HedgingStrategyOptions<TResult>` multiplies concurrent load by up to `1 + MaxHedgedAttempts`. Restrict hedging strictly to side-effect-free idempotent reads to shave P99 tail latency, and pair outer `RateLimiter` / `CircuitBreaker` layers to prevent multiplicative retry/hedging storms (`N_total = (1 + R_http) * (1 + R_mediator) * (1 + R_db)`).
