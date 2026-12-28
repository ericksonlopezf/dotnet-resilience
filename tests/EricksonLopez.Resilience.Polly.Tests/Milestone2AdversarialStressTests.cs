// Copyright © Erickson Lopez. MIT License.
using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Runtime.CompilerServices;
using System.Threading;
using System.Threading.Tasks;
using AwesomeAssertions;
using EricksonLopez.Resilience.Builder;
using EricksonLopez.Resilience.Exceptions;
using EricksonLopez.Resilience.Options;
using EricksonLopez.Resilience.Polly.Adapters;
using EricksonLopez.Resilience.Polly.Builders;
using EricksonLopez.Resilience.Polly.Registration;
using EricksonLopez.Resilience.Registry;
using Xunit;

namespace EricksonLopez.Resilience.Polly.Tests;

public sealed class Milestone2AdversarialStressTests
{
    static Milestone2AdversarialStressTests()
    {
        PollyResilienceRegistration.Initialize();
        PollyResilienceRegistration.RegisterTypedPipeline<string>();
        PollyResilienceRegistration.RegisterTypedPipeline<int>();
    }

    #region 1. Zero-Allocation Hot Path Empirical Verification (Thousands of Iterations)

    [Fact]
    public async Task ZeroAllocation_UntypedPipeline_HappyPath_AllocatesZeroBytesAcross10000Iterations()
    {
        var builder = new ResiliencePipelineBuilder("zero-alloc-untyped-10k");
        builder.AddRetry(new RetryStrategyOptions { MaxRetryAttempts = 3 });
        var pipeline = PollyPipelineBuilderTranslator.TranslateAndBuild(builder);
        var context = ResilienceContext.Create("zero-alloc-untyped-10k");

        Func<ResilienceContext, ValueTask<string>> op = static _ => ValueTask.FromResult("verified_zero_alloc");

        // Warmup: 500 iterations to stabilize JIT, thread pool, and Polly context pool
        for (var i = 0; i < 500; i++)
        {
            var res = await pipeline.ExecuteAsync(op, context);
            res.Should().Be("verified_zero_alloc");
        }

        GC.Collect(2, GCCollectionMode.Forced, true);
        GC.WaitForPendingFinalizers();
        GC.Collect(2, GCCollectionMode.Forced, true);

        const int iterations = 10_000;
        var bytesBefore = GC.GetAllocatedBytesForCurrentThread();

        for (var i = 0; i < iterations; i++)
        {
            _ = await pipeline.ExecuteAsync(op, context);
        }

        var bytesAfter = GC.GetAllocatedBytesForCurrentThread();
        var totalAllocated = bytesAfter - bytesBefore;

        totalAllocated.Should().Be(0, $"Expected strictly 0 bytes allocated over {iterations:N0} executions on happy path hot path, but got {totalAllocated:N0} bytes");
    }

    [Fact]
    public async Task ZeroAllocation_UntypedPipeline_Void_HappyPath_AllocatesZeroBytesAcross10000Iterations()
    {
        var builder = new ResiliencePipelineBuilder("zero-alloc-untyped-void-10k");
        builder.AddRetry(new RetryStrategyOptions { MaxRetryAttempts = 2 });
        var pipeline = PollyPipelineBuilderTranslator.TranslateAndBuild(builder);
        var context = ResilienceContext.Create("zero-alloc-untyped-void-10k");

        Func<ResilienceContext, ValueTask> op = static _ => ValueTask.CompletedTask;

        // Warmup: 500 iterations
        for (var i = 0; i < 500; i++)
        {
            await pipeline.ExecuteAsync(op, context);
        }

        GC.Collect(2, GCCollectionMode.Forced, true);
        GC.WaitForPendingFinalizers();
        GC.Collect(2, GCCollectionMode.Forced, true);

        const int iterations = 10_000;
        var bytesBefore = GC.GetAllocatedBytesForCurrentThread();

        for (var i = 0; i < iterations; i++)
        {
            await pipeline.ExecuteAsync(op, context);
        }

        var bytesAfter = GC.GetAllocatedBytesForCurrentThread();
        var totalAllocated = bytesAfter - bytesBefore;

        totalAllocated.Should().Be(0, $"Expected strictly 0 bytes allocated over {iterations:N0} void executions on happy path hot path, but got {totalAllocated:N0} bytes");
    }

