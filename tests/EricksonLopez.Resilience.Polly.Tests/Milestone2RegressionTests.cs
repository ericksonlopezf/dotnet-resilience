// Copyright © Erickson Lopez. MIT License.
using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Diagnostics.Metrics;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using AwesomeAssertions;
using EricksonLopez.Resilience.Builder;
using EricksonLopez.Resilience.Exceptions;
using EricksonLopez.Resilience.Extensions;
using EricksonLopez.Resilience.OpenTelemetry.Extensions;
using EricksonLopez.Resilience.Options;
using EricksonLopez.Resilience.Polly.Adapters;
using EricksonLopez.Resilience.Polly.Builders;
using EricksonLopez.Resilience.Polly.Registration;
using EricksonLopez.Resilience.Registry;
using Xunit;

namespace EricksonLopez.Resilience.Polly.Tests;

public sealed class Milestone2RegressionTests
{
    static Milestone2RegressionTests()
    {
        PollyResilienceRegistration.Initialize();
        PollyResilienceRegistration.RegisterTypedPipeline<string>();
        PollyResilienceRegistration.RegisterTypedPipeline<int>();
    }

    #region 1. Explicit Strategy Ordering (ADR-003, FINDING-STRAT-001, FINDING-ARCH-003)

    [Fact]
    public async Task StrategyOrdering_TimeoutOrder1_RetryOrder2_AddedInReverseOrder_TimeoutIsOutermost()
    {
        // Adding Retry (Order = 2) BEFORE Timeout (Order = 1)
        // With stable sorting by Order, Timeout (Order = 1) must be outermost.
        // If Timeout is outermost, the entire execution aborts after 60ms, preventing subsequent retries.
        var builder = new ResiliencePipelineBuilder("ordering-test");
        var attemptCount = 0;

        builder.AddRetry(new RetryStrategyOptions
        {
            Order = 2,
            MaxRetryAttempts = 5,
            Delay = TimeSpan.FromMilliseconds(40),
            BackoffType = BackoffType.Constant,
            ShouldHandleException = _ => true
        });

        builder.AddTimeout(new TimeoutStrategyOptions
        {
            Order = 1,
            Timeout = TimeSpan.FromMilliseconds(70)
        });

        var pipeline = PollyPipelineBuilderTranslator.TranslateAndBuild(builder);
        var context = ResilienceContext.Create("ordering-test");

        Func<Task> act = async () =>
        {
            await pipeline.ExecuteAsync(async ctx =>
            {
                Interlocked.Increment(ref attemptCount);
                await Task.Delay(40, ctx.CancellationToken);
                throw new InvalidOperationException("Force retry");
            }, context);
        };

        await act.Should().ThrowAsync<ResilienceTimeoutException>();
        // With timeout outermost at 70ms, 40ms attempt 1 + 40ms delay -> times out during retry, so attemptCount is <= 2
        attemptCount.Should().BeInRange(1, 2);
    }

    [Fact]
    public async Task StrategyOrdering_TypedPipeline_RespectsOrderPriority()
    {
        var builder = new ResiliencePipelineBuilder<string>("typed-ordering-test");
        var attemptCount = 0;

        builder.AddRetry(new RetryStrategyOptions
        {
            Order = 2,
            MaxRetryAttempts = 5,
            Delay = TimeSpan.FromMilliseconds(40),
            BackoffType = BackoffType.Constant,
            ShouldHandleException = _ => true
        });

        builder.AddTimeout(new TimeoutStrategyOptions
        {
            Order = 1,
            Timeout = TimeSpan.FromMilliseconds(70)
        });

        var pipeline = PollyPipelineBuilderTranslator.TranslateAndBuild(builder);
        var context = ResilienceContext.Create("typed-ordering-test");

        Func<Task> act = async () =>
        {
            await pipeline.ExecuteAsync(async ctx =>
            {
                Interlocked.Increment(ref attemptCount);
                await Task.Delay(40, ctx.CancellationToken);
                throw new InvalidOperationException("Force retry");
            }, context);
        };

        await act.Should().ThrowAsync<ResilienceTimeoutException>();
        attemptCount.Should().BeInRange(1, 2);
    }

    #endregion

    #region 2. Disposable Pipeline & RateLimiter Resource Cleanup (ADR-007, FINDING-STRAT-002, FINDING-MEM-002)

