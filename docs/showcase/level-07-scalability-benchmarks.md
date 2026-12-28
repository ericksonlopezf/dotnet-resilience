# Level 07: Scalability — Zero-Allocation Pooling & High Throughput

## 1. Zero-Allocation Context Pooling
`EricksonLopez.Resilience` minimizes execution overhead through Polly v8 zero-allocation pipeline delegates and `ResilienceContextPool.Shared` object pooling:

- **ValueTask Everywhere**: All pipeline execution paths return `ValueTask` / `ValueTask<TResult>` to avoid task heap allocations on synchronous and cached completions.
- **Context Pooling**: Context instances are recycled via `ResilienceContextPool`, ensuring high-traffic web APIs and message consumers do not trigger garbage collection pressure.

---

## 2. High-Throughput Execution Benchmark Pattern

```csharp
using System.Diagnostics;
using System.Threading.Tasks;
using EricksonLopez.Resilience;

var context = ResilienceContext.Create("high-throughput-policy");
var sw = Stopwatch.StartNew();

const int iterations = 100_000;
for (int i = 0; i < iterations; i++)
{
    await executor.ExecuteAsync(
        "high-throughput-policy",
        async ctx => await ValueTask.FromResult(1),
        context);
}

sw.Stop();
var opsPerSec = iterations / sw.Elapsed.TotalSeconds;
Console.WriteLine($"Throughput: {opsPerSec:N0} operations/second");
```

---

## 3. Comparative Allocation Table

Measured under `BenchmarkDotNet` (`benchmarks/results/baseline.json`):

| Strategy Layer | Allocations (Success Path) | Memory Overhead |
|---|---|---|
| **Passthrough / Empty Polly Baseline** | 0 Bytes | Pooled `Polly.ResilienceContext` (`ResilienceContextPool.Shared`) |
| **Timeout Check (`AddTimeout`)** | 264 Bytes | Linked `CancellationTokenSource` + context isolation |
| **Circuit Breaker (Closed)** | 24 Bytes | Polly pipeline state dispatch |
| **Rate Limiter (Admitted)** | 40 Bytes | `RateLimitLease` wrapper + concurrency check |
| **Retry Strategy (No failure)** | 24 Bytes | Retry pipeline fast-path (`ExecutionState`) |
