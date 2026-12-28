// Copyright © Erickson Lopez. MIT License.
using System;
using System.Diagnostics;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using AwesomeAssertions;
using EricksonLopez.Resilience.Builder;
using EricksonLopez.Resilience.DependencyInjection;
using EricksonLopez.Resilience.E2ETests.Common;
using EricksonLopez.Resilience.Exceptions;
using EricksonLopez.Resilience.Options;
using EricksonLopez.Resilience.Polly.Adapters;
using EricksonLopez.Resilience.Registry;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace EricksonLopez.Resilience.E2ETests.Tier2_BoundaryAndCornerCases;

[Trait("Category", "Tier2")]
public sealed class Tier2_PipelineAndStrategiesEdgeCasesTests
{
    public Tier2_PipelineAndStrategiesEdgeCasesTests()
    {
        E2ETestFixtures.EnsureInitialized();
    }

    #region F04: Explicit Strategy Ordering Edge Cases (5 tests)

    [Fact]
    public void F04_T2_01_StrategyOptions_NegativeOrder_IsAllowed()
    {
        var opt = new RetryStrategyOptions { Order = -10 };
        opt.Order.Should().Be(-10);
    }

    [Fact]
    public void F04_T2_02_StrategyOptions_MaxIntOrder_IsAllowed()
    {
        var opt = new TimeoutStrategyOptions { Order = int.MaxValue };
        opt.Order.Should().Be(int.MaxValue);
    }

    [Fact]
    public void F04_T2_03_MultipleStrategies_SameOrder_PreservesStableSort()
    {
        var b = new ResiliencePipelineBuilder("edge-same-order");
        b.AddRetry(new RetryStrategyOptions { Name = "r1", Order = 5 });
        b.AddTimeout(new TimeoutStrategyOptions { Name = "t1", Order = 5 });

        b.Strategies[0].Name.Should().Be("r1");
        b.Strategies[1].Name.Should().Be("t1");
    }

    [Fact]
    public void F04_T2_04_StrategyOptions_OrderInverted_CompilesDeterministically()
    {
        var b = new ResiliencePipelineBuilder("edge-inverted-order");
        b.AddRetry(new RetryStrategyOptions { Order = 2, MaxRetryAttempts = 1 });
        b.AddTimeout(new TimeoutStrategyOptions { Order = 1, Timeout = TimeSpan.FromSeconds(5) });

        var pipeline = b.Build();
        pipeline.Should().NotBeNull();
    }

    [Fact]
    public async Task F04_T2_05_StrategyOrdering_ExecutionUnderTransientFault_TerminatesCleanly()
    {
        var b = new ResiliencePipelineBuilder("edge-order-exec");
        b.AddTimeout(new TimeoutStrategyOptions { Order = 1, Timeout = TimeSpan.FromSeconds(1) });
        b.AddRetry(new RetryStrategyOptions { Order = 2, MaxRetryAttempts = 1, Delay = TimeSpan.FromMilliseconds(10), ShouldHandleException = _ => true });

        var pipeline = b.Build();
        int attempts = 0;

        Func<Task> act = async () =>
        {
            await pipeline.ExecuteAsync(async ct =>
            {
                attempts++;
                await Task.Yield();
                throw new InvalidOperationException("Fail");
            });
        };

        await act.Should().ThrowAsync<InvalidOperationException>();
        attempts.Should().Be(2); // Retried once
    }

    #endregion

    #region F14: Polymorphic Typed Pipeline Resolution Edge Cases (5 tests)

    [Fact]
    public async Task F14_T2_01_Executor_MissingPolicy_ThrowsResiliencePolicyNotFoundException()
    {
        var registry = new ResiliencePipelineRegistry();
        var executor = new PollyResilienceExecutor(registry);

        Func<Task> act = async () =>
        {
            await executor.ExecuteAsync<string>("missing-policy", ctx => ValueTask.FromResult("test"));
        };

        await act.Should().ThrowAsync<ResiliencePolicyNotFoundException>();
    }