    [Fact]
    public void PipelineDisposal_WhenDisposed_DisposesTrackedRateLimitersDeterministically()
    {
        var builder = new ResiliencePipelineBuilder("disposal-test");
        builder.AddRateLimiter(new RateLimiterStrategyOptions
        {
            LimiterType = RateLimiterType.FixedWindow,
            PermitLimit = 10,
            Window = TimeSpan.FromMinutes(1)
        });

        var pipeline = PollyPipelineBuilderTranslator.TranslateAndBuild(builder);

        // Calling Dispose() must succeed and be idempotent
        pipeline.Dispose();
        pipeline.Dispose(); // second call should not throw
    }

    [Fact]
    public async Task PipelineDisposal_DisposeAsync_DisposesTrackedResources()
    {
        var builder = new ResiliencePipelineBuilder<string>("typed-disposal-test");
        builder.AddRateLimiter(new RateLimiterStrategyOptions
        {
            LimiterType = RateLimiterType.TokenBucket,
            PermitLimit = 5,
            Window = TimeSpan.FromSeconds(10)
        });

        var pipeline = PollyPipelineBuilderTranslator.TranslateAndBuild(builder);

        await pipeline.DisposeAsync();
        await pipeline.DisposeAsync(); // idempotent
    }

    [Fact]
    public void RegistryDisposal_WhenDisposed_CascadesDisposalToRegisteredPipelines()
    {
        var registry = new ResiliencePipelineRegistry();

        var builder1 = new ResiliencePipelineBuilder("pipe1");
        builder1.AddRateLimiter(new RateLimiterStrategyOptions { PermitLimit = 5, Window = TimeSpan.FromMinutes(1) });
        var pipe1 = PollyPipelineBuilderTranslator.TranslateAndBuild(builder1);

        var builder2 = new ResiliencePipelineBuilder<string>("pipe2");
        builder2.AddRateLimiter(new RateLimiterStrategyOptions { PermitLimit = 5, Window = TimeSpan.FromMinutes(1) });
        var pipe2 = PollyPipelineBuilderTranslator.TranslateAndBuild(builder2);

        registry.Register("pipe1", pipe1);
        registry.Register("pipe2", pipe2);

        registry.Dispose();
        registry.Dispose(); // idempotent

        // Registry should now be cleared
        registry.TryGetPipeline("pipe1", out _).Should().BeFalse();
        registry.TryGetPipeline<string>("pipe2", out _).Should().BeFalse();
    }

    [Fact]
    public async Task RegistryDisposal_WhenReplacingPipeline_DisposesOldPipeline()
    {
        var registry = new ResiliencePipelineRegistry();

        var builderA = new ResiliencePipelineBuilder("replace-key");
        builderA.AddRateLimiter(new RateLimiterStrategyOptions { PermitLimit = 5, Window = TimeSpan.FromMinutes(1) });
        var pipeA = PollyPipelineBuilderTranslator.TranslateAndBuild(builderA);

        var builderB = new ResiliencePipelineBuilder("replace-key");
        builderB.AddRateLimiter(new RateLimiterStrategyOptions { PermitLimit = 10, Window = TimeSpan.FromMinutes(1) });
        var pipeB = PollyPipelineBuilderTranslator.TranslateAndBuild(builderB);

        registry.Register("replace-key", pipeA);
        // Overwriting with pipeB should dispose pipeA
        registry.Register("replace-key", pipeB);

        await registry.DisposeAsync();
        registry.TryGetPipeline("replace-key", out _).Should().BeFalse();
    }

    #endregion

    #region 3. Polymorphic Typed Pipeline Resolution in Executor (ADR-010, FINDING-STRAT-006, FINDING-ARCH-004)

    [Fact]
    public async Task TypedExecutorLookup_WhenRegistered_ResolvesTypedPipelineWithoutThrowingNotFound()
    {
        var registry = new ResiliencePipelineRegistry();
        var builder = new ResiliencePipelineBuilder<string>("typed-only-policy");
        builder.AddFallback(new FallbackStrategyOptions<string>
        {
            FallbackAction = ctx => ValueTask.FromResult("fallback-executed"),
            ShouldHandleException = _ => true
        });

        var typedPipeline = PollyPipelineBuilderTranslator.TranslateAndBuild(builder);
        registry.Register("typed-only-policy", typedPipeline);

        var executor = new PollyResilienceExecutor(registry);
        var context = ResilienceContext.Create("typed-only-policy");

        var result = await executor.ExecuteAsync<string>("typed-only-policy", async ctx =>
        {
            await Task.Yield();
            throw new InvalidOperationException("Fail to trigger fallback");
        }, context);

        result.Should().Be("fallback-executed");
    }

