# Troubleshooting & Diagnostics — EricksonLopez.Resilience

Diagnostic matrices, common operational symptoms, root-cause analyses, and mitigation steps for `EricksonLopez.Resilience`.

---

## 1. Diagnostic Symptom Resolution Matrix

| Symptom | Probable Cause | Recommended Resolution |
|---|---|---|
| `ResiliencePolicyNotFoundException` | Policy was not registered during `IServiceCollection` startup. | Call `services.AddResiliencePolicy(name, ...)` (or `services.AddResiliencePipeline<TResult>(name, ...)` for typed pipelines) in `Program.cs` and verify the policy name string. |
| Non-retryable validation errors triggering retries | Default exception handler or custom predicate treats all errors as transient. | Use `AddResultRetry()` which evaluates `Error.Retryability` and `Error.Type` automatically. |
| Circuit breaker opens too frequently under normal loads | `MinimumThroughput` is set too low for normal traffic bursts. | Increase `MinimumThroughput` (e.g. 20+) and adjust `SamplingDuration` to at least 30 seconds. |
| Rate limiter throwing `RateLimitRejectedException` immediately | `QueueLimit` is set to 0. | If buffering is desired, set `QueueLimit > 0` on `RateLimiterStrategyOptions`. |
| Excessive allocations in high-throughput benchmarks | Populating custom properties dictionary when not required or allocating heavy closures. | Use `ResilienceContext.Create(policyName)` which maintains an unallocated properties bag until first write; underlying Polly execution contexts are pooled automatically via `PollyContextAdapter`. |

---

## 2. Common Exception & Error Analysis

### `CircuitBrokenException`
- **Cause**: Upstream service or dependency has suffered a cluster of failures exceeding the failure threshold percentage (e.g. 50%) within the sampling window (`Polly.CircuitBreaker.BrokenCircuitException` / `IsolatedCircuitException` translated by `PollyResiliencePipeline`).
- **Remediation**:
  1. Inspect APM tracing (`ResilienceActivitySource`) for the downstream service to determine root cause (e.g. connection pool exhaustion, database deadlocks).
  2. Implement an explicit fallback strategy via `ResiliencePipelineBuilder<TResult>.AddFallback()` returning a cached or degraded domain response while the circuit remains open.

### `ResilienceTimeoutException`
- **Cause**: The delegated execution exceeded the total allotted `TimeSpan` configured on `TimeoutStrategyOptions` (`Polly.Timeout.TimeoutRejectedException` translated by `PollyResiliencePipeline`).
- **Remediation**:
  1. Ensure the delegated asynchronous method honors the `CancellationToken` supplied via `ResilienceContext.CancellationToken` or `ResilienceExecutionContextScope.CurrentToken`.
  2. If the operation performs large batch processing, increase the timeout budget or partition the workload into smaller chunks.

---

## 3. OpenTelemetry Observability

`EricksonLopez.Resilience` publishes diagnostic metrics under the `EricksonLopez.Resilience` meter (`ResilienceMeter.MeterName`):
- `resilience.execution.duration`: Histogram (`ms`) of resilient operation execution duration tagged with status (`success` / `failure`).
- `resilience.retry.attempts`: Counter (`{attempt}`) of retry executions executed per transient failure.
- `resilience.circuit_breaker.state_changes`: Counter (`{transition}`) of circuit breaker transitions (`Closed`, `Open`, `HalfOpen`, `Isolated`).
- `resilience.timeout.rejections`: Counter (`{rejection}`) of operations aborted due to timeout expiration.
- `resilience.rate_limiter.rejections`: Counter (`{rejection}`) of operations rejected due to rate limiting.
- `resilience.circuit_breaker.rejections`: Counter (`{rejection}`) of operations fast-rejected due to an open circuit breaker.
