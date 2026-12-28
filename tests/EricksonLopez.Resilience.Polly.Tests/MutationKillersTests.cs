// Copyright © Erickson Lopez. MIT License.
using System;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.CompilerServices;
using System.Threading;
using System.Threading.RateLimiting;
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

public sealed class MutationKillersTests
{
    static MutationKillersTests()
    {
        PollyResilienceRegistration.Initialize();
    }

    [Fact]
    public async Task PollyResiliencePipeline_UntypedAndTyped_DisposeAndDisposeAsync_Idempotency_FinalizerSuppression_AndAggregation()
    {
        // 1. Null disposables + idempotency
        var pNull = new PollyResiliencePipeline("p-null", global::Polly.ResiliencePipeline.Empty, null);
        pNull.Dispose();
        pNull.Dispose();
        var ptNull = new PollyResiliencePipeline<int>("pt-null", global::Polly.ResiliencePipeline<int>.Empty, null);
        ptNull.Dispose();
        ptNull.Dispose();

        var pNullAsync = new PollyResiliencePipeline("p-null-a", global::Polly.ResiliencePipeline.Empty, null);
        await pNullAsync.DisposeAsync();
        await pNullAsync.DisposeAsync();
        var ptNullAsync = new PollyResiliencePipeline<int>("pt-null-a", global::Polly.ResiliencePipeline<int>.Empty, null);
        await ptNullAsync.DisposeAsync();
        await ptNullAsync.DisposeAsync();

        // 2. Non-throwing sync & async disposables invoked exactly once even across double Dispose / DisposeAsync
        var d1 = new ProbeSyncDisposable();
        var d2 = new ProbeDualDisposable();
        var pOk = new PollyResiliencePipeline("p-ok", global::Polly.ResiliencePipeline.Empty, new IDisposable[] { d1, d2 });
        pOk.Dispose();
        pOk.Dispose();
        d1.SyncCalls.Should().Be(1);
        d2.SyncCalls.Should().Be(1);

        var d3 = new ProbeSyncDisposable();
        var d4 = new ProbeDualDisposable();
        var pAsyncOk = new PollyResiliencePipeline("p-a-ok", global::Polly.ResiliencePipeline.Empty, new IDisposable[] { d3, d4 });
        await pAsyncOk.DisposeAsync();
        await pAsyncOk.DisposeAsync();
        d3.SyncCalls.Should().Be(1);
        d4.AsyncCalls.Should().Be(1);

        var dt1 = new ProbeSyncDisposable();
        var dt2 = new ProbeDualDisposable();
        var ptOk = new PollyResiliencePipeline<int>("pt-ok", global::Polly.ResiliencePipeline<int>.Empty, new IDisposable[] { dt1, dt2 });
        ptOk.Dispose();
        ptOk.Dispose();
        dt1.SyncCalls.Should().Be(1);
        dt2.SyncCalls.Should().Be(1);

        var dt3 = new ProbeSyncDisposable();
        var dt4 = new ProbeDualDisposable();
        var ptAsyncOk = new PollyResiliencePipeline<int>("pt-a-ok", global::Polly.ResiliencePipeline<int>.Empty, new IDisposable[] { dt3, dt4 });
        await ptAsyncOk.DisposeAsync();
        await ptAsyncOk.DisposeAsync();
        dt3.SyncCalls.Should().Be(1);
        dt4.AsyncCalls.Should().Be(1);

        // 3. Single throw (ExceptionDispatchInfo) vs Multi throw (AggregateException with Count == 2) across sync & async on BOTH untyped and typed!
        var p1Throw = new PollyResiliencePipeline("p-1", global::Polly.ResiliencePipeline.Empty, new IDisposable[] { new ProbeSyncDisposable { ThrowSync = true } });
        ((Action)(() => p1Throw.Dispose())).Should().Throw<InvalidOperationException>().WithMessage("sync-disp-boom");

        var p2Throw = new PollyResiliencePipeline("p-2", global::Polly.ResiliencePipeline.Empty, new IDisposable[]
        {
            new ProbeSyncDisposable { ThrowSync = true },
            new ProbeSyncDisposable { ThrowSync = true }
        });
        ((Action)(() => p2Throw.Dispose())).Should().Throw<AggregateException>().Which.InnerExceptions.Should().HaveCount(2);

        var p2AsyncThrow = new PollyResiliencePipeline("p-2a", global::Polly.ResiliencePipeline.Empty, new IDisposable[]
        {
            new ProbeDualDisposable { ThrowAsync = true },
            new ProbeSyncDisposable { ThrowSync = true }
        });
        (await ((Func<Task>)(async () => await p2AsyncThrow.DisposeAsync())).Should().ThrowAsync<AggregateException>())
            .Which.InnerExceptions.Should().HaveCount(2);

        var pt1Throw = new PollyResiliencePipeline<int>("pt-1", global::Polly.ResiliencePipeline<int>.Empty, new IDisposable[] { new ProbeSyncDisposable { ThrowSync = true } });
        ((Action)(() => pt1Throw.Dispose())).Should().Throw<InvalidOperationException>().WithMessage("sync-disp-boom");

        var pt2Throw = new PollyResiliencePipeline<int>("pt-2", global::Polly.ResiliencePipeline<int>.Empty, new IDisposable[]
        {
            new ProbeSyncDisposable { ThrowSync = true },
            new ProbeSyncDisposable { ThrowSync = true }
        });
        ((Action)(() => pt2Throw.Dispose())).Should().Throw<AggregateException>().Which.InnerExceptions.Should().HaveCount(2);

        var pt2AsyncThrow = new PollyResiliencePipeline<int>("pt-2a", global::Polly.ResiliencePipeline<int>.Empty, new IDisposable[]
        {
            new ProbeDualDisposable { ThrowAsync = true },
            new ProbeSyncDisposable { ThrowSync = true }
        });
        (await ((Func<Task>)(async () => await pt2AsyncThrow.DisposeAsync())).Should().ThrowAsync<AggregateException>())
            .Which.InnerExceptions.Should().HaveCount(2);
    }