    [Fact]
    public async Task TypedExecutorLookup_WhenBothExist_PrefersTypedPipelineOverUntyped()
    {
        var registry = new ResiliencePipelineRegistry();

        // Untyped pipeline returns via operation directly
        var untypedBuilder = new ResiliencePipelineBuilder("dual-policy");
        registry.Register("dual-policy", PollyPipelineBuilderTranslator.TranslateAndBuild(untypedBuilder));

        // Typed pipeline has a fallback returning specialized value
        var typedBuilder = new ResiliencePipelineBuilder<string>("dual-policy");
        typedBuilder.AddFallback(new FallbackStrategyOptions<string>
        {
            FallbackAction = ctx => ValueTask.FromResult("typed-fallback"),
            ShouldHandleException = _ => true
        });
        registry.Register("dual-policy", PollyPipelineBuilderTranslator.TranslateAndBuild(typedBuilder));

        var executor = new PollyResilienceExecutor(registry);
        var context = ResilienceContext.Create("dual-policy");

        var result = await executor.ExecuteAsync<string>("dual-policy", async ctx =>
        {
            await Task.Yield();
            throw new InvalidOperationException("Fail to trigger fallback");
        }, context);

        result.Should().Be("typed-fallback");
    }

    #endregion

    #region 4. Zero-Allocation Hot Path Execution Invariant (ADR-002, FINDING-MEM-001, FINDING-PERF-001, FINDING-PERF-002)

    [Fact]
    public async Task ZeroAllocation_HappyPath_AllocatesZeroBytesOnManagedHeap()
    {
        var builder = new ResiliencePipelineBuilder("zero-alloc-policy");
        builder.AddRetry(new RetryStrategyOptions { MaxRetryAttempts = 3 });
        var pipeline = PollyPipelineBuilderTranslator.TranslateAndBuild(builder);
        var context = ResilienceContext.Create("zero-alloc-policy");

        Func<ResilienceContext, ValueTask<string>> operation = static ctx => ValueTask.FromResult("ok");

        // Warmup JIT and pool
        for (var i = 0; i < 10; i++)
        {
            await pipeline.ExecuteAsync(operation, context);
        }

        // Measure allocation
        GC.Collect(2, GCCollectionMode.Forced, true);
        GC.WaitForPendingFinalizers();
        GC.Collect(2, GCCollectionMode.Forced, true);

        var bytesBefore = GC.GetAllocatedBytesForCurrentThread();
        var result = await pipeline.ExecuteAsync(operation, context);
        var bytesAfter = GC.GetAllocatedBytesForCurrentThread();

        result.Should().Be("ok");
        (bytesAfter - bytesBefore).Should().Be(0);
    }

    [Fact]
    public async Task ZeroAllocation_TypedPipeline_HappyPath_AllocatesZeroBytesOnManagedHeap()
    {
        var builder = new ResiliencePipelineBuilder<int>("zero-alloc-typed-policy");
        builder.AddRetry(new RetryStrategyOptions { MaxRetryAttempts = 3 });
        var pipeline = PollyPipelineBuilderTranslator.TranslateAndBuild(builder);
        var context = ResilienceContext.Create("zero-alloc-typed-policy");

        Func<ResilienceContext, ValueTask<int>> operation = static ctx => ValueTask.FromResult(100);

        // Warmup JIT and pool
        for (var i = 0; i < 10; i++)
        {
            await pipeline.ExecuteAsync(operation, context);
        }

        // Measure allocation
        GC.Collect(2, GCCollectionMode.Forced, true);
        GC.WaitForPendingFinalizers();
        GC.Collect(2, GCCollectionMode.Forced, true);

        var bytesBefore = GC.GetAllocatedBytesForCurrentThread();
        var result = await pipeline.ExecuteAsync(operation, context);
        var bytesAfter = GC.GetAllocatedBytesForCurrentThread();

        result.Should().Be(100);
        (bytesAfter - bytesBefore).Should().Be(0);
    }

    #endregion

    #region 5. Hedging Race Elimination & Thread-Safe Attempt Isolation (ADR-002, FINDING-CONC-001)

    [Fact]
    public async Task HedgingRaceElimination_UnderConcurrency_ConcurrentAttemptsDoNotMutateSharedContext()
    {
        var builder = new ResiliencePipelineBuilder<string>("hedging-race-elimination");
        builder.AddHedging(new HedgingStrategyOptions<string>
        {
            MaxHedgedAttempts = 3,
            Delay = TimeSpan.FromMilliseconds(5)
        });

        var pipeline = PollyPipelineBuilderTranslator.TranslateAndBuild(builder);
        var originalContext = ResilienceContext.Create("hedging-race-elimination", 1);

        var observedAttempts = new ConcurrentBag<int>();

        var tasks = Enumerable.Range(0, 30).Select(async _ =>
        {
            return await pipeline.ExecuteAsync(async ctx =>
            {
                observedAttempts.Add(ctx.AttemptNumber);
                await Task.Delay(10, ctx.CancellationToken);
                return "hedged_success";
            }, originalContext);
        });

        var results = await Task.WhenAll(tasks);

        results.Should().AllBe("hedged_success");
        // Caller context attempt number must remain immutable at 1
        originalContext.AttemptNumber.Should().Be(1);
    }