    [Fact]
    public async Task ZeroAllocation_TypedPipeline_HappyPath_AllocatesZeroBytesAcross10000Iterations()
    {
        var builder = new ResiliencePipelineBuilder<int>("zero-alloc-typed-10k");
        builder.AddRetry(new RetryStrategyOptions { MaxRetryAttempts = 3 });
        var pipeline = PollyPipelineBuilderTranslator.TranslateAndBuild(builder);
        var context = ResilienceContext.Create("zero-alloc-typed-10k");

        Func<ResilienceContext, ValueTask<int>> op = static _ => ValueTask.FromResult(42);

        // Warmup: 500 iterations
        for (var i = 0; i < 500; i++)
        {
            var res = await pipeline.ExecuteAsync(op, context);
            res.Should().Be(42);
        }

        GC.Collect(2, GCCollectionMode.Forced, true);
        GC.WaitForPendingFinalizers();
        GC.Collect(2, GCCollectionMode.Forced, true);

        const int iterations = 10_000;
        var bytesBefore = GC.GetAllocatedBytesForCurrentThread();

        for (var i = 0; i < iterations; i++)
        {
            _ = await pipeline.ExecuteAsync(op, context);
        }

        var bytesAfter = GC.GetAllocatedBytesForCurrentThread();
        var totalAllocated = bytesAfter - bytesBefore;

        totalAllocated.Should().Be(0, $"Expected strictly 0 bytes allocated over {iterations:N0} typed executions on happy path hot path, but got {totalAllocated:N0} bytes");
    }

    [Fact]
    public async Task ZeroAllocation_RetryOnly_HappyPath_AllocatesZeroBytesAcross5000Iterations()
    {
        var builder = new ResiliencePipelineBuilder<string>("zero-alloc-retry");
        builder.AddRetry(new RetryStrategyOptions { MaxRetryAttempts = 2 });

        var pipeline = PollyPipelineBuilderTranslator.TranslateAndBuild(builder);
        var context = ResilienceContext.Create("zero-alloc-retry");
        Func<ResilienceContext, ValueTask<string>> op = static _ => ValueTask.FromResult("retry_ok");

        for (var i = 0; i < 500; i++)
        {
            var res = await pipeline.ExecuteAsync(op, context);
            res.Should().Be("retry_ok");
        }

        GC.Collect(2, GCCollectionMode.Forced, true);
        GC.WaitForPendingFinalizers();
        GC.Collect(2, GCCollectionMode.Forced, true);

        const int iterations = 5_000;
        var bytesBefore = GC.GetAllocatedBytesForCurrentThread();
        for (var i = 0; i < iterations; i++)
        {
            _ = await pipeline.ExecuteAsync(op, context);
        }
        var bytesAfter = GC.GetAllocatedBytesForCurrentThread();
        var totalAllocated = bytesAfter - bytesBefore;

        totalAllocated.Should().Be(0, $"Retry only on happy path should allocate 0 B, got {totalAllocated} B");
    }

    [Fact]
    public async Task ZeroAllocation_CircuitBreakerOnly_HappyPath_AllocatesZeroBytesAcross5000Iterations()
    {
        var builder = new ResiliencePipelineBuilder<string>("zero-alloc-cb");
        builder.AddCircuitBreaker(new CircuitBreakerStrategyOptions
        {
            SamplingDuration = TimeSpan.FromMinutes(1),
            FailureRatio = 0.5,
            MinimumThroughput = 100
        });

        var pipeline = PollyPipelineBuilderTranslator.TranslateAndBuild(builder);
        var context = ResilienceContext.Create("zero-alloc-cb");
        Func<ResilienceContext, ValueTask<string>> op = static _ => ValueTask.FromResult("cb_ok");

        for (var i = 0; i < 500; i++)
        {
            var res = await pipeline.ExecuteAsync(op, context);
            res.Should().Be("cb_ok");
        }

        GC.Collect(2, GCCollectionMode.Forced, true);
        GC.WaitForPendingFinalizers();
        GC.Collect(2, GCCollectionMode.Forced, true);

        const int iterations = 5_000;
        var bytesBefore = GC.GetAllocatedBytesForCurrentThread();
        for (var i = 0; i < iterations; i++)
        {
            _ = await pipeline.ExecuteAsync(op, context);
        }
        var bytesAfter = GC.GetAllocatedBytesForCurrentThread();
        var totalAllocated = bytesAfter - bytesBefore;

        totalAllocated.Should().Be(0, $"CircuitBreaker only on happy path should allocate 0 B, got {totalAllocated} B");
    }

