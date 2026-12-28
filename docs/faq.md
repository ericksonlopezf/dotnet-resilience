# Frequently Asked Questions (FAQ) — EricksonLopez.Resilience

Architectural insights, operational design decisions, and common inquiries regarding `EricksonLopez.Resilience`.

---

## 1. Architectural Decisions

### Why does `EricksonLopez.Resilience` encapsulate Polly v8 rather than using it directly?
Clean Architecture and Domain-Driven Design require Domain and Application layers to remain completely decoupled from third-party infrastructure packages. Encapsulating Polly v8 behind enterprise abstractions (`IResilienceExecutor`, `IResiliencePipeline`, `ResilienceContext`) delivers several critical benefits:
1. **API Stability**: Shields domain and application code from third-party major breaking changes.
2. **First-Class Result<T> Integration**: Evaluates domain failure classifications (`Error.Retryability`, `Error.Type`) natively without forcing exceptions.
3. **Deterministic Unit Testing**: Enables direct unit testing via `PassthroughResiliencePipeline` without instantiating Polly pipeline topologies.
4. **Native AOT Certification**: Ensures reflection-free trimming safety and zero-allocation execution paths.

### Can I retry database operations within an active Unit of Work?
Yes, but you must open and commit the database transaction / Unit of Work *inside* the execution delegate passed to `ExecuteAsync`. Never wrap the `ExecuteAsync` invocation inside an outer `using var transaction` block. Retrying an already failed, aborted transaction causes state inconsistency and PostgreSQL serialization errors (e.g. `25P02: current transaction is aborted, commands ignored until end of transaction block`).

### Does `EricksonLopez.Resilience` support Native AOT and Trimming?
Yes, 100%. All assemblies are compiled with `<EnableTrimAnalyzer>true</EnableTrimAnalyzer>` and `<TreatWarningsAsErrors>true</TreatWarningsAsErrors>`. Strategy configuration bindings use source-generated reflection-free static parsing rather than dynamic reflection.

---

## 2. Advanced Strategy Mechanics

### What is the difference between Hedging and Retries?
- **Retry Strategy**: Executes an operation sequentially upon failure, waiting for backoff intervals before the next attempt. Suitable for transient network blips and rate limit recovery.
- **Hedging Strategy**: Spawns concurrent speculative executions in parallel if the initial request exceeds an acceptable latency SLA threshold. Suitable for high-priority read operations against replicated data sources where tail latency (p99) is critical.

### How does the Circuit Breaker avoid false positives during low-volume periods?
The circuit breaker incorporates a `MinimumThroughput` threshold (default: 20 calls per `SamplingDuration`). If an application receives only 2 requests and both fail, the circuit does not trip open because sample size is statistically insignificant. Only when traffic exceeds `MinimumThroughput` does the failure ratio evaluation trigger circuit transitions.