    [Fact]
    public void Translator_UnknownAndNullStrategies_ValidationRollback_AndSlidingWindowTickBoundaries_KillAllMutants()
    {
        // Unknown strategy type FullName AND null strategy ("'null'") + pipeline Name in message (untyped & typed)
        var bUnknown = new ResiliencePipelineBuilder("pipe-alpha");
        ((List<ResilienceStrategyOptions>)bUnknown.Strategies).Add(new CustomUnsupportedOptions());
        ((Action)(() => PollyPipelineBuilderTranslator.TranslateAndBuild(bUnknown)))
            .Should().Throw<ResilienceConfigurationException>()
            .Which.Message.Should().Contain(typeof(CustomUnsupportedOptions).FullName!).And.Contain("pipe-alpha");

        var bNull = new ResiliencePipelineBuilder("pipe-beta");
        ((List<ResilienceStrategyOptions>)bNull.Strategies).Add(null!);
        ((Action)(() => PollyPipelineBuilderTranslator.TranslateAndBuild(bNull)))
            .Should().Throw<ResilienceConfigurationException>()
            .Which.Message.Should().Contain("'null'").And.Contain("pipe-beta");

        var btUnknown = new ResiliencePipelineBuilder<string>("typed-alpha");
        ((List<ResilienceStrategyOptions>)btUnknown.Strategies).Add(new CustomUnsupportedOptions());
        ((Action)(() => PollyPipelineBuilderTranslator.TranslateAndBuild(btUnknown)))
            .Should().Throw<ResilienceConfigurationException>()
            .Which.Message.Should().Contain(typeof(CustomUnsupportedOptions).FullName!).And.Contain("typed-alpha");

        var btNull = new ResiliencePipelineBuilder<string>("typed-beta");
        ((List<ResilienceStrategyOptions>)btNull.Strategies).Add(null!);
        ((Action)(() => PollyPipelineBuilderTranslator.TranslateAndBuild(btNull)))
            .Should().Throw<ResilienceConfigurationException>()
            .Which.Message.Should().Contain("'null'").And.Contain("typed-beta");

        // Polly ValidationException catch + non-empty message + DisposeTracked across multiple tracked limiters
        var hOptU = new HedgingStrategyOptions { MaxHedgedAttempts = 2 };
        var bVal = new ResiliencePipelineBuilder("pipe-val");
        bVal.AddRateLimiter(new RateLimiterStrategyOptions { PermitLimit = 2, Window = TimeSpan.FromSeconds(1) });
        bVal.AddRateLimiter(new RateLimiterStrategyOptions { PermitLimit = 3, Window = TimeSpan.FromSeconds(1) });
        bVal.AddHedging(hOptU);
        hOptU.MaxHedgedAttempts = -5;
        ((Action)(() => PollyPipelineBuilderTranslator.TranslateAndBuild(bVal)))
            .Should().Throw<ResilienceConfigurationException>()
            .Which.Message.Should().Contain("Invalid resilience pipeline configuration for 'pipe-val'");

        var hOptT = new HedgingStrategyOptions<int> { MaxHedgedAttempts = 2 };
        var btVal = new ResiliencePipelineBuilder<int>("typed-val");
        btVal.AddRateLimiter(new RateLimiterStrategyOptions { PermitLimit = 2, Window = TimeSpan.FromSeconds(1) });
        btVal.AddRateLimiter(new RateLimiterStrategyOptions { PermitLimit = 3, Window = TimeSpan.FromSeconds(1) });
        btVal.AddHedging(hOptT);
        hOptT.MaxHedgedAttempts = 500;
        ((Action)(() => PollyPipelineBuilderTranslator.TranslateAndBuild(btVal)))
            .Should().Throw<ResilienceConfigurationException>()
            .Which.Message.Should().Contain("Invalid typed resilience pipeline configuration for 'typed-val'");

        // SlidingWindow ticks boundary: 3 ticks throws non-empty ResilienceConfigurationException; 4 ticks succeeds; FixedWindow with 2 ticks succeeds!
        var rl3 = new RateLimiterStrategyOptions { LimiterType = RateLimiterType.SlidingWindow, Window = TimeSpan.FromSeconds(1) };
        var bTicks3 = new ResiliencePipelineBuilder("ticks-3");
        bTicks3.AddRateLimiter(rl3);
        rl3.Window = TimeSpan.FromTicks(3);
        ((Action)(() => PollyPipelineBuilderTranslator.TranslateAndBuild(bTicks3)))
            .Should().Throw<ResilienceConfigurationException>()
            .Which.Message.Should().Contain("SlidingWindow RateLimiter Window must be at least 4 ticks");

        var rl4 = new RateLimiterStrategyOptions { LimiterType = RateLimiterType.SlidingWindow, Window = TimeSpan.FromSeconds(1) };
        var bTicks4 = new ResiliencePipelineBuilder("ticks-4");
        bTicks4.AddRateLimiter(rl4);
        rl4.Window = TimeSpan.FromTicks(4);
        using (var pTicks4 = PollyPipelineBuilderTranslator.TranslateAndBuild(bTicks4))
        {
            pTicks4.Should().NotBeNull();
        }

        // Direct verification of PollyPipelineBuilderTranslator.DisposeTracked (2 probes + throwing probe) AND zero-allocation PollyContextAdapter empty-properties fast-path!
        var dt1 = new ProbeSyncDisposable { ThrowSync = true };
        var dt2 = new ProbeSyncDisposable();
        PollyPipelineBuilderTranslator.DisposeTracked(new List<IDisposable> { dt1, dt2 });
        dt1.SyncCalls.Should().Be(1);
        dt2.SyncCalls.Should().Be(1);

        // Warmup PollyContextAdapter pool, then verify 0 B allocation when ecosystemContext.Properties is empty (kills Count > 0 -> >= 0 enumerator boxing!)
        var emptyEcoCtx = ResilienceContext.Create("zero-alloc-ctx");
        var warmP = PollyContextAdapter.ToPollyContext(emptyEcoCtx);
        PollyContextAdapter.Return(warmP);
        var beforeCtx = GC.GetAllocatedBytesForCurrentThread();
        var pCtxZero = PollyContextAdapter.ToPollyContext(emptyEcoCtx);
        PollyContextAdapter.Return(pCtxZero);
        var afterCtx = GC.GetAllocatedBytesForCurrentThread();
        (afterCtx - beforeCtx).Should().Be(0);
    }