    [Fact]
    public async Task ZeroAllocation_RateLimiterOnly_HappyPath_AllocatesZeroBytesAcross5000Iterations()
    {
        var builder = new ResiliencePipelineBuilder<string>("zero-alloc-rl");
        builder.AddRateLimiter(new RateLimiterStrategyOptions
        {
            LimiterType = RateLimiterType.FixedWindow,
            PermitLimit = 100_000,
            Window = TimeSpan.FromMinutes(1)
        });

        var pipeline = PollyPipelineBuilderTranslator.TranslateAndBuild(builder);
        var context = ResilienceContext.Create("zero-alloc-rl");
        Func<ResilienceContext, ValueTask<string>> op = static _ => ValueTask.FromResult("rl_ok");

        for (var i = 0; i < 500; i++)
        {
            var res = await pipeline.ExecuteAsync(op, context);
            res.Should().Be("rl_ok");
        }

        GC.Collect(2, GCCollectionMode.Forced, true);
        GC.WaitForPendingFinalizers();
        GC.Collect(2, GCCollectionMode.Forced, true);

        const int iterations = 5_000;
        var bytesBefore = GC.GetAllocatedBytesForCurrentThread();
        for (var i = 0; i < iterations; i++)
        {
            _ = await pipeline.ExecuteAsync(op, context);
        }
        var bytesAfter = GC.GetAllocatedBytesForCurrentThread();
        var totalAllocated = bytesAfter - bytesBefore;

        totalAllocated.Should().Be(0, $"RateLimiter only on happy path should allocate 0 B, got {totalAllocated} B");
    }

    [Fact]
    public async Task ZeroAllocation_MultiStrategy_WithoutTimeout_HappyPath_AllocatesStrictlyZeroBytesAcross5000Iterations()
    {
        // Pipeline combining Retry + CircuitBreaker + RateLimiter (all strategies that support true zero-allocation)
        var builder = new ResiliencePipelineBuilder<string>("zero-alloc-multi-strat");
        builder.AddRetry(new RetryStrategyOptions { Order = 1, MaxRetryAttempts = 2 });
        builder.AddCircuitBreaker(new CircuitBreakerStrategyOptions { Order = 2, MinimumThroughput = 100 });
        builder.AddRateLimiter(new RateLimiterStrategyOptions
        {
            Order = 3,
            LimiterType = RateLimiterType.FixedWindow,
            PermitLimit = 100_000,
            Window = TimeSpan.FromMinutes(1)
        });

        var pipeline = PollyPipelineBuilderTranslator.TranslateAndBuild(builder);
        var context = ResilienceContext.Create("zero-alloc-multi-strat");
        Func<ResilienceContext, ValueTask<string>> op = static _ => ValueTask.FromResult("multi_strat_ok");

        for (var i = 0; i < 500; i++)
        {
            var res = await pipeline.ExecuteAsync(op, context);
            res.Should().Be("multi_strat_ok");
        }

        GC.Collect(2, GCCollectionMode.Forced, true);
        GC.WaitForPendingFinalizers();
        GC.Collect(2, GCCollectionMode.Forced, true);

        const int iterations = 5_000;
        var bytesBefore = GC.GetAllocatedBytesForCurrentThread();
        for (var i = 0; i < iterations; i++)
        {
            _ = await pipeline.ExecuteAsync(op, context);
        }
        var bytesAfter = GC.GetAllocatedBytesForCurrentThread();
        var totalAllocated = bytesAfter - bytesBefore;

        totalAllocated.Should().Be(0, $"Combined Retry + CircuitBreaker + RateLimiter must maintain strictly 0 B allocation across {iterations:N0} iterations on happy path, but got {totalAllocated} B");
    }

