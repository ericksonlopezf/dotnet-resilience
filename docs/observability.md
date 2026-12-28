# Observability & OpenTelemetry

## Overview

`EricksonLopez.Resilience.OpenTelemetry` provides low-overhead, cardinality-bounded telemetry instrumentation using standard .NET BCL `Meter` and `ActivitySource` APIs (`Version = "3.0.0"`). When no `MeterListener` or `ActivityListener` is attached, all recording paths short-circuit immediately without tag allocation or regex normalization.

## Metrics Catalog

Meter Name: `EricksonLopez.Resilience` (`3.0.0`)

| Metric Name | Instrument Type | Unit | Description | Semantic Tags |
|---|---|---|---|---|
| `resilience.execution.duration` | Histogram | `ms` | Total elapsed duration of resilient executions via `IResilienceExecutor`. | `resilience.policy`, `resilience.operation` *(opt-out)*, `resilience.status` (`success`/`failure`), `resilience.tenant_id` *(opt-in)* |
| `resilience.retry.attempts` | Counter | `{attempt}` | Number of retry attempts executed (requires `.WithTelemetry()` on `RetryStrategyOptions`). | `resilience.policy`, `resilience.operation` *(opt-out)*, `resilience.attempt`, `resilience.tenant_id` *(opt-in)* |
| `resilience.circuit_breaker.state_changes` | Counter | `{transition}` | Count of circuit breaker state transitions (requires `.WithTelemetry()` on `CircuitBreakerStrategyOptions`). | `resilience.policy`, `resilience.circuit.state`, `resilience.tenant_id` *(opt-in)* |
| `resilience.timeout.rejections` | Counter | `{rejection}` | Count of operations cancelled by timeout limit (requires `.WithTelemetry()` on `TimeoutStrategyOptions`). | `resilience.policy`, `resilience.operation` *(opt-out)*, `resilience.tenant_id` *(opt-in)* |
| `resilience.rate_limiter.rejections` | Counter | `{rejection}` | Count of operations rejected by rate or concurrency limits. | `resilience.policy`, `resilience.operation` *(opt-out)*, `resilience.tenant_id` *(opt-in)* |
| `resilience.circuit_breaker.rejections` | Counter | `{rejection}` | Count of operations fast-rejected by an open or isolated circuit breaker. | `resilience.policy`, `resilience.operation` *(opt-out)*, `resilience.tenant_id` *(opt-in)* |

> **Cardinality Guardrails**: `ResilienceMeter.IncludeTenantIdTag` defaults to `false` to prevent multi-tenant time-series explosion, and `ResilienceMeter.NormalizeOperationName` replaces GUIDs with `{guid}`, numeric route segments with `{id}`, strips query strings, and truncates to `MaxOperationNameLength` (`64`).

---

## Distributed Tracing Spans & Credential Redaction

ActivitySource Name: `EricksonLopez.Resilience` (`3.0.0`)

Spans are created with operation name `Resilience.Execute` (`ActivityKind.Internal`) containing:
- `resilience.policy`: Logical policy identifier
- `resilience.operation`: Logical operation name
- `resilience.tenant_id`: Multi-tenant identifier (when present on `ResilienceContext`)
- `resilience.correlation_id`: Distributed correlation identifier (when present on `ResilienceContext`)

Unhandled exceptions are recorded as `"exception"` `ActivityEvent` records through `ResilienceActivitySource.RecordException`, which redacts Bearer/Basic/Digest/SharedKey headers, URL userinfo credentials (`https://user:pass@host`), JSON and key-value secrets (`password`, `apiKey`, `token`, `AccountKey`, `SharedAccessKey`), and query-string tokens before exporting to tracing backends. `ResilienceActivitySource.EnrichWithPayload` defaults to `false` and sanitizes payloads via `SanitizeString` when explicitly enabled.

---

## OpenTelemetry Collector Setup

```csharp
using OpenTelemetry.Metrics;
using OpenTelemetry.Trace;

builder.Services.AddOpenTelemetry()
    .WithMetrics(metrics =>
    {
        metrics.AddMeter("EricksonLopez.Resilience");
    })
    .WithTracing(tracing =>
    {
        tracing.AddSource("EricksonLopez.Resilience");
    });
```