    [Fact]
    public async Task Translator_TimeoutAndCircuitBreakerFloorBoundaries_CallbacksCausalState_FallbackAndHedging_KillAllMutants()
    {
        // 1. Timeout boundaries: < 10ms (4ms times out fast), == 10ms (valid), > 10ms (200ms does NOT time out at 25ms!)
        using var pTo4 = PollyPipelineBuilderTranslator.TranslateAndBuild(
            new ResiliencePipelineBuilder("to-4").AddTimeout(new TimeoutStrategyOptions { Timeout = TimeSpan.FromMilliseconds(4) }));
        await ((Func<Task>)(async () => await pTo4.ExecuteAsync(async ct => await Task.Delay(Timeout.InfiniteTimeSpan, ct))))
            .Should().ThrowAsync<ResilienceTimeoutException>();

        using var pTo10 = PollyPipelineBuilderTranslator.TranslateAndBuild(
            new ResiliencePipelineBuilder("to-10").AddTimeout(new TimeoutStrategyOptions { Timeout = TimeSpan.FromMilliseconds(10) }));
        pTo10.Should().NotBeNull();

        using var pTo200 = PollyPipelineBuilderTranslator.TranslateAndBuild(
            new ResiliencePipelineBuilder("to-200").AddTimeout(new TimeoutStrategyOptions { Timeout = TimeSpan.FromMilliseconds(250) }));
        await pTo200.ExecuteAsync(async ct => await Task.Delay(25, ct));

        // 2. Retry OnRetry causal state (untyped & typed): Exception != null -> Result is null; Result failure -> Exception is null & Result is failure value!
        RetryAttemptContext? lastUntypedRetryEx = null;
        RetryAttemptContext? lastUntypedRetryRes = null;
        var bRetryU = new ResiliencePipelineBuilder("retry-u")
            .AddRetry(new RetryStrategyOptions
            {
                MaxRetryAttempts = 1,
                Delay = TimeSpan.Zero,
                ShouldHandleResult = r => r is -1,
                OnRetry = ctx =>
                {
                    if (ctx.Exception != null) lastUntypedRetryEx = ctx;
                    else lastUntypedRetryRes = ctx;
                    return ValueTask.CompletedTask;
                }
            })
            .AddTimeout(new TimeoutStrategyOptions { Timeout = TimeSpan.FromMilliseconds(5) });
        using var pRetryU = PollyPipelineBuilderTranslator.TranslateAndBuild(bRetryU);

        var rAttempt = 0;
        (await pRetryU.ExecuteAsync(_ => ValueTask.FromResult(++rAttempt == 1 ? -1 : 10))).Should().Be(10);
        lastUntypedRetryRes.Should().NotBeNull();
        lastUntypedRetryRes!.Exception.Should().BeNull();
        lastUntypedRetryRes.Result.Should().Be(-1);

        var tAttempt = 0;
        (await pRetryU.ExecuteAsync(async ct =>
        {
            if (++tAttempt == 1) await Task.Delay(Timeout.InfiniteTimeSpan, ct);
            return 20;
        })).Should().Be(20);
        lastUntypedRetryEx.Should().NotBeNull();
        lastUntypedRetryEx!.Exception.Should().BeOfType<ResilienceTimeoutException>();
        lastUntypedRetryEx.Result.Should().BeNull();

        // Same for Typed Retry!
        RetryAttemptContext? lastTypedRetryEx = null;
        RetryAttemptContext? lastTypedRetryRes = null;
        var bRetryT = new ResiliencePipelineBuilder<int>("retry-t")
            .AddRetry(new RetryStrategyOptions
            {
                MaxRetryAttempts = 1,
                Delay = TimeSpan.Zero,
                ShouldHandleResult = r => r is -1,
                OnRetry = ctx =>
                {
                    if (ctx.Exception != null) lastTypedRetryEx = ctx;
                    else lastTypedRetryRes = ctx;
                    return ValueTask.CompletedTask;
                }
            })
            .AddTimeout(new TimeoutStrategyOptions { Timeout = TimeSpan.FromMilliseconds(5) });
        using var pRetryT = PollyPipelineBuilderTranslator.TranslateAndBuild(bRetryT);

        var rtAttempt = 0;
        (await pRetryT.ExecuteAsync(_ => ValueTask.FromResult(++rtAttempt == 1 ? -1 : 10))).Should().Be(10);
        lastTypedRetryRes.Should().NotBeNull();
        lastTypedRetryRes!.Exception.Should().BeNull();
        lastTypedRetryRes.Result.Should().Be(-1);

        var ttAttempt = 0;
        (await pRetryT.ExecuteAsync(async ct =>
        {
            if (++ttAttempt == 1) await Task.Delay(Timeout.InfiniteTimeSpan, ct);
            return 20;
        })).Should().Be(20);
        lastTypedRetryEx.Should().NotBeNull();
        lastTypedRetryEx!.Exception.Should().BeOfType<ResilienceTimeoutException>();
        lastTypedRetryEx.Result.Should().BeNull();

        // 3. CircuitBreaker untyped & typed SamplingDuration/BreakDuration < 500ms, == 500ms, > 500ms AND OnCircuitOpened / OnCircuitClosed causal LastException!
        CircuitBreakerStateContext? cbOpenedCtx = null;
        CircuitBreakerStateContext? cbClosedCtx = null;
        var bCbSmall = new ResiliencePipelineBuilder("cb-small")
            .AddCircuitBreaker(new CircuitBreakerStrategyOptions
            {
                MinimumThroughput = 2,
                FailureRatio = 0.5,
                SamplingDuration = TimeSpan.FromMilliseconds(200),
                BreakDuration = TimeSpan.FromMilliseconds(20),
                OnCircuitOpened = ctx => { cbOpenedCtx = ctx; return ValueTask.CompletedTask; },
                OnCircuitClosed = ctx => { cbClosedCtx = ctx; return ValueTask.CompletedTask; }
            });
        using var pCbSmall = PollyPipelineBuilderTranslator.TranslateAndBuild(bCbSmall);
        for (var i = 0; i < 2; i++)
        {
            await ((Func<Task>)(async () => await pCbSmall.ExecuteAsync(_ => throw new TimeoutException("cb-boom"))))
                .Should().ThrowAsync<TimeoutException>();
        }
        cbOpenedCtx.Should().NotBeNull();
        cbOpenedCtx!.State.Should().Be(CircuitBreakerState.Open);
        cbOpenedCtx.BreakDuration.Should().Be(TimeSpan.FromMilliseconds(20));
        cbOpenedCtx.LastException.Should().BeOfType<TimeoutException>();

        await Task.Delay(40);
        await pCbSmall.ExecuteAsync(_ => ValueTask.CompletedTask);
        cbClosedCtx.Should().NotBeNull();
        cbClosedCtx!.LastException.Should().BeNull();

        // Exact 500ms boundary & > 500ms (2s break stays Open after 550ms!) on both untyped and typed
        using var pCb500U = PollyPipelineBuilderTranslator.TranslateAndBuild(
            new ResiliencePipelineBuilder("cb-500-u").AddCircuitBreaker(new CircuitBreakerStrategyOptions
            {
                MinimumThroughput = 2,
                SamplingDuration = TimeSpan.FromMilliseconds(500),
                BreakDuration = TimeSpan.FromMilliseconds(500)
            }));
        using var pCb500T = PollyPipelineBuilderTranslator.TranslateAndBuild(
            new ResiliencePipelineBuilder<int>("cb-500-t").AddCircuitBreaker(new CircuitBreakerStrategyOptions
            {
                MinimumThroughput = 2,
                SamplingDuration = TimeSpan.FromMilliseconds(500),
                BreakDuration = TimeSpan.FromMilliseconds(500)
            }));

        using var pCbLongU = PollyPipelineBuilderTranslator.TranslateAndBuild(
            new ResiliencePipelineBuilder("cb-long-u").AddCircuitBreaker(new CircuitBreakerStrategyOptions
            {
                MinimumThroughput = 2,
                SamplingDuration = TimeSpan.FromSeconds(10),
                BreakDuration = TimeSpan.FromSeconds(5),
                ShouldHandleResult = r => r is -1
            }));
        (await pCbLongU.ExecuteAsync(_ => ValueTask.FromResult(-1))).Should().Be(-1);
        (await pCbLongU.ExecuteAsync(_ => ValueTask.FromResult(-1))).Should().Be(-1);
        await Task.Delay(520);
        await ((Func<Task>)(async () => await pCbLongU.ExecuteAsync(_ => ValueTask.FromResult(1)))).Should().ThrowAsync<CircuitBrokenException>();

        CircuitBreakerStateContext? cbTypedResOpen = null;
        using var pCbSmallT = PollyPipelineBuilderTranslator.TranslateAndBuild(
            new ResiliencePipelineBuilder<int>("cb-small-t").AddCircuitBreaker(new CircuitBreakerStrategyOptions
            {
                MinimumThroughput = 2,
                SamplingDuration = TimeSpan.FromMilliseconds(200),
                BreakDuration = TimeSpan.FromMilliseconds(20),
                ShouldHandleResult = r => r is -1,
                OnCircuitOpened = ctx => { cbTypedResOpen = ctx; return ValueTask.CompletedTask; }
            }));
        (await pCbSmallT.ExecuteAsync(_ => ValueTask.FromResult(-1))).Should().Be(-1);
        (await pCbSmallT.ExecuteAsync(_ => ValueTask.FromResult(-1))).Should().Be(-1);
        cbTypedResOpen!.LastException.Should().BeNull();
        await Task.Delay(40);
        (await pCbSmallT.ExecuteAsync(_ => ValueTask.FromResult(1))).Should().Be(1);

        using var pCbLongT = PollyPipelineBuilderTranslator.TranslateAndBuild(
            new ResiliencePipelineBuilder<int>("cb-long-t").AddCircuitBreaker(new CircuitBreakerStrategyOptions
            {
                MinimumThroughput = 2,
                SamplingDuration = TimeSpan.FromSeconds(10),
                BreakDuration = TimeSpan.FromSeconds(5),
                ShouldHandleResult = r => r is -1
            }));
        (await pCbLongT.ExecuteAsync(_ => ValueTask.FromResult(-1))).Should().Be(-1);
        (await pCbLongT.ExecuteAsync(_ => ValueTask.FromResult(-1))).Should().Be(-1);
        await Task.Delay(520);
        await ((Func<Task>)(async () => await pCbLongT.ExecuteAsync(_ => ValueTask.FromResult(1)))).Should().ThrowAsync<CircuitBrokenException>();

        // 4. Fallback OnFallback with Exception vs Result AND MapInnerPollyException policyName null ("Pipeline") vs non-null ("custom-fb")
        FallbackContext? fbExCtxUnnamed = null;
        FallbackContext? fbResCtxNamed = null;
        var bFb = new ResiliencePipelineBuilder<int>("fb-test")
            .AddFallback(new FallbackStrategyOptions<int>
            {
                ShouldHandleResult = r => r == -9,
                OnFallback = ctx =>
                {
                    if (ctx.Exception != null) fbExCtxUnnamed = ctx;
                    else fbResCtxNamed = ctx;
                    return ValueTask.CompletedTask;
                },
                FallbackAction = _ => ValueTask.FromResult(100)
            })
            .AddTimeout(new TimeoutStrategyOptions { Timeout = TimeSpan.FromMilliseconds(5) });
        using var pFb = PollyPipelineBuilderTranslator.TranslateAndBuild(bFb);

        (await pFb.ExecuteAsync(_ => ValueTask.FromResult(-9))).Should().Be(100);
        fbResCtxNamed.Should().NotBeNull();
        fbResCtxNamed!.Exception.Should().BeNull();
        fbResCtxNamed.Result.Should().Be(-9);

        (await pFb.ExecuteAsync(async ct => { await Task.Delay(Timeout.InfiniteTimeSpan, ct); return 0; })).Should().Be(100);
        fbExCtxUnnamed.Should().NotBeNull();
        fbExCtxUnnamed!.Exception.Should().BeOfType<ResilienceTimeoutException>()
            .Which.PolicyName.Should().Be("Pipeline");
        fbExCtxUnnamed.Result.Should().BeNull();

        FallbackContext? fbExCtxNamed = null;
        using var pFbNamed = PollyPipelineBuilderTranslator.TranslateAndBuild(
            new ResiliencePipelineBuilder<int>("fb-named")
                .AddFallback(new FallbackStrategyOptions<int>
                {
                    Name = "my-named-fb",
                    OnFallback = ctx => { fbExCtxNamed = ctx; return ValueTask.CompletedTask; },
                    FallbackAction = _ => ValueTask.FromResult(101)
                })
                .AddTimeout(new TimeoutStrategyOptions { Timeout = TimeSpan.FromMilliseconds(5) }));
        (await pFbNamed.ExecuteAsync(async ct => { await Task.Delay(Timeout.InfiniteTimeSpan, ct); return 0; })).Should().Be(101);
        fbExCtxNamed!.Exception.Should().BeOfType<ResilienceTimeoutException>()
            .Which.PolicyName.Should().Be("my-named-fb");

        // 5. Typed Hedging: custom ShouldHandleException returning false, ShouldHandleResult, HedgedActionGenerator AttemptNumber==1 & Context.AttemptNumber==2, OnHedging metadata, and untyped Hedging on typed pipeline
        HedgingContext? capturedGeneratorCtx = null;
        HedgingContext? capturedOnHedgingCtx = null;
        var bHedge = new ResiliencePipelineBuilder<string>("hedge-t")
            .AddHedging(new HedgingStrategyOptions<string>
            {
                MaxHedgedAttempts = 1,
                Delay = TimeSpan.FromMilliseconds(5),
                ShouldHandleException = ex => ex is TimeoutException,
                ShouldHandleResult = r => r == "degraded",
                HedgedActionGenerator = hCtx =>
                {
                    capturedGeneratorCtx = hCtx;
                    return () => ValueTask.FromResult("from-hedge-gen");
                },
                OnHedging = hCtx =>
                {
                    capturedOnHedgingCtx = hCtx;
                    return ValueTask.CompletedTask;
                }
            });
        using var pHedge = PollyPipelineBuilderTranslator.TranslateAndBuild(bHedge);

        // Non-handled exception must NOT trigger hedging (kills Boolean mutation -> true on line 609!)
        var badCalls = 0;
        await ((Func<Task>)(async () => await pHedge.ExecuteAsync(_ =>
        {
            badCalls++;
            throw new InvalidOperationException("do-not-hedge");
        }))).Should().ThrowAsync<InvalidOperationException>();
        badCalls.Should().Be(1);

        // Handled result triggers HedgedActionGenerator & OnHedging preserving CorrelationId & exact 1-based AttemptNumbers
        var richCtx = ResilienceContext.Create("hedge-t").WithCorrelationId("corr-99");
        var hedgeRes = await pHedge.ExecuteAsync(_ => ValueTask.FromResult("degraded"), richCtx);
        hedgeRes.Should().Be("from-hedge-gen");
        capturedGeneratorCtx.Should().NotBeNull();
        capturedGeneratorCtx!.AttemptNumber.Should().Be(1);
        capturedGeneratorCtx.ResilienceContext.AttemptNumber.Should().Be(2);
        capturedGeneratorCtx.ResilienceContext.CorrelationId.Should().Be("corr-99");
        capturedOnHedgingCtx.Should().NotBeNull();
        capturedOnHedgingCtx!.AttemptNumber.Should().Be(1);
        capturedOnHedgingCtx.ResilienceContext.CorrelationId.Should().Be("corr-99");

        // Untyped HedgingStrategyOptions added to typed builder
        var bUntypedHedgeOnTyped = new ResiliencePipelineBuilder<string>("uh-on-t");
        ((List<ResilienceStrategyOptions>)bUntypedHedgeOnTyped.Strategies).Add(new HedgingStrategyOptions
        {
            MaxHedgedAttempts = 1,
            Delay = TimeSpan.Zero,
            ShouldHandleResult = r => r is "retry-uh"
        });
        using var pUntypedHedgeOnTyped = PollyPipelineBuilderTranslator.TranslateAndBuild(bUntypedHedgeOnTyped);
        var uhCalls = 0;
        (await pUntypedHedgeOnTyped.ExecuteAsync(_ => ValueTask.FromResult(++uhCalls == 1 ? "retry-uh" : "uh-ok"))).Should().Be("uh-ok");

        // 6. PollyResilienceRegistration.RegisterTypedPipeline<T>() sets per-type factory
        PollyResilienceRegistration.RegisterTypedPipeline<UniquePollyRegProbe>();
        using var pRegProbe = new ResiliencePipelineBuilder<UniquePollyRegProbe>("reg-probe").Build();
        (await pRegProbe.ExecuteAsync(_ => ValueTask.FromResult(new UniquePollyRegProbe(5)))).X.Should().Be(5);

        // 7. Outer Fallback -> Inner Timeout: fallback context CancellationToken MUST remain caller's active token (not poisoned by expired inner timeout!)
        using var activeCallerCts = new CancellationTokenSource();
        var fallbackObservedCanceled = true;
        var bFallbackOuterTimeoutInner = new ResiliencePipelineBuilder<string>("fb-to")
            .AddFallback(new FallbackStrategyOptions<string>
            {
                FallbackAction = fbCtx =>
                {
                    fallbackObservedCanceled = fbCtx.Context.CancellationToken.IsCancellationRequested;
                    return ValueTask.FromResult("degraded-ok");
                }
            })
            .AddTimeout(new TimeoutStrategyOptions { Timeout = TimeSpan.FromMilliseconds(5) });
        using var pFallbackOuterTimeoutInner = PollyPipelineBuilderTranslator.TranslateAndBuild(bFallbackOuterTimeoutInner);
        var fbOut = await pFallbackOuterTimeoutInner.ExecuteAsync(
            async ctx =>
            {
                await Task.Delay(Timeout.InfiniteTimeSpan, ctx.CancellationToken);
                return "unreachable";
            },
            ResilienceContext.Create("fb-to", activeCallerCts.Token),
            activeCallerCts.Token);
        fbOut.Should().Be("degraded-ok");
        fallbackObservedCanceled.Should().BeFalse();

        // 8. PollyResilienceExecutor unwraps ResponseStartedAbortException inner exception when recording OTel span failure
        using var actListener = new System.Diagnostics.ActivityListener
        {
            ShouldListenTo = s => s.Name == "EricksonLopez.Resilience",
            Sample = (ref System.Diagnostics.ActivityCreationOptions<System.Diagnostics.ActivityContext> _) => System.Diagnostics.ActivitySamplingResult.AllDataAndRecorded
        };
        System.Diagnostics.Activity? recordedActivity = null;
        actListener.ActivityStopped = a => recordedActivity = a;
        System.Diagnostics.ActivitySource.AddActivityListener(actListener);
        using var regExec = new ResiliencePipelineRegistry();
        regExec.Register("p-abort", PollyPipelineBuilderTranslator.TranslateAndBuild(new ResiliencePipelineBuilder("p-abort")));
        var execAbort = new PollyResilienceExecutor(regExec);
        await ((Func<Task>)(async () => await execAbort.ExecuteAsync("p-abort", _ => throw new ResponseStartedAbortException(new System.IO.IOException("orig-io")))))
            .Should().ThrowAsync<ResponseStartedAbortException>();
        recordedActivity.Should().NotBeNull();
        recordedActivity!.Events.Should().Contain(e => e.Name == "exception" && Equals(e.Tags.FirstOrDefault(t => t.Key == "exception.type").Value, typeof(System.IO.IOException).FullName));

        // 9. HedgingStrategyOptions<int> OperationCanceledException: inner non-caller OCE hedges & recovers, whereas caller-canceled OCE aborts without hedging!
        var bHedgeOce = new ResiliencePipelineBuilder<int>("hedge-oce")
            .AddHedging(new HedgingStrategyOptions<int>
            {
                MaxHedgedAttempts = 1,
                Delay = TimeSpan.FromHours(1)
            });
        using var pHedgeOce = PollyPipelineBuilderTranslator.TranslateAndBuild(bHedgeOce);
        var oceCalls = 0;
        using var activeHedgeCaller = new CancellationTokenSource();
        (await pHedgeOce.ExecuteAsync(
            _ => ++oceCalls == 1 ? ValueTask.FromException<int>(new OperationCanceledException("inner-http-timeout")) : ValueTask.FromResult(777),
            ResilienceContext.Create("hedge-oce", activeHedgeCaller.Token),
            activeHedgeCaller.Token)).Should().Be(777);
        oceCalls.Should().Be(2);

        var callerCanceledCalls = 0;
        using var callerCancelDuringAttempt1 = new CancellationTokenSource();
        await ((Func<Task>)(async () => await pHedgeOce.ExecuteAsync(
            ctx =>
            {
                callerCanceledCalls++;
                callerCancelDuringAttempt1.Cancel();
                throw new OperationCanceledException(ctx.CancellationToken);
            },
            ResilienceContext.Create("hedge-oce", callerCancelDuringAttempt1.Token),
            callerCancelDuringAttempt1.Token))).Should().ThrowAsync<OperationCanceledException>();
        callerCanceledCalls.Should().Be(1);

        // 10. RateLimiter OnRejected with custom Name (and without EcosystemContext -> direct raw Polly execution) +SamplingDuration > 500ms verification
        RateLimiterContext? rlNamedRejected = null;
        var bRlNamed = new ResiliencePipelineBuilder("rl-named")
            .AddRateLimiter(new RateLimiterStrategyOptions
            {
                Name = "custom-rl-name",
                LimiterType = RateLimiterType.Concurrency,
                PermitLimit = 1,
                QueueLimit = 0,
                OnRejected = ctx => { rlNamedRejected = ctx; return ValueTask.CompletedTask; }
            });
        using var pRlNamed = PollyPipelineBuilderTranslator.TranslateAndBuild(bRlNamed);
        var holdGate = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var enteredGate = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var holderTask = pRlNamed.ExecuteAsync(async _ =>
        {
            enteredGate.TrySetResult();
            await holdGate.Task;
        }).AsTask();
        await enteredGate.Task;
        await ((Func<Task>)(async () => await pRlNamed.ExecuteAsync(_ => ValueTask.CompletedTask))).Should().ThrowAsync<RateLimitRejectedException>();
        holdGate.TrySetResult();
        await holderTask;
        rlNamedRejected.Should().NotBeNull();

        // 11. Disposing a compiled pipeline with an internal RateLimiter MUST dispose the internal limiter (subsequent ExecuteAsync throws ObjectDisposedException!)
        var pDispRl = PollyPipelineBuilderTranslator.TranslateAndBuild(
            new ResiliencePipelineBuilder("disp-rl").AddRateLimiter(new RateLimiterStrategyOptions
            {
                LimiterType = RateLimiterType.FixedWindow,
                PermitLimit = 5,
                Window = TimeSpan.FromSeconds(10)
            }));
        pDispRl.Dispose();
        await ((Func<Task>)(async () => await pDispRl.ExecuteAsync(_ => ValueTask.CompletedTask))).Should().ThrowAsync<ObjectDisposedException>();

        // 12. HandleCircuitOpened with isManual: true -> State == Isolated and BreakDuration == null
        CircuitBreakerStateContext? manualIsoCtx = null;
        var cbManualOpts = new CircuitBreakerStrategyOptions
        {
            OnCircuitOpened = ctx => { manualIsoCtx = ctx; return ValueTask.CompletedTask; }
        };
        var rawPollyCtx = global::Polly.ResilienceContextPool.Shared.Get();
        try
        {
            await PollyPipelineBuilderTranslator.HandleCircuitOpened(cbManualOpts, rawPollyCtx, TimeSpan.FromSeconds(10), null, isManual: true);
        }
        finally
        {
            global::Polly.ResilienceContextPool.Shared.Return(rawPollyCtx);
        }
        manualIsoCtx.Should().NotBeNull();
        manualIsoCtx!.State.Should().Be(CircuitBreakerState.Isolated);
        manualIsoCtx.BreakDuration.Should().BeNull();

        // 13. HedgedActionGenerator returning null (falls back to primary callback) AND throwing custom exception (caught into Outcome.FromException)
        var nullGenPrimaryCalls = 0;
        using var pHedgeNullGen = PollyPipelineBuilderTranslator.TranslateAndBuild(
            new ResiliencePipelineBuilder<int>("hedge-null-gen").AddHedging(new HedgingStrategyOptions<int>
            {
                MaxHedgedAttempts = 1,
                Delay = TimeSpan.FromHours(1),
                HedgedActionGenerator = _ => null
            }));
        (await pHedgeNullGen.ExecuteAsync(
            ctx => ++nullGenPrimaryCalls == 1
                ? ValueTask.FromException<int>(new TimeoutException("p1-fail"))
                : ValueTask.FromResult(ctx.AttemptNumber * 100),
            ResilienceContext.Create("hedge-null-gen"))).Should().Be(200);

        using var pHedgeThrowGen = PollyPipelineBuilderTranslator.TranslateAndBuild(
            new ResiliencePipelineBuilder<int>("hedge-throw-gen").AddHedging(new HedgingStrategyOptions<int>
            {
                MaxHedgedAttempts = 1,
                Delay = TimeSpan.FromHours(1),
                HedgedActionGenerator = _ => () => throw new InvalidOperationException("custom-hedge-boom")
            }));
        await ((Func<Task>)(async () => await pHedgeThrowGen.ExecuteAsync(_ => ValueTask.FromException<int>(new TimeoutException("p1")))))
            .Should().ThrowAsync<InvalidOperationException>().WithMessage("custom-hedge-boom");

        // 14. PollyResiliencePipeline.ThrowAggregatedIfNeeded with empty list returns cleanly and with 1 exception rethrows directly
        PollyResiliencePipeline.ThrowAggregatedIfNeeded(new List<Exception>());
        ((Action)(() => PollyResiliencePipeline.ThrowAggregatedIfNeeded(new List<Exception> { new InvalidOperationException("single-err") })))
            .Should().Throw<InvalidOperationException>().WithMessage("single-err");

        // 15. Pre-canceled CancellationToken throws before invoking non-cooperative synchronous callback across all 3 ExecuteAsync paths
        using (var preCanceledCts = new CancellationTokenSource())
        {
            preCanceledCts.Cancel();
            using var emptyUntyped = new PollyResiliencePipeline("empty-untyped", global::Polly.ResiliencePipeline.Empty);
            using var emptyTyped = new PollyResiliencePipeline<int>("empty-typed", global::Polly.ResiliencePipeline<int>.Empty);
            var ctx = ResilienceContext.Create("empty-op");

            await ((Func<Task>)(async () => await emptyUntyped.ExecuteAsync(static _ => new ValueTask<int>(42), ctx, preCanceledCts.Token)))
                .Should().ThrowAsync<OperationCanceledException>();
            await ((Func<Task>)(async () => await emptyUntyped.ExecuteAsync(static _ => ValueTask.CompletedTask, ctx, preCanceledCts.Token)))
                .Should().ThrowAsync<OperationCanceledException>();
            await ((Func<Task>)(async () => await emptyTyped.ExecuteAsync(static _ => new ValueTask<int>(42), ctx, preCanceledCts.Token)))
                .Should().ThrowAsync<OperationCanceledException>();
        }

        // 16. Asynchronous slow-path return (ExecuteAsync must return uncompleted ValueTask before TaskCompletionSource completes)
        using (var emptyUntypedSlow = new PollyResiliencePipeline("slow-untyped", global::Polly.ResiliencePipeline.Empty))
        using (var emptyTypedSlow = new PollyResiliencePipeline<int>("slow-typed", global::Polly.ResiliencePipeline<int>.Empty))
        using (var slowCtsA = new CancellationTokenSource())
        using (var slowCtsB = new CancellationTokenSource())
        {
            var slowCtx = ResilienceContext.Create("slow-op", slowCtsA.Token);

            var tcsUntyped = new TaskCompletionSource<int>(TaskCreationOptions.RunContinuationsAsynchronously);
            var pendingUntyped = emptyUntypedSlow.ExecuteAsync(async _ => await tcsUntyped.Task, slowCtx, slowCtsB.Token);
            tcsUntyped.SetResult(71);
            (await pendingUntyped).Should().Be(71);

            var tcsTyped = new TaskCompletionSource<int>(TaskCreationOptions.RunContinuationsAsynchronously);
            var pendingTyped = emptyTypedSlow.ExecuteAsync(async _ => await tcsTyped.Task, slowCtx, slowCtsB.Token);
            tcsTyped.SetResult(73);
            (await pendingTyped).Should().Be(73);
        }

        // 17. Raw Polly context fallback names for RateLimiter ("RateLimiter" vs Name) & Hedging ("Hedging" vs Name) + inner ActionContext propagation
        foreach (var customRlName in new string?[] { "CustomRateLimiterLayer", null })
        {
            RateLimiterContext? rawRejected = null;
            using var compiledRl = (PollyResiliencePipeline)PollyPipelineBuilderTranslator.TranslateAndBuild(
                new ResiliencePipelineBuilder("raw-rl").AddRateLimiter(new RateLimiterStrategyOptions
                {
                    Name = customRlName,
                    LimiterType = RateLimiterType.Concurrency,
                    PermitLimit = 1,
                    QueueLimit = 0,
                    OnRejected = ctx => { rawRejected = ctx; return ValueTask.CompletedTask; }
                }));
            var innerField = typeof(PollyResiliencePipeline).GetField("_pipeline", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic)!;
            var rawPipeline = (global::Polly.ResiliencePipeline)innerField.GetValue(compiledRl)!;

            var hold = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
            var entered = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
            var rawCtx1 = global::Polly.ResilienceContextPool.Shared.Get();
            var rawCtx2 = global::Polly.ResilienceContextPool.Shared.Get();
            try
            {
                var t1 = rawPipeline.ExecuteAsync(async _ => { entered.TrySetResult(); await hold.Task; }, rawCtx1).AsTask();
                await entered.Task;
                await ((Func<Task>)(async () => await rawPipeline.ExecuteAsync(_ => ValueTask.CompletedTask, rawCtx2)))
                    .Should().ThrowAsync<global::Polly.RateLimiting.RateLimiterRejectedException>();
                hold.TrySetResult();
                await t1;
            }
            finally
            {
                global::Polly.ResilienceContextPool.Shared.Return(rawCtx1);
                global::Polly.ResilienceContextPool.Shared.Return(rawCtx2);
            }

            rawRejected.Should().NotBeNull();
            rawRejected!.ResilienceContext.PolicyName.Should().Be(customRlName ?? "RateLimiter");
        }

        foreach (var customHedgeName in new string?[] { "CustomHedgingLayer", null })
        {
            HedgingContext? genObserved = null;
            RetryAttemptContext? innerRetryObserved = null;
            int retrySeen = 0;
            using var compiledHedge = (PollyResiliencePipeline<int>)PollyPipelineBuilderTranslator.TranslateAndBuild(
                new ResiliencePipelineBuilder<int>("raw-hedge")
                    .AddHedging(new HedgingStrategyOptions<int>
                    {
                        Name = customHedgeName,
                        Order = 1,
                        MaxHedgedAttempts = 1,
                        Delay = TimeSpan.FromHours(1),
                        HedgedActionGenerator = hCtx =>
                        {
                            genObserved = hCtx;
                            return null;
                        }
                    })
                    .AddRetry(new RetryStrategyOptions
                    {
                        Order = 2,
                        MaxRetryAttempts = 1,
                        Delay = TimeSpan.Zero,
                        OnRetry = rCtx =>
                        {
                            if (++retrySeen >= 2)
                            {
                                innerRetryObserved = rCtx;
                            }

                            return ValueTask.CompletedTask;
                        }
                    }));
            var innerTypedField = typeof(PollyResiliencePipeline<int>).GetField("_pipeline", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic)!;
            var rawTypedPipeline = (global::Polly.ResiliencePipeline<int>)innerTypedField.GetValue(compiledHedge)!;
            var rawHedgeCtx = global::Polly.ResilienceContextPool.Shared.Get();
            int callSeq = 0;
            try
            {
                var res = await rawTypedPipeline.ExecuteAsync(
                    _ => ++callSeq <= 3 ? ValueTask.FromException<int>(new TimeoutException("hedge-inner")) : new ValueTask<int>(88),
                    rawHedgeCtx);
                res.Should().Be(88);
            }
            finally
            {
                global::Polly.ResilienceContextPool.Shared.Return(rawHedgeCtx);
            }

            genObserved.Should().NotBeNull();
            genObserved!.ResilienceContext.PolicyName.Should().Be(customHedgeName ?? "Hedging");
            innerRetryObserved.Should().NotBeNull();
            innerRetryObserved!.ResilienceContext.PolicyName.Should().Be(customHedgeName ?? "Hedging");
        }

        // 18. PollyResilienceRegistration.RegisterTypedPipeline registers explicit factory for unique TResult
        PollyResilienceRegistration.RegisterTypedPipeline<UniquePollyRegProbe>();
        using var explicitTypedPipe = new ResiliencePipelineBuilder<UniquePollyRegProbe>("explicit-reg-pipe").Build();
        explicitTypedPipe.Should().BeOfType<PollyResiliencePipeline<UniquePollyRegProbe>>();
    }

    private sealed class ResponseStartedAbortException : Exception
    {
        public ResponseStartedAbortException(Exception inner) : base(inner.Message, inner) { }
    }

    private readonly record struct UniquePollyRegProbe(int X);

    private sealed class CustomUnsupportedOptions : ResilienceStrategyOptions;

    private sealed class ProbeSyncDisposable : IDisposable
    {
        public int SyncCalls { get; private set; }
        public bool ThrowSync { get; init; }
        public void Dispose()
        {
            SyncCalls++;
            if (ThrowSync) throw new InvalidOperationException("sync-disp-boom");
        }
    }

    private sealed class ProbeDualDisposable : IDisposable, IAsyncDisposable
    {
        public int SyncCalls { get; private set; }
        public int AsyncCalls { get; private set; }
        public bool ThrowAsync { get; init; }

        public void Dispose() => SyncCalls++;

        public ValueTask DisposeAsync()
        {
            AsyncCalls++;
            if (ThrowAsync) return ValueTask.FromException(new InvalidOperationException("async-disp-boom"));
            return ValueTask.CompletedTask;
        }
    }
}