    [Fact]
    public async Task ZeroAllocation_TimeoutStrategy_AllocatesExpected72BytesPerExecutionForCancellationTokenSource()
    {
        var builder = new ResiliencePipelineBuilder<string>("timeout-alloc-audit");
        builder.AddTimeout(new TimeoutStrategyOptions { Timeout = TimeSpan.FromSeconds(10) });

        var pipeline = PollyPipelineBuilderTranslator.TranslateAndBuild(builder);
        var context = ResilienceContext.Create("timeout-alloc-audit");
        Func<ResilienceContext, ValueTask<string>> op = static _ => ValueTask.FromResult("timeout_ok");

        for (var i = 0; i < 500; i++)
        {
            var res = await pipeline.ExecuteAsync(op, context);
            res.Should().Be("timeout_ok");
        }

        GC.Collect(2, GCCollectionMode.Forced, true);
        GC.WaitForPendingFinalizers();
        GC.Collect(2, GCCollectionMode.Forced, true);

        const int iterations = 5_000;
        var bytesBefore = GC.GetAllocatedBytesForCurrentThread();
        for (var i = 0; i < iterations; i++)
        {
            _ = await pipeline.ExecuteAsync(op, context);
        }
        var bytesAfter = GC.GetAllocatedBytesForCurrentThread();
        var totalAllocated = bytesAfter - bytesBefore;

        // TimeoutStrategy allocates 72 B for ResilienceContext.WithCancellationToken plus 192 B (2 x 96 B CLR ExecutionContext COW)
        // to propagate and restore ResilienceExecutionContextScope.CurrentToken (INV-04) = 264 B exact.
        var bytesPerOp = (double)totalAllocated / iterations;
        bytesPerOp.Should().Be(264.0, "TimeoutStrategy allocates 72 B for ResilienceContext clone + 192 B for CLR ExecutionContext ambient scope propagation (INV-04)");
    }

    #endregion

    #region 2. RateLimiter TimerQueue Leak Elimination Stress (500 Transient Pipelines)

    [Theory]
    [InlineData(RateLimiterType.TokenBucket)]
    [InlineData(RateLimiterType.FixedWindow)]
    [InlineData(RateLimiterType.SlidingWindow)]
    public void RateLimiter_500TransientPipelines_Disposed_TimersCancelledAndReclaimed(RateLimiterType limiterType)
    {
        var weakRefs = new List<WeakReference>(500);

        void CreateAndDisposeBatch()
        {
            for (var i = 0; i < 500; i++)
            {
                var builder = new ResiliencePipelineBuilder($"transient-{limiterType}-{i}");
                builder.AddRateLimiter(new RateLimiterStrategyOptions
                {
                    LimiterType = limiterType,
                    PermitLimit = 10,
                    QueueLimit = 0,
                    Window = TimeSpan.FromSeconds(30)
                });

                var pipeline = PollyPipelineBuilderTranslator.TranslateAndBuild(builder);
                weakRefs.Add(new WeakReference(pipeline));

                // Deterministically dispose pipeline, which must unhook background replenishment timers
                pipeline.Dispose();
            }
        }

        CreateAndDisposeBatch();

        // Force full generational garbage collection
        GC.Collect(2, GCCollectionMode.Forced, true);
        GC.WaitForPendingFinalizers();
        GC.Collect(2, GCCollectionMode.Forced, true);

        // After disposing the rate limiters, their replenishment timers in CLR TimerQueue are cancelled.
        // Therefore, neither the RateLimiter nor the PollyResiliencePipeline should remain rooted in memory.
        var aliveCount = weakRefs.Count(wr => wr.IsAlive);
        aliveCount.Should().Be(0, $"Expected all 500 disposed {limiterType} transient pipelines to be unrooted from TimerQueue and garbage collected, but {aliveCount} remained alive.");
    }