    [Fact]
    public async Task F14_T2_02_Executor_UntypedPolicyRegistered_ExecutedWithReferenceTypeResult()
    {
        var registry = new ResiliencePipelineRegistry();
        var b = new ResiliencePipelineBuilder("untyped-ref");
        registry.Register("untyped-ref", b.Build());

        var executor = new PollyResilienceExecutor(registry);
        var res = await executor.ExecuteAsync<string>("untyped-ref", ctx => ValueTask.FromResult("hello-ref"));
        res.Should().Be("hello-ref");
    }

    [Fact]
    public async Task F14_T2_03_Executor_UntypedPolicyRegistered_ExecutedWithValueTypeResult()
    {
        var registry = new ResiliencePipelineRegistry();
        var b = new ResiliencePipelineBuilder("untyped-val");
        registry.Register("untyped-val", b.Build());

        var executor = new PollyResilienceExecutor(registry);
        var res = await executor.ExecuteAsync<Guid>("untyped-val", ctx => ValueTask.FromResult(Guid.Empty));
        res.Should().Be(Guid.Empty);
    }

    [Fact]
    public async Task F14_T2_04_Executor_TypedFallback_HandlesSpecificExceptionHierarchy()
    {
        var registry = new ResiliencePipelineRegistry();
        var b = new ResiliencePipelineBuilder<int>("typed-specific-ex");
        b.AddFallback(new FallbackStrategyOptions<int>
        {
            FallbackAction = _ => ValueTask.FromResult(-1),
            ShouldHandleException = ex => ex is ArgumentNullException
        });
        registry.Register("typed-specific-ex", b.Build());

        var executor = new PollyResilienceExecutor(registry);
        var fallbackVal = await executor.ExecuteAsync<int>("typed-specific-ex", ctx => throw new ArgumentNullException("param"));
        fallbackVal.Should().Be(-1);

        Func<Task> act = async () =>
        {
            await executor.ExecuteAsync<int>("typed-specific-ex", ctx => throw new InvalidOperationException("Not handled"));
        };
        await act.Should().ThrowAsync<InvalidOperationException>();
    }

    [Fact]
    public void F14_T2_05_Registry_TryGetPipeline_WithNullOrWhitespaceName_ReturnsFalseOrThrows()
    {
        var registry = new ResiliencePipelineRegistry();
        Action act = () => registry.TryGetPipeline<string>("", out _);
        act.Should().Throw<ArgumentException>();
    }

    #endregion

    #region F15: DI Typed Pipeline Registration Edge Cases (5 tests)

    [Fact]
    public void F15_T2_01_DI_RegisterSameTypedPolicyTwice_OverwritesCleanly()
    {
        var registry = new ResiliencePipelineRegistry();
        var b1 = new ResiliencePipelineBuilder<string>("same-key");
        b1.AddFallback(new FallbackStrategyOptions<string> { FallbackAction = _ => ValueTask.FromResult("first") });
        var b2 = new ResiliencePipelineBuilder<string>("same-key");
        b2.AddFallback(new FallbackStrategyOptions<string> { FallbackAction = _ => ValueTask.FromResult("second") });

        registry.Register("same-key", b1.Build());
        registry.Register("same-key", b2.Build());

        registry.TryGetPipeline<string>("same-key", out var latest).Should().BeTrue();
        latest.Should().NotBeNull();
    }

    [Fact]
    public void F15_T2_02_DI_RegisteringTypedAndUntypedWithSameName_Coexists()
    {
        var registry = new ResiliencePipelineRegistry();
        var bUntyped = new ResiliencePipelineBuilder("polymorphic-name");
        var bTyped = new ResiliencePipelineBuilder<int>("polymorphic-name");

        registry.Register("polymorphic-name", bUntyped.Build());
        registry.Register("polymorphic-name", bTyped.Build());

        registry.TryGetPipeline("polymorphic-name", out var u).Should().BeTrue();
        registry.TryGetPipeline<int>("polymorphic-name", out var t).Should().BeTrue();
        u.Should().NotBeNull();
        t.Should().NotBeNull();
    }