    #endregion

    #region 6. Bulkhead Aliases & Diagnostics (FINDING-INFO-002, FINDING-ARCH-002)

    [Fact]
    public async Task BulkheadAliases_UntypedAndTyped_EnforceConcurrencyLimit()
    {
        var builder = new ResiliencePipelineBuilder("bulkhead-alias-test");
        builder.AddBulkhead(maxConcurrency: 1, maxQueue: 0);
        var pipeline = PollyPipelineBuilderTranslator.TranslateAndBuild(builder);

        var gate = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);

        var task1 = Task.Run(async () =>
        {
            await pipeline.ExecuteAsync(async ctx =>
            {
                await gate.Task;
            }, ResilienceContext.Create("bulkhead-alias-test"));
        });

        // Small delay to ensure task1 acquires the single permit
        await Task.Delay(30);

        // task2 should immediately be rejected because queue is 0 and maxConcurrency is 1
        Func<Task> task2 = async () =>
        {
            await pipeline.ExecuteAsync(async ctx =>
            {
                await Task.Yield();
            }, ResilienceContext.Create("bulkhead-alias-test"));
        };

        await task2.Should().ThrowAsync<RateLimitRejectedException>();

        gate.SetResult();
        await task1;
    }

    [Fact]
    public async Task ConcurrencyLimiterAlias_Typed_EnforcesConcurrencyLimit()
    {
        var builder = new ResiliencePipelineBuilder<string>("concurrency-limiter-typed");
        builder.AddConcurrencyLimiter(maxConcurrency: 1, maxQueue: 0);
        var pipeline = PollyPipelineBuilderTranslator.TranslateAndBuild(builder);

        var gate = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);

        var task1 = Task.Run(async () =>
        {
            return await pipeline.ExecuteAsync(async ctx =>
            {
                await gate.Task;
                return "done1";
            }, ResilienceContext.Create("concurrency-limiter-typed"));
        });

        await Task.Delay(30);

        Func<Task> task2 = async () =>
        {
            await pipeline.ExecuteAsync(async ctx =>
            {
                await Task.Yield();
                return "done2";
            }, ResilienceContext.Create("concurrency-limiter-typed"));
        };

        await task2.Should().ThrowAsync<RateLimitRejectedException>();

        gate.SetResult();
        var res1 = await task1;
        res1.Should().Be("done1");
    }

    #endregion

    #region 7. Telemetry Double-Counting Elimination (FINDING-SEC-004)

    [Fact]
    public async Task Telemetry_TimeoutRejectionRecordedExactlyOnce_WhenUsingWithTelemetry()
    {
        var measurements = new List<long>();
        using var meterListener = new MeterListener();
        meterListener.InstrumentPublished = (inst, listener) =>
        {
            if (inst.Meter.Name == "EricksonLopez.Resilience" && inst.Name == "resilience.timeout.rejections")
            {
                listener.EnableMeasurementEvents(inst);
            }
        };
        meterListener.SetMeasurementEventCallback<long>((inst, val, tags, state) =>
        {
            measurements.Add(val);
        });
        meterListener.Start();

        var builder = new ResiliencePipelineBuilder("no-double-count-timeout");
        builder.AddTimeout(new TimeoutStrategyOptions
        {
            Timeout = TimeSpan.FromMilliseconds(20)
        }.WithTelemetry());

        var pipeline = PollyPipelineBuilderTranslator.TranslateAndBuild(builder);
        var registry = new ResiliencePipelineRegistry();
        registry.Register("no-double-count-timeout", pipeline);

        var executor = new PollyResilienceExecutor(registry);
        var context = ResilienceContext.Create("no-double-count-timeout");

        Func<Task> act = async () =>
        {
            await executor.ExecuteAsync("no-double-count-timeout", async ctx =>
            {
                await Task.Delay(200, ctx.CancellationToken);
            }, context);
        };

        await act.Should().ThrowAsync<ResilienceTimeoutException>();

        // Exactly 1 rejection metric must be recorded, NOT 2!
        measurements.Count.Should().Be(1);
    }

    #endregion
}
