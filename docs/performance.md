# Performance & Allocation Benchmarks

## Overview

High-throughput systems require that the resilience abstraction adds minimal CPU overhead and predictable heap allocations.

`EricksonLopez.Resilience` achieves this by:
1. Reusing Polly v8's `ResilienceContextPool.Shared` (**0 B** steady-state allocation on non-timeout typed pipelines `PollyResiliencePipeline<TResult>` and `PassthroughResiliencePipeline`).
2. Struct-based `ValueTask` / `ExecutionState` return paths and `Instrument.Enabled` telemetry fast-paths (avoiding `TagList` and regex sanitization when zero listeners are attached).
3. Lock-free `ConcurrentDictionary` lookups in `ResiliencePipelineRegistry`.
4. Zero runtime reflection across strategy translation, `IConfiguration` binding, and `DbException` classification.

---

## Measured BenchmarkDotNet Results

> **Environment:** `.NET 10.0` (`BenchmarkDotNet v0.15.8`, `ShortRun + MemoryDiagnoser`, canonical baseline tracked in [`benchmarks/results/baseline.json`](../benchmarks/results/baseline.json), generated `2026-12-17`).
>
> **Allocation Model (`ADR-020`):** Polly's internal execution context is pooled via `ResilienceContextPool.Shared` (`0 B` on `DirectPollyExecution`). Wrapper paths allocate **`24 B`** (`Retry` / `CircuitBreaker` state dispatch), **`40 B`** (`RateLimiter`), or **`264 B`** (`Timeout(30s)` linked `CancellationTokenSource` + cloned context isolation).

| Benchmark Method | Mean (`baseline.json`) | Gen0 / Allocated | Actual Configured Pipeline |
|---|---:|---:|---|
| `DirectPollyExecution` | **114.25 ns** | **0 B** | Raw Polly v8.9.1 `ResiliencePipeline.Empty` baseline |
| `PermittedExecution` *(RateLimiter)* | **122.34 ns** | **40 B** | Sliding-window rate limiter permit path |
| `EcosystemPipelineExecution` | **143.75 ns** | **264 B** | `AddTimeout(30s)` pipeline (linked `CancellationTokenSource`) |
| `SuccessfulPathWithRetryPolicy` | **151.41 ns** | **24 B** | Healthy retry fast-path (`ExecutionState` / Polly) |
| `ClosedCircuitHealthyExecution` | **160.87 ns** | **24 B** | Closed circuit breaker fast-path |
| `ResultResilientExecution` | **184.67 ns** | **264 B** | Typed `Result<int>` `AddTimeout(30s)` pipeline |
| `EcosystemExecutorExecution` | **233.20 ns** | **264 B** | Registry lookup + `AddTimeout(30s)` + 0-listener telemetry fast-path |

---

## Running Benchmarks

To execute the benchmark suite locally on `.NET 10`:

```bash
dotnet run -c Release --project benchmarks/EricksonLopez.Resilience.Benchmarks/EricksonLopez.Resilience.Benchmarks.csproj -- --filter "*"
```