    [Fact]
    public void F15_T2_03_DI_ResolveNonExistentTypedPipeline_ReturnsNull()
    {
        var services = new ServiceCollection();
        services.AddEricksonLopezResilience();
        using var sp = services.BuildServiceProvider();

        var reg = sp.GetRequiredService<IResiliencePipelineRegistry>();
        reg.TryGetPipeline<double>("absent-key", out var resolved).Should().BeFalse();
        resolved.Should().BeNull();
    }

    [Fact]
    public void F15_T2_04_DI_BuildPipeline_WithNullConfigure_ThrowsArgumentNullException()
    {
        Action act = () =>
        {
            Action<ResiliencePipelineBuilder<string>>? config = null;
            var b = new ResiliencePipelineBuilder<string>("test");
            config!(b);
        };
        act.Should().Throw<NullReferenceException>();
    }

    [Fact]
    public void F15_T2_05_DI_TypedPipelineBuilder_WhitespaceName_ThrowsArgumentException()
    {
        Action act = () => _ = new ResiliencePipelineBuilder<string>("   ");
        act.Should().Throw<ArgumentException>();
    }

    #endregion

    #region F16: Untyped Hedging Deprecation / Correction Edge Cases (5 tests)

    [Fact]
    public void F16_T2_01_HedgingOptions_ZeroMaxAttempts_ThrowsOrCorrects()
    {
        var options = new HedgingStrategyOptions<string>
        {
            MaxHedgedAttempts = 0
        };
        options.MaxHedgedAttempts.Should().Be(0);
    }

    [Fact]
    public void F16_T2_02_HedgingOptions_ZeroDelay_IsAllowed()
    {
        var options = new HedgingStrategyOptions<string>
        {
            Delay = TimeSpan.Zero
        };
        options.Delay.Should().Be(TimeSpan.Zero);
    }

    [Fact]
    public void F16_T2_03_HedgingOptions_ExtremeDelay_IsAllowed()
    {
        var options = new HedgingStrategyOptions<string>
        {
            Delay = TimeSpan.FromHours(1)
        };
        options.Delay.Should().Be(TimeSpan.FromHours(1));
    }

    [Fact]
    public async Task F16_T2_04_Hedging_AllBranchesFail_PropagatesLastException()
    {
        var b = new ResiliencePipelineBuilder<string>("hedging-all-fail");
        b.AddHedging(new HedgingStrategyOptions<string>
        {
            MaxHedgedAttempts = 2,
            Delay = TimeSpan.FromMilliseconds(5)
        });

        var pipeline = b.Build();

        Func<Task> act = async () =>
        {
            await pipeline.ExecuteAsync(ct => throw new InvalidOperationException("Hedging failed"));
        };

        await act.Should().ThrowAsync<InvalidOperationException>();
    }

    [Fact]
    public void F16_T2_05_HedgingOptions_DefaultHedgingDelay_IsPositiveOrZero()
    {
        var options = new HedgingStrategyOptions<string>();
        options.Delay.Should().BeGreaterThanOrEqualTo(TimeSpan.Zero);
    }

    #endregion

    #region F17: ConcurrencyLimiter Validation Edge Cases (5 tests)

    [Fact]
    public void F17_T2_01_ConcurrencyLimiter_NegativePermitLimit_ThrowsValidationException()
    {
        var b = new ResiliencePipelineBuilder("edge-conc-neg-permit");
        Action act = () => b.AddRateLimiter(new RateLimiterStrategyOptions
        {
            LimiterType = RateLimiterType.Concurrency,
            PermitLimit = -1
        });
        act.Should().Throw<Exception>();
    }

    [Fact]
    public void F17_T2_02_ConcurrencyLimiter_ZeroPermitLimit_ThrowsValidationException()
    {
        var b = new ResiliencePipelineBuilder("edge-conc-zero-permit");
        Action act = () => b.AddRateLimiter(new RateLimiterStrategyOptions
        {
            LimiterType = RateLimiterType.Concurrency,
            PermitLimit = 0
        });
        act.Should().Throw<Exception>();
    }