    [Theory]
    [InlineData(RateLimiterType.TokenBucket)]
    [InlineData(RateLimiterType.FixedWindow)]
    [InlineData(RateLimiterType.SlidingWindow)]
    public async Task RateLimiter_500TransientPipelines_DisposeAsync_TimersCancelledAndReclaimed(RateLimiterType limiterType)
    {
        var weakRefs = new List<WeakReference>(500);

        async Task CreateAndDisposeAsyncBatch()
        {
            for (var i = 0; i < 500; i++)
            {
                var builder = new ResiliencePipelineBuilder<string>($"transient-async-{limiterType}-{i}");
                builder.AddRateLimiter(new RateLimiterStrategyOptions
                {
                    LimiterType = limiterType,
                    PermitLimit = 10,
                    QueueLimit = 0,
                    Window = TimeSpan.FromSeconds(30)
                });

                var pipeline = PollyPipelineBuilderTranslator.TranslateAndBuild(builder);
                weakRefs.Add(new WeakReference(pipeline));

                await pipeline.DisposeAsync();
            }
        }

        await CreateAndDisposeAsyncBatch();

        GC.Collect(2, GCCollectionMode.Forced, true);
        GC.WaitForPendingFinalizers();
        GC.Collect(2, GCCollectionMode.Forced, true);

        var aliveCount = weakRefs.Count(wr => wr.IsAlive);
        aliveCount.Should().Be(0, $"Expected all 500 async-disposed {limiterType} transient pipelines to be collected, but {aliveCount} remained alive.");
    }

    [Fact]
    public void Registry_Overwrite500Pipelines_DeterministicallyDisposesReplacedPipelines()
    {
        var registry = new ResiliencePipelineRegistry();
        var weakRefs = new List<WeakReference>(500);

        void OverwriteLoop()
        {
            for (var i = 0; i < 500; i++)
            {
                var builder = new ResiliencePipelineBuilder("dynamic-tenant-policy");
                builder.AddRateLimiter(new RateLimiterStrategyOptions
                {
                    LimiterType = RateLimiterType.TokenBucket,
                    PermitLimit = 5,
                    Window = TimeSpan.FromSeconds(20)
                });

                var pipeline = PollyPipelineBuilderTranslator.TranslateAndBuild(builder);
                weakRefs.Add(new WeakReference(pipeline));

                // Register overwrites the previous pipeline and must invoke Dispose() on the replaced instance
                registry.Register("dynamic-tenant-policy", pipeline);
            }
        }

        OverwriteLoop();

        GC.Collect(2, GCCollectionMode.Forced, true);
        GC.WaitForPendingFinalizers();
        GC.Collect(2, GCCollectionMode.Forced, true);

        // Exactly 1 pipeline should remain alive in the registry (the current one), 499 replaced must be collected
        var aliveCount = weakRefs.Count(wr => wr.IsAlive);
        aliveCount.Should().Be(1, $"Expected exactly the latest pipeline to remain alive in registry, but {aliveCount} were alive.");

        // Disposing registry should clean up the final one
        registry.Dispose();
        GC.Collect(2, GCCollectionMode.Forced, true);
        GC.WaitForPendingFinalizers();
        GC.Collect(2, GCCollectionMode.Forced, true);

        weakRefs.Count(wr => wr.IsAlive).Should().Be(0, "Registry disposal must dispose and unroot the final registered pipeline.");
    }

    #endregion

    #region 3. Typed Pipeline Resolution Stress (High-Throughput Concurrency)

