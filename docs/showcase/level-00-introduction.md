# Level 00: Conceptual Foundations & Ecosystem Invariants

## 1. Overview & Problem Statement
In distributed `.NET 10` systems, network glitches, transient outages, load spikes, and tail-latency spikes are inevitable. Coupling business logic directly to third-party resilience libraries (such as raw Polly v8) pollutes the domain and impedes testing and architectural evolution.

`EricksonLopez.Resilience` enforces a strict Clean Architecture invariant:
- **L4 Infrastructure Isolation**: Polly v8 is strictly an internal infrastructure detail inside `EricksonLopez.Resilience.Polly`.
- **L0 First-Party Abstractions**: Domain and Application layers depend exclusively on `IResilienceExecutor`, `IResiliencePipeline`, `IResiliencePipeline<TResult>`, and `ResilienceContext`.
- **Native Result<T> Integration**: Deterministic classification of `Result<T>` / `Error` outcomes via `ResultRetryClassifier`.
- **100% Native AOT & Trimming**: Zero runtime reflection across context pooling, configuration binders, and Mediator struct continuations.

---

## 2. Resilience Execution Pipeline Flow

```mermaid
flowchart LR
    Request["Incoming Request / Operation"] --> RateLimit["Rate Limiter Strategy"]
    RateLimit --> Timeout["Timeout Strategy"]
    Timeout --> Retry["Retry Strategy with Jitter"]
    Retry --> CircuitBreaker{"Circuit Breaker State"}
    CircuitBreaker -- "Closed" --> TargetService["Target Outbound Service / Database"]
    CircuitBreaker -- "Open" --> FailFast["Fail-Fast CircuitBrokenException / Fallback"]
```

---

## 3. Architectural Comparison (`Level0Conceptual.cs`)

| Dimension | Raw Polly Direct | `EricksonLopez.Resilience` |
|---|---|---|
| **Domain Coupling** | High (third-party package leakage) | Zero (L0 pure abstractions) |
| **Result<T> Evaluation** | Manual / imperative predicates | Native / deterministic (`ResultRetryClassifier`) |
| **Transactions and UoW** | Dirty state risk if scoped outside | Per-attempt transactions |
| **Idempotency** | No unified context | Correlation / tenant keys preserved across retries |
| **Native AOT / Trimming** | Requires careful manual wiring | 100% Trim-Safe & AOT verified |
| **OpenTelemetry** | Scattered configuration | Standard metrics (`ResilienceMeter`) and spans (`ResilienceActivitySource`) |