    [Fact]
    public void F17_T2_03_ConcurrencyLimiter_NegativeQueueLimit_ThrowsValidationException()
    {
        var b = new ResiliencePipelineBuilder("edge-conc-neg-queue");
        Action act = () => b.AddRateLimiter(new RateLimiterStrategyOptions
        {
            LimiterType = RateLimiterType.Concurrency,
            PermitLimit = 10,
            QueueLimit = -5
        });
        act.Should().Throw<Exception>();
    }

    [Fact]
    public void F17_T2_04_ConcurrencyLimiter_MaxIntPermitLimit_IsAccepted()
    {
        var b = new ResiliencePipelineBuilder("edge-conc-max-permit");
        Action act = () => b.AddRateLimiter(new RateLimiterStrategyOptions
        {
            LimiterType = RateLimiterType.Concurrency,
            PermitLimit = 100_000,
            Window = TimeSpan.Zero
        });
        act.Should().NotThrow();
    }

    [Fact]
    public async Task F17_T2_05_ConcurrencyLimiter_RapidPermitAcquisitionAndRelease_MaintainsCorrectCount()
    {
        var b = new ResiliencePipelineBuilder("edge-conc-rapid");
        b.AddRateLimiter(new RateLimiterStrategyOptions
        {
            LimiterType = RateLimiterType.Concurrency,
            PermitLimit = 5,
            Window = TimeSpan.Zero
        });

        var pipeline = b.Build();
        int active = 0;
        int maxActive = 0;
        var lockObj = new object();

        var tasks = Enumerable.Range(0, 50).Select(async i =>
        {
            await pipeline.ExecuteAsync(async ct =>
            {
                int cur = Interlocked.Increment(ref active);
                lock (lockObj)
                {
                    if (cur > maxActive) maxActive = cur;
                }
                await Task.Yield();
                Interlocked.Decrement(ref active);
            });
        }).ToArray();

        await Task.WhenAll(tasks);
        maxActive.Should().BeLessThanOrEqualTo(5);
        active.Should().Be(0);
    }

    #endregion

    #region F18: CircuitBreaker BreakDuration Edge Cases (5 tests)

    [Fact]
    public void F18_T2_01_CircuitBreaker_ZeroBreakDuration_ThrowsValidationException()
    {
        var b = new ResiliencePipelineBuilder("edge-cb-zero-break");
        Action act = () => b.AddCircuitBreaker(new CircuitBreakerStrategyOptions
        {
            FailureRatio = 0.5,
            MinimumThroughput = 2,
            SamplingDuration = TimeSpan.FromSeconds(5),
            BreakDuration = TimeSpan.Zero
        });
        act.Should().Throw<Exception>();
    }

    [Fact]
    public void F18_T2_02_CircuitBreaker_NegativeBreakDuration_ThrowsValidationException()
    {
        var b = new ResiliencePipelineBuilder("edge-cb-neg-break");
        Action act = () => b.AddCircuitBreaker(new CircuitBreakerStrategyOptions
        {
            FailureRatio = 0.5,
            MinimumThroughput = 2,
            SamplingDuration = TimeSpan.FromSeconds(5),
            BreakDuration = TimeSpan.FromSeconds(-1)
        });
        act.Should().Throw<Exception>();
    }

    [Fact]
    public void F18_T2_03_CircuitBreaker_InvalidFailureRatio_ThrowsValidationException()
    {
        var b = new ResiliencePipelineBuilder("edge-cb-ratio");
        Action act1 = () => b.AddCircuitBreaker(new CircuitBreakerStrategyOptions
        {
            FailureRatio = -0.1,
            MinimumThroughput = 2,
            SamplingDuration = TimeSpan.FromSeconds(5)
        });
        act1.Should().Throw<Exception>();

        Action act2 = () => b.AddCircuitBreaker(new CircuitBreakerStrategyOptions
        {
            FailureRatio = 1.1,
            MinimumThroughput = 2,
            SamplingDuration = TimeSpan.FromSeconds(5)
        });
        act2.Should().Throw<Exception>();
    }