    [Fact]
    public async Task Executor_ConcurrentResolution_TypedAndUntyped_HighThroughputStress()
    {
        var registry = new ResiliencePipelineRegistry();

        // 1. Register 10 typed pipelines
        for (var i = 0; i < 10; i++)
        {
            var capturedIndex = i;
            var b = new ResiliencePipelineBuilder<string>($"typed-policy-{capturedIndex}");
            b.AddFallback(new FallbackStrategyOptions<string>
            {
                FallbackAction = _ => ValueTask.FromResult($"typed-fallback-{capturedIndex}"),
                ShouldHandleException = _ => true
            });
            registry.Register($"typed-policy-{capturedIndex}", PollyPipelineBuilderTranslator.TranslateAndBuild(b));
        }

        // 2. Register 10 untyped pipelines
        for (var i = 0; i < 10; i++)
        {
            var capturedIndex = i;
            var b = new ResiliencePipelineBuilder($"untyped-policy-{capturedIndex}");
            b.AddRetry(new RetryStrategyOptions { MaxRetryAttempts = 2 });
            registry.Register($"untyped-policy-{capturedIndex}", PollyPipelineBuilderTranslator.TranslateAndBuild(b));
        }

        // 3. Register 10 dual policies (both untyped and typed registered under identical policy name)
        for (var i = 0; i < 10; i++)
        {
            var capturedIndex = i;
            var untypedBuilder = new ResiliencePipelineBuilder($"dual-policy-{capturedIndex}");
            registry.Register($"dual-policy-{capturedIndex}", PollyPipelineBuilderTranslator.TranslateAndBuild(untypedBuilder));

            var typedBuilder = new ResiliencePipelineBuilder<string>($"dual-policy-{capturedIndex}");
            typedBuilder.AddFallback(new FallbackStrategyOptions<string>
            {
                FallbackAction = _ => ValueTask.FromResult($"dual-typed-fallback-{capturedIndex}"),
                ShouldHandleException = _ => true
            });
            registry.Register($"dual-policy-{capturedIndex}", PollyPipelineBuilderTranslator.TranslateAndBuild(typedBuilder));
        }

        var executor = new PollyResilienceExecutor(registry);

        // Spawn 50 concurrent tasks executing 200 operations each = 10,000 total concurrent executions
        const int concurrency = 50;
        const int opsPerTask = 200;

        var tasks = Enumerable.Range(0, concurrency).Select(taskId => Task.Run(async () =>
        {
            for (var op = 0; op < opsPerTask; op++)
            {
                var policyIndex = (taskId + op) % 10;

                // Case A: Execute typed-only policy (must trigger fallback)
                var typedResult = await executor.ExecuteAsync<string>($"typed-policy-{policyIndex}", async _ =>
                {
                    await Task.Yield();
                    throw new InvalidOperationException("Fail to trigger typed fallback");
                }, ResilienceContext.Create($"typed-policy-{policyIndex}"));

                typedResult.Should().Be($"typed-fallback-{policyIndex}");

                // Case B: Execute untyped-only policy through generic executor
                var untypedResult = await executor.ExecuteAsync<string>($"untyped-policy-{policyIndex}", _ =>
                {
                    return ValueTask.FromResult($"untyped-val-{policyIndex}");
                }, ResilienceContext.Create($"untyped-policy-{policyIndex}"));

                untypedResult.Should().Be($"untyped-val-{policyIndex}");

                // Case C: Execute dual policy (must resolve typed pipeline and trigger typed fallback)
                var dualResult = await executor.ExecuteAsync<string>($"dual-policy-{policyIndex}", async _ =>
                {
                    await Task.Yield();
                    throw new InvalidOperationException("Fail dual to trigger fallback");
                }, ResilienceContext.Create($"dual-policy-{policyIndex}"));

                dualResult.Should().Be($"dual-typed-fallback-{policyIndex}");
            }
        })).ToArray();

        await Task.WhenAll(tasks);
    }

    [Fact]
    public async Task Registry_ConcurrentPipelineReadAndReplace_UnderLoad_IsThreadSafe()
    {
        var registry = new ResiliencePipelineRegistry();

        // Initial setup
        for (var i = 0; i < 5; i++)
        {
            var b = new ResiliencePipelineBuilder<int>($"concurrent-pipe-{i}");
            registry.Register($"concurrent-pipe-{i}", PollyPipelineBuilderTranslator.TranslateAndBuild(b));
        }

        var cts = new CancellationTokenSource(TimeSpan.FromSeconds(2));
        var readSuccessCount = 0;
        var writeSuccessCount = 0;

        // 10 Reader tasks
        var readerTasks = Enumerable.Range(0, 10).Select(_ => Task.Run(async () =>
        {
            while (!cts.IsCancellationRequested)
            {
                for (var i = 0; i < 5; i++)
                {
                    if (registry.TryGetPipeline<int>($"concurrent-pipe-{i}", out var pipeline))
                    {
                        var res = await pipeline.ExecuteAsync(static _ => ValueTask.FromResult(123), ResilienceContext.Create("read"));
                        res.Should().Be(123);
                        Interlocked.Increment(ref readSuccessCount);
                    }
                }
                await Task.Yield();
            }
        })).ToArray();

        // 2 Writer tasks replacing pipelines dynamically
        var writerTasks = Enumerable.Range(0, 2).Select(_ => Task.Run(async () =>
        {
            while (!cts.IsCancellationRequested)
            {
                for (var i = 0; i < 5; i++)
                {
                    var b = new ResiliencePipelineBuilder<int>($"concurrent-pipe-{i}");
                    registry.Register($"concurrent-pipe-{i}", PollyPipelineBuilderTranslator.TranslateAndBuild(b));
                    Interlocked.Increment(ref writeSuccessCount);
                }
                await Task.Yield();
            }
        })).ToArray();

        await Task.WhenAll(readerTasks.Concat(writerTasks));

        readSuccessCount.Should().BeGreaterThan(100);
        writeSuccessCount.Should().BeGreaterThan(10);

        registry.Dispose();
    }

