# Master Feature & Resilience Strategies Matrix

This document provides a comprehensive technical reference detailing resilience strategies, mathematical backoff models, circuit breaker state machine transitions, and telemetry metrics across the `EricksonLopez.Resilience` ecosystem.

---

## 1. Resilience Strategy Capabilities Matrix

| Strategy | Options Model | Key Parameters | Fail-Open / Fail-Closed | Pooled Low-Allocation Path (`ADR-020`) | Native AOT Compatible |
| :--- | :--- | :--- | :--- | :---: | :---: |
| **Retry** | `RetryStrategyOptions` | `MaxRetryAttempts`, `Delay`, `BackoffType`, `MaxDelay`, `ShouldHandleException`, `ShouldHandleResult`, `OnRetry` | Fail-Closed (throws or returns last failure after max attempts) | Yes (Pooled `Polly.ResilienceContext`) | Yes |
| **Circuit Breaker** | `CircuitBreakerStrategyOptions` | `FailureRatio`, `MinimumThroughput`, `SamplingDuration`, `BreakDuration`, `OnCircuitOpened/Closed/HalfOpened` | Fail-Closed (`CircuitBrokenException`) | Yes (Closed state) | Yes |
| **Rate Limiter** | `RateLimiterStrategyOptions` | `PermitLimit`, `QueueLimit`, `Window`, `LimiterType` (`SlidingWindow` / `FixedWindow` / `Concurrency` / `TokenBucket`), `CustomRateLimiter`, `OnRejected` | Fail-Closed (`RateLimitRejectedException`) | Yes (Available permit) | Yes |
| **Timeout** | `TimeoutStrategyOptions` | `Timeout`, `OnTimeout` | Fail-Closed (`ResilienceTimeoutException`) | Yes (~72 B linked-token `ResilienceContext` snapshot) | Yes |
| **Hedging (Typed)** | `HedgingStrategyOptions<TResult>` | `MaxHedgedAttempts`, `Delay`, `ShouldHandleException`, `ShouldHandleResult`, `HedgedActionGenerator`, `OnHedging` | Fail-Open (first winning replica cancels slower branches) | Yes | Yes |
| **Fallback (Typed)** | `FallbackStrategyOptions<TResult>` | `FallbackAction`, `ShouldHandleException`, `ShouldHandleResult`, `OnFallback` | Fail-Open (returns typed substitute value) | Yes | Yes |

---

## 2. Mathematical Backoff & Jitter Models

| Backoff Type (`BackoffType`) | Calculation Formula ($n \ge 1$) | Variance / Jitter | Use Case |
| :--- | :--- | :--- | :--- |
| **`Constant`** | $T(n) = \text{Delay}$ | None | Periodic polling with deterministic intervals |
| **`Linear`** | $T(n) = \text{Delay} \times n$ | None | Mild transient network recovery |
| **`Exponential`** | $T(n) = \text{Delay} \times 2^{n-1}$ | None | Deterministic exponential backoff without randomization |
| **`ExponentialWithJitter`** | Polly v8 Decorrelated Jitter V2 ($p = 4.0$, scale $= 1/1.4$, bounded by `MaxDelay`) | Continuous p-factor decorrelated jitter around $\text{Delay} \times 2^{n-1}$ | High-scale microservices, breaking synchronized retry storms (anti-thundering-herd) |

---

## 3. Circuit Breaker State Transition Matrix

```mermaid
stateDiagram-v2
    [*] --> Closed
    Closed --> Open : "FailureRatio >= Threshold && Throughput >= MinimumThroughput"
    Open --> HalfOpen : "BreakDuration Elapsed"
    HalfOpen --> Closed : "Trial Probe Execution Succeeded"
    HalfOpen --> Open : "Trial Probe Execution Failed"
```

| Source State | Trigger Condition | Target State | In-Flight Requests |
| :--- | :--- | :--- | :--- |
| **`Closed`** | Failure threshold exceeded within `SamplingDuration` | **`Open`** | Normal execution allowed |
| **`Open`** | `BreakDuration` window expires | **`HalfOpen`** | Fast-fail rejection with `CircuitBrokenException` |
| **`HalfOpen`** | Trial probe execution succeeds | **`Closed`** | Limited probe permit admitted |
| **`HalfOpen`** | Trial probe execution fails | **`Open`** | Reset `BreakDuration` timer |

---

## 4. Framework & Observability Integrations

| Integration | Package | Key Mechanism | Telemetry & Observability |
| :--- | :--- | :--- | :--- |
| **ASP.NET Core & HTTP** | `EricksonLopez.Resilience.AspNetCore` | `ResilienceDelegatingHandler`, `RequireResilience`, `UseResilience`, `AddCircuitBreakerCheck` | Outbound HTTP status retry (`408`/`429`/`5xx`) & inbound endpoint filtering |
| **EricksonLopez.Mediator** | `EricksonLopez.Resilience.Mediator` | `ResiliencePipelineBehavior<TRequest, TResponse>` | CQRS command & query pipeline wrapping via `IResilientRequest` |
| **OpenTelemetry** | `EricksonLopez.Resilience.OpenTelemetry` | `ResilienceMeter`, `ResilienceActivitySource`, `.WithTelemetry()` | Metrics: `resilience.execution.duration`, `resilience.retry.attempts`, `resilience.circuit_breaker.state_changes`, `resilience.timeout.rejections`, `resilience.rate_limiter.rejections`, `resilience.circuit_breaker.rejections` |
| **Polly Engine** | `EricksonLopez.Resilience.Polly` | `PollyPipelineBuilderTranslator`, `PollyResiliencePipeline`, `PollyResilienceExecutor` | Reflection-free compilation to Polly v8.9.1 unified core |