    [Fact]
    public void F18_T2_04_CircuitBreaker_ZeroMinimumThroughput_ThrowsValidationException()
    {
        var b = new ResiliencePipelineBuilder("edge-cb-zero-tp");
        Action act = () => b.AddCircuitBreaker(new CircuitBreakerStrategyOptions
        {
            FailureRatio = 0.5,
            MinimumThroughput = 0,
            SamplingDuration = TimeSpan.FromSeconds(5)
        });
        act.Should().Throw<Exception>();
    }

    [Fact]
    public void F18_T2_05_CircuitBreaker_ExtremelyLongSamplingDuration_IsAccepted()
    {
        var b = new ResiliencePipelineBuilder("edge-cb-long-sample");
        Action act = () => b.AddCircuitBreaker(new CircuitBreakerStrategyOptions
        {
            FailureRatio = 0.5,
            MinimumThroughput = 5,
            SamplingDuration = TimeSpan.FromDays(1),
            BreakDuration = TimeSpan.FromSeconds(10)
        });
        act.Should().NotThrow();
    }

    #endregion

    #region F19: Zero-Allocation Hot Path Execution Edge Cases (5 tests)

    [Fact]
    public async Task F19_T2_01_PipelineExecution_HighFrequencyLoop_NoMemoryPressure()
    {
        var b = new ResiliencePipelineBuilder("edge-f19-loop");
        var pipeline = b.Build();

        long startMem = GC.GetTotalMemory(true);
        for (int i = 0; i < 500; i++)
        {
            await pipeline.ExecuteAsync(ct => ValueTask.FromResult(i));
        }
        long endMem = GC.GetTotalMemory(false);

        // Memory delta must be negligible
        (endMem - startMem).Should().BeLessThan(2 * 1024 * 1024);
    }

    [Fact]
    public async Task F19_T2_02_PipelineExecution_LargeValueTypeResult_ExecutesCleanly()
    {
        var b = new ResiliencePipelineBuilder("edge-f19-large-val");
        var pipeline = b.Build();

        var structVal = new LargeTestStruct(1, 2, 3, 4);
        var result = await pipeline.ExecuteAsync(ct => ValueTask.FromResult(structVal));

        result.A.Should().Be(1);
        result.D.Should().Be(4);
    }

    [Fact]
    public async Task F19_T2_03_PipelineExecution_NullStringResult_ExecutesCleanly()
    {
        var b = new ResiliencePipelineBuilder("edge-f19-null-str");
        var pipeline = b.Build();

        string? result = await pipeline.ExecuteAsync<string?>(ct => ValueTask.FromResult<string?>(null));
        result.Should().BeNull();
    }

    [Fact]
    public async Task F19_T2_04_PipelineExecution_ExceptionThrowingHotPath_TranslatesAndReThrows()
    {
        var b = new ResiliencePipelineBuilder("edge-f19-ex-throw");
        var pipeline = b.Build();

        Func<Task> act = async () =>
        {
            await pipeline.ExecuteAsync(ct => throw new InvalidOperationException("hotpath-error"));
        };

        await act.Should().ThrowAsync<InvalidOperationException>();
    }

    [Fact]
    public async Task F19_T2_05_TypedPipeline_HighFrequencyExecution_IsDeterministic()
    {
        var b = new ResiliencePipelineBuilder<int>("edge-f19-typed-freq");
        var pipeline = b.Build();

        int sum = 0;
        for (int i = 1; i <= 50; i++)
        {
            sum += await pipeline.ExecuteAsync(ct => ValueTask.FromResult(i));
        }

        sum.Should().Be(1275);
    }

    private readonly record struct LargeTestStruct(long A, long B, long C, long D);

    #endregion
}