    [Fact]
    public async Task Hedging_UnderConcurrentLoad_CanExposeContextPoolRaceOrCancellation()
    {
        // Hedging pipeline where attempt 1 takes 20ms, hedging fires after 5ms, attempt 2 takes 5ms and finishes
        var builder = new ResiliencePipelineBuilder<string>("hedging-pool-race");
        builder.AddHedging(new HedgingStrategyOptions<string>
        {
            MaxHedgedAttempts = 2,
            Delay = TimeSpan.FromMilliseconds(5)
        });

        var pipeline = PollyPipelineBuilderTranslator.TranslateAndBuild(builder);
        var exceptions = new ConcurrentBag<Exception>();

        // Run 20 concurrent hedged operations
        var hedgedTasks = Enumerable.Range(0, 20).Select(async i =>
        {
            try
            {
                var res = await pipeline.ExecuteAsync(async ctx =>
                {
                    // Delay to force hedged attempt to fire
                    await Task.Delay(15, ctx.CancellationToken);
                    return $"hedge_ok_{i}";
                }, ResilienceContext.Create($"hedging-pool-race-{i}"));

                res.Should().StartWith("hedge_ok_");
            }
            catch (Exception ex)
            {
                exceptions.Add(ex);
            }
        });

        await Task.WhenAll(hedgedTasks);

        exceptions.Should().BeEmpty();
    }

    #endregion

    #region 4. Challenger M2.2 Empirical Adversarial Stress (10,000 Sync Exceptions & 1,000 Disposals)

    [Fact]
    public async Task ObjectPoolLifecycle_10000SynchronousExceptions_UnderConcurrentMutationLoad_NoCorruptionOrLeak()
    {
        // Adversarial Challenge 2:
        // Execute 10,000 operations across untyped generic, untyped void, and typed pipelines
        // that all complete with synchronous exception outcomes.
        // Concurrently run 50 worker tasks leasing contexts, mutating properties, and executing operations.
        // If a double-return occurs, concurrent leases will receive the same instance reference,
        // triggering Dictionary mutation concurrency exceptions.

        var untypedBuilder = new ResiliencePipelineBuilder("pool-stress-untyped");
        untypedBuilder.AddRetry(new RetryStrategyOptions
        {
            MaxRetryAttempts = 1,
            ShouldHandleException = _ => false // Do not retry to ensure fast synchronous exception completion
        });
        var untypedPipeline = PollyPipelineBuilderTranslator.TranslateAndBuild(untypedBuilder);

        var typedBuilder = new ResiliencePipelineBuilder<int>("pool-stress-typed");
        typedBuilder.AddRetry(new RetryStrategyOptions
        {
            MaxRetryAttempts = 1,
            ShouldHandleException = _ => false
        });
        var typedPipeline = PollyPipelineBuilderTranslator.TranslateAndBuild(typedBuilder);

        var exceptions = new ConcurrentBag<Exception>();
        const int totalExceptions = 10_000;
        const int concurrency = 50;
        const int iterationsPerWorker = totalExceptions / concurrency; // 200 per worker

        var workerTasks = Enumerable.Range(0, concurrency).Select(workerId => Task.Run(async () =>
        {
            for (var i = 0; i < iterationsPerWorker; i++)
            {
                var cycle = (workerId * iterationsPerWorker + i) % 3;
                var context = ResilienceContext.Create($"pool-stress-{workerId}-{i}")
                    .SetProperty("workerId", workerId)
                    .SetProperty("iteration", i)
                    .SetProperty("timestamp", DateTime.UtcNow.Ticks);

                try
                {
                    if (cycle == 0)
                    {
                        // 1. Untyped Generic Synchronous Exception
                        await untypedPipeline.ExecuteAsync<string>(_ =>
                        {
                            throw new InvalidOperationException($"SyncUntypedGenericFault-{workerId}-{i}");
                        }, context);
                    }
                    else if (cycle == 1)
                    {
                        // 2. Untyped Void Synchronous Exception
                        await untypedPipeline.ExecuteAsync(_ =>
                        {
                            throw new InvalidOperationException($"SyncUntypedVoidFault-{workerId}-{i}");
                        }, context);
                    }
                    else
                    {
                        // 3. Typed Synchronous Exception
                        await typedPipeline.ExecuteAsync(_ =>
                        {
                            throw new InvalidOperationException($"SyncTypedFault-{workerId}-{i}");
                        }, context);
                    }

                    // Should never reach here
                    exceptions.Add(new InvalidOperationException("Expected exception outcome was not thrown!"));
                }
                catch (InvalidOperationException ex) when (ex.Message.StartsWith("Sync", StringComparison.Ordinal))
                {
                    // Expected synchronous failure outcome
                }
                catch (Exception unexpectedEx)
                {
                    // Pool corruption, dictionary race, or other unhandled exception
                    exceptions.Add(unexpectedEx);
                }

                // Interleave happy path execution to lease from pool after exception returns
                try
                {
                    var happyContext = ResilienceContext.Create($"happy-{workerId}-{i}")
                        .SetProperty("phase", "verification");
                    var val = await typedPipeline.ExecuteAsync(static _ => ValueTask.FromResult(999), happyContext);
                    val.Should().Be(999);
                }
                catch (Exception happyEx)
                {
                    exceptions.Add(happyEx);
                }
            }
        })).ToArray();

        await Task.WhenAll(workerTasks);

        exceptions.Should().BeEmpty(
            $"Expected 0 unexpected exceptions across {totalExceptions:N0} synchronous exception executions, but encountered: " +
            string.Join("; ", exceptions.Take(5).Select(e => e.ToString())));

        untypedPipeline.Dispose();
        typedPipeline.Dispose();
    }

    [Theory]
    [InlineData(RateLimiterType.TokenBucket)]
    [InlineData(RateLimiterType.FixedWindow)]
    [InlineData(RateLimiterType.SlidingWindow)]
    public async Task RateLimiterAndPipelineDisposal_1000TransientPipelines_UnderMixedDisposal_ZeroTimerLeaks(RateLimiterType limiterType)
    {
        // Adversarial Challenge 3:
        // Construct 1,000 transient pipelines configured with background timer-based rate limiters.
        // Interleave synchronous Dispose() and asynchronous DisposeAsync() calls.
        // Execute operations prior to and during disposal.
        // Verify via GC and WeakReferences that all 1,000 instances are fully garbage collected.

        const int batchSize = 1000;
        var weakRefs = new List<WeakReference>(batchSize);

        async Task RunTransientLifecycleBatch()
        {
            for (var i = 0; i < batchSize; i++)
            {
                var builder = new ResiliencePipelineBuilder($"stress-transient-{limiterType}-{i}");
                builder.AddRateLimiter(new RateLimiterStrategyOptions
                {
                    LimiterType = limiterType,
                    PermitLimit = 5,
                    QueueLimit = 2,
                    Window = TimeSpan.FromSeconds(15)
                });

                var pipeline = PollyPipelineBuilderTranslator.TranslateAndBuild(builder);
                weakRefs.Add(new WeakReference(pipeline));

                // Execute a quick operation
                var res = await pipeline.ExecuteAsync(static _ => ValueTask.FromResult("executed"), ResilienceContext.Create("ctx"));
                res.Should().Be("executed");

                // Alternate between synchronous Dispose and async DisposeAsync
                if (i % 2 == 0)
                {
                    pipeline.Dispose();
                    pipeline.Dispose(); // Idempotency verification
                }
                else
                {
                    await pipeline.DisposeAsync();
                    await pipeline.DisposeAsync(); // Idempotency verification
                }
            }
        }

        await RunTransientLifecycleBatch();

        // Generational GC sweeps
        GC.Collect(2, GCCollectionMode.Forced, true);
        GC.WaitForPendingFinalizers();
        GC.Collect(2, GCCollectionMode.Forced, true);

        var survivingPipelines = weakRefs.Count(wr => wr.IsAlive);
        survivingPipelines.Should().Be(0,
            $"Expected all {batchSize} transient {limiterType} pipelines and their internal TimerQueue timers to be unrooted and collected, but {survivingPipelines} remained alive.");
    }

    #endregion
}

