// Copyright © Erickson Lopez. MIT License.
using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Linq;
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

/// <summary>
/// Challenger M2.1 Empirical Adversarial Stress Suite.
/// Stress-tests Strategy Execution Order Inversion, Parallel Hedging Attempt Race Conditions,
/// Concurrent Disposal Under Heavy Load, and Attack Invariants.
/// </summary>
public sealed class Milestone2Challenger1StressTests
{
    static Milestone2Challenger1StressTests()
    {
        PollyResilienceRegistration.Initialize();
        PollyResilienceRegistration.RegisterTypedPipeline<string>();
        PollyResilienceRegistration.RegisterTypedPipeline<int>();
    }

    #region 1. Strategy Execution Order Inversion Stress

    [Fact]
    public async Task OrderInversion_RateLimiterOrder1_RetryOrder2_AddedInReverseOrder_PermitOnlyDeductedOnceForRetries()
    {
        // Attack setup: Add Retry (Order=2) FIRST, RateLimiter (Order=1) SECOND.
        // If Order is respected:
        //   RateLimiter is outermost (Order=1). It acquires 1 permit for the root operation.
        //   Retry is innermost (Order=2). Its internal retries execute WITHIN the already-acquired permit.
        //   With PermitLimit = 1 and 3 retry attempts, the operation must SUCCEED because RateLimiter is outermost.
        // If Order was ignored (addition order governed):
        //   Retry would be outermost and RateLimiter innermost.
        //   Attempt 1 would consume the single permit. Attempt 2 (the first retry) would ask RateLimiter
        //   for another permit, get rejected immediately with RateLimitRejectedException, and FAIL.

        var builder = new ResiliencePipelineBuilder("rate-retry-order-1-2");
        var attempts = 0;

        // Adding Retry FIRST (Order = 2)
        builder.AddRetry(new RetryStrategyOptions
        {
            Order = 2,
            MaxRetryAttempts = 3,
            Delay = TimeSpan.FromMilliseconds(5),
            BackoffType = BackoffType.Constant,
            ShouldHandleException = _ => true
        });

        // Adding RateLimiter SECOND (Order = 1)
        builder.AddRateLimiter(new RateLimiterStrategyOptions
        {
            Order = 1,
            LimiterType = RateLimiterType.FixedWindow,
            PermitLimit = 1,
            QueueLimit = 0,
            Window = TimeSpan.FromSeconds(10)
        });

        var pipeline = PollyPipelineBuilderTranslator.TranslateAndBuild(builder);
        var context = ResilienceContext.Create("rate-retry-order-1-2");

        var result = await pipeline.ExecuteAsync(async ctx =>
        {
            var currentAttempt = Interlocked.Increment(ref attempts);
            if (currentAttempt < 3)
            {
                await Task.Yield();
                throw new InvalidOperationException($"Attempt {currentAttempt} failed transiently");
            }

            return "success_after_retries";
        }, context);

        result.Should().Be("success_after_retries");
        attempts.Should().Be(3);
    }

    [Fact]
    public async Task OrderInversion_RetryOrder1_RateLimiterOrder2_AddedInReverseOrder_EachRetryRequiresPermitAndIsRejected()
    {
        // Counter-attack setup: Add RateLimiter (Order=2) FIRST, Retry (Order=1) SECOND.
        // If Order is respected:
        //   Retry is outermost (Order=1). RateLimiter is innermost (Order=2).
        //   Each retry attempt must pass through RateLimiter.
        //   Since PermitLimit = 1 and QueueLimit = 0, attempt 1 consumes the permit,
        //   and attempt 2 is immediately rejected with RateLimitRejectedException!

        var builder = new ResiliencePipelineBuilder("rate-retry-order-2-1");
        var attempts = 0;

        // Adding RateLimiter FIRST (Order = 2)
        builder.AddRateLimiter(new RateLimiterStrategyOptions
        {
            Order = 2,
            LimiterType = RateLimiterType.FixedWindow,
            PermitLimit = 1,
            QueueLimit = 0,
            Window = TimeSpan.FromSeconds(10)
        });

        // Adding Retry SECOND (Order = 1)
        builder.AddRetry(new RetryStrategyOptions
        {
            Order = 1,
            MaxRetryAttempts = 3,
            Delay = TimeSpan.FromMilliseconds(5),
            BackoffType = BackoffType.Constant,
            // Do NOT handle RateLimitRejectedException so it surfaces
            ShouldHandleException = ex => ex is InvalidOperationException
        });

        var pipeline = PollyPipelineBuilderTranslator.TranslateAndBuild(builder);
        var context = ResilienceContext.Create("rate-retry-order-2-1");

        Func<Task> act = async () =>
        {
            await pipeline.ExecuteAsync(async ctx =>
            {
                Interlocked.Increment(ref attempts);
                await Task.Yield();
                throw new InvalidOperationException("Fail to trigger retry");
            }, context);
        };

        // When Retry (Order=1) retries, attempt 2 hits RateLimiter (Order=2) and is rejected!
        await act.Should().ThrowAsync<RateLimitRejectedException>();
        attempts.Should().Be(1);
    }

    [Fact]
    public async Task OrderInversion_TypedPipeline_RateLimiterOrder1_RetryOrder2_ReverseAddition_Succeeds()
    {
        // Same test on generic/typed pipeline: ResiliencePipelineBuilder<string>
        var builder = new ResiliencePipelineBuilder<string>("typed-rate-retry-order-1-2");
        var attempts = 0;

        builder.AddRetry(new RetryStrategyOptions
        {
            Order = 2,
            MaxRetryAttempts = 3,
            Delay = TimeSpan.FromMilliseconds(5),
            BackoffType = BackoffType.Constant,
            ShouldHandleException = _ => true
        });

        builder.AddRateLimiter(new RateLimiterStrategyOptions
        {
            Order = 1,
            LimiterType = RateLimiterType.FixedWindow,
            PermitLimit = 1,
            QueueLimit = 0,
            Window = TimeSpan.FromSeconds(10)
        });

        var pipeline = PollyPipelineBuilderTranslator.TranslateAndBuild(builder);
        var context = ResilienceContext.Create("typed-rate-retry-order-1-2");

        var result = await pipeline.ExecuteAsync(async ctx =>
        {
            var cur = Interlocked.Increment(ref attempts);
            if (cur < 3)
            {
                await Task.Yield();
                throw new InvalidOperationException($"Attempt {cur} failed");
            }
            return "typed_success";
        }, context);

        result.Should().Be("typed_success");
        attempts.Should().Be(3);
    }

    [Fact]
    public async Task OrderInversion_TimeoutOrder1_RetryOrder2_AddedInReverseOrder_TimeoutAbortsRetries()
    {
        // Timeout (Order = 1) outermost vs Retry (Order = 2) innermost
        // Added in reverse order: Retry added FIRST, Timeout added SECOND.
        var builder = new ResiliencePipelineBuilder("timeout-retry-order-inversion");
        var attempts = 0;

        builder.AddRetry(new RetryStrategyOptions
        {
            Order = 2,
            MaxRetryAttempts = 10,
            Delay = TimeSpan.FromMilliseconds(40),
            BackoffType = BackoffType.Constant,
            ShouldHandleException = _ => true
        });

        builder.AddTimeout(new TimeoutStrategyOptions
        {
            Order = 1,
            Timeout = TimeSpan.FromMilliseconds(65)
        });

        var pipeline = PollyPipelineBuilderTranslator.TranslateAndBuild(builder);
        var context = ResilienceContext.Create("timeout-retry-order-inversion");

        Func<Task> act = async () =>
        {
            await pipeline.ExecuteAsync(async ctx =>
            {
                Interlocked.Increment(ref attempts);
                await Task.Delay(35, ctx.CancellationToken).ConfigureAwait(false);
                throw new InvalidOperationException("Fail to retry");
            }, context);
        };

        await act.Should().ThrowAsync<ResilienceTimeoutException>();
        // Overall timeout at 65ms aborts retries before attempt 3 can finish
        attempts.Should().BeInRange(1, 2);
    }

    [Fact]
    public async Task OrderInversion_RetryOrder1_TimeoutOrder2_AddedInReverseOrder_EachRetryGetsFreshTimeout()
    {
        // Retry (Order = 1) outermost vs Timeout (Order = 2) innermost
        // Added in reverse order: Timeout added FIRST, Retry added SECOND.
        // Each retry attempt gets its own fresh 50ms timeout window.
        // Since each attempt takes 25ms (< 50ms), each attempt finishes normally and retries occur.
        var builder = new ResiliencePipelineBuilder("retry-outer-timeout-inner");
        var attempts = 0;

        // Timeout FIRST, but Order = 2 (innermost)
        builder.AddTimeout(new TimeoutStrategyOptions
        {
            Order = 2,
            Timeout = TimeSpan.FromMilliseconds(200)
        });

        // Retry SECOND, but Order = 1 (outermost)
        builder.AddRetry(new RetryStrategyOptions
        {
            Order = 1,
            MaxRetryAttempts = 3,
            Delay = TimeSpan.FromMilliseconds(5),
            BackoffType = BackoffType.Constant,
            ShouldHandleException = _ => true
        });

        var pipeline = PollyPipelineBuilderTranslator.TranslateAndBuild(builder);
        var context = ResilienceContext.Create("retry-outer-timeout-inner");

        var result = await pipeline.ExecuteAsync(async ctx =>
        {
            var count = Interlocked.Increment(ref attempts);
            // 80ms per attempt is safely under the 200ms timeout of each individual attempt (3 * 80ms = 240ms > 200ms)
            await Task.Delay(80, ctx.CancellationToken).ConfigureAwait(false);
            if (count < 3)
            {
                throw new InvalidOperationException("Fail to retry");
            }
            return "all_retries_completed_safely";
        }, context);

        result.Should().Be("all_retries_completed_safely");
        attempts.Should().Be(3);
    }

    [Fact]
    public async Task OrderInversion_ArbitraryAndNegativeOrders_StrictlyAscendingExecution()
    {
        // Configure 4 strategies with non-sequential and negative orders:
        // Order values: -100, -5, 42, 999.
        // Addition order: 999 (Retry 2), -5 (Retry 1), 42 (RateLimiter), -100 (Timeout).
        // Desired outermost to innermost wrapping:
        //   Outermost: Timeout (Order = -100)
        //   2nd: Retry 1 (Order = -5)
        //   3rd: RateLimiter (Order = 42)
        //   Innermost: Retry 2 (Order = 999)

        var builder = new ResiliencePipelineBuilder("extreme-ordering-pipeline");
        var executionTrace = new ConcurrentQueue<string>();

        // 1. Added 1st, Order = 999 (Innermost)
        builder.AddRetry(new RetryStrategyOptions
        {
            Order = 999,
            Name = "Retry-Innermost",
            MaxRetryAttempts = 1,
            Delay = TimeSpan.FromMilliseconds(1),
            OnRetry = _ =>
            {
                executionTrace.Enqueue("Retry-Innermost-OnRetry");
                return ValueTask.CompletedTask;
            },
            ShouldHandleException = _ => true
        });

        // 2. Added 2nd, Order = -5 (2nd Outermost)
        builder.AddRetry(new RetryStrategyOptions
        {
            Order = -5,
            Name = "Retry-Outer",
            MaxRetryAttempts = 1,
            Delay = TimeSpan.FromMilliseconds(1),
            OnRetry = _ =>
            {
                executionTrace.Enqueue("Retry-Outer-OnRetry");
                return ValueTask.CompletedTask;
            },
            ShouldHandleException = _ => true
        });

        // 3. Added 3rd, Order = 42 (3rd Outermost)
        builder.AddRateLimiter(new RateLimiterStrategyOptions
        {
            Order = 42,
            Name = "Limiter-Mid",
            LimiterType = RateLimiterType.FixedWindow,
            PermitLimit = 100,
            Window = TimeSpan.FromSeconds(10)
        });

        // 4. Added 4th, Order = -100 (Outermost)
        builder.AddTimeout(new TimeoutStrategyOptions
        {
            Order = -100,
            Name = "Timeout-Outermost",
            Timeout = TimeSpan.FromSeconds(5)
        });

        var pipeline = PollyPipelineBuilderTranslator.TranslateAndBuild(builder);
        var context = ResilienceContext.Create("extreme-ordering-pipeline");

        var attempts = 0;
        await pipeline.ExecuteAsync(async ctx =>
        {
            var count = Interlocked.Increment(ref attempts);
            if (count == 1)
            {
                await Task.Yield();
                throw new InvalidOperationException("Trigger inner retry");
            }
            return 100;
        }, context);

        // Retry-Innermost (Order=999) handles the exception first, before Retry-Outer (Order=-5)
        // because Retry-Innermost wraps the operation directly!
        executionTrace.Should().Contain("Retry-Innermost-OnRetry");
        attempts.Should().Be(2);
    }

    #endregion

    #region 2. Parallel Hedging Attempt Race Condition Stress

    [Fact]
    public async Task Hedging_250ConcurrentHedgedExecutions_AttemptIsolationAndImmutability()
    {
        // Stress test: 250 concurrent hedged executions.
        // Hedging configuration: MaxHedgedAttempts = 3, Delay = 10ms.
        // Each execution:
        //   Attempt 1 has artificial delay of 35ms -> triggers parallel speculative branch Attempt 2 at t=10ms!
        //   Attempt 1 subsequently throws TimeoutException.
        //   Attempt 2 completes quickly (5ms) and succeeds.
        // Invariant:
        //   1. Each execution branch must see its own context without corruption.
        //   2. ResilienceContext.AttemptNumber must remain strictly isolated.
        //   3. The caller's root ResilienceContext must NOT be mutated.

        var builder = new ResiliencePipelineBuilder<string>("hedging-stress-pipeline");
        builder.AddHedging(new HedgingStrategyOptions<string>
        {
            MaxHedgedAttempts = 3,
            Delay = TimeSpan.FromMilliseconds(10),
            ShouldHandleException = ex => ex is TimeoutException
        });

        var pipeline = PollyPipelineBuilderTranslator.TranslateAndBuild(builder);

        const int concurrency = 250;
        var observedRootAttemptNumbers = new ConcurrentBag<int>();
        var observedOperationAttemptNumbers = new ConcurrentBag<(int OpId, int AttemptNumber)>();
        var results = new ConcurrentBag<string>();

        var tasks = Enumerable.Range(0, concurrency).Select(async i =>
        {
            await Task.Yield();
            var rootContext = ResilienceContext.Create("hedging-stress-pipeline", 1);
            var opAttemptCounter = 0;

            try
            {
                var result = await pipeline.ExecuteAsync(async ctx =>
                {
                    var attemptSeq = Interlocked.Increment(ref opAttemptCounter);
                    observedOperationAttemptNumbers.Add((i, ctx.AttemptNumber));

                    if (attemptSeq == 1)
                    {
                        // Artificial delay to spawn speculative parallel attempt 2
                        await Task.Delay(35, ctx.CancellationToken).ConfigureAwait(false);
                        throw new TimeoutException($"Attempt 1 timed out for op {i}");
                    }

                    // Parallel branch completes fast
                    await Task.Delay(5, ctx.CancellationToken).ConfigureAwait(false);
                    return $"Success-Op-{i}";
                }, rootContext).ConfigureAwait(false);

                results.Add(result);
                observedRootAttemptNumbers.Add(rootContext.AttemptNumber);
            }
            catch (Exception ex)
            {
                results.Add($"Failed: {ex.Message}");
            }
        });

        await Task.WhenAll(tasks);

        // Assert all 250 operations succeeded via hedged branch
        results.Count.Should().Be(concurrency);
        results.Should().AllSatisfy(r => r.Should().StartWith("Success-Op-"));

        // Caller root context attempt number must NEVER be mutated (always 1)
        observedRootAttemptNumbers.Should().AllSatisfy(n => n.Should().Be(1));

        // Total attempts executed must be >= 500 (attempt 1 + parallel attempt 2 for each op)
        observedOperationAttemptNumbers.Count.Should().BeGreaterThanOrEqualTo(concurrency * 2);
    }

    [Fact]
    public void ResilienceContext_AttemptNumber_ImmutableAndThreadSafeSnapshotting()
    {
        // Verify that ResilienceContext is immutable regarding AttemptNumber:
        // Calling WithAttemptNumber does not mutate the instance and produces an independent snapshot.
        var rootContext = ResilienceContext.Create("policy", 1);
        rootContext.SetProperty("Key1", "Value1");

        const int threadCount = 1000;
        var snapshotResults = new ConcurrentBag<(int Requested, int Observed, string? PropVal)>();

        Parallel.For(0, threadCount, idx =>
        {
            var attempt = idx + 2;
            var snapshot = rootContext.WithAttemptNumber(attempt);
            snapshot.TryGetProperty<string>("Key1", out var prop);
            snapshotResults.Add((attempt, snapshot.AttemptNumber, prop));
        });

        // Root context untouched
        rootContext.AttemptNumber.Should().Be(1);

        // Every snapshot has exact requested attempt and preserved properties
        snapshotResults.Count.Should().Be(threadCount);
        foreach (var (requested, observed, propVal) in snapshotResults)
        {
            observed.Should().Be(requested);
            propVal.Should().Be("Value1");
        }
    }

    #endregion

    #region 3. Concurrent Disposal Stress

    [Fact]
    public async Task ConcurrentDisposal_HighVolumeExecutionsUnderContinuousDisposal_NoDeadlockOrCrash()
    {
        // Stress test: 200 operations executing while background threads call Dispose() and DisposeAsync()
        // simultaneously.
        // Invariants:
        //   - No deadlocks.
        //   - No NullReferenceException or unhandled memory corruption.
        //   - Disposed tracked limiters throw expected ObjectDisposedException or RateLimitRejectedException
        //     without crashing the host process.
        //   - Dispose() is safe and idempotent under concurrent callers.

        var builder = new ResiliencePipelineBuilder("concurrent-disposal-pipeline");
        builder.AddRateLimiter(new RateLimiterStrategyOptions
        {
            LimiterType = RateLimiterType.TokenBucket,
            PermitLimit = 50,
            QueueLimit = 25,
            Window = TimeSpan.FromSeconds(1)
        });

        var pipeline = PollyPipelineBuilderTranslator.TranslateAndBuild(builder);

        var completedCount = 0;
        var rejectedOrDisposedCount = 0;

        // Launch 200 operations
        var executionTasks = Enumerable.Range(0, 200).Select(async i =>
        {
            await Task.Yield();
            try
            {
                await pipeline.ExecuteAsync(async ctx =>
                {
                    await Task.Delay(Random.Shared.Next(1, 10), ctx.CancellationToken).ConfigureAwait(false);
                    return i;
                }, ResilienceContext.Create("concurrent-disposal-pipeline")).ConfigureAwait(false);

                Interlocked.Increment(ref completedCount);
            }
            catch (Exception ex) when (ex is ObjectDisposedException or RateLimitRejectedException or OperationCanceledException)
            {
                Interlocked.Increment(ref rejectedOrDisposedCount);
            }
        }).ToArray();

        // Concurrently dispose from 20 background threads
        var disposalTasks = Enumerable.Range(0, 20).Select(async i =>
        {
            await Task.Delay(Random.Shared.Next(2, 8)).ConfigureAwait(false);
            if (i % 2 == 0)
            {
                pipeline.Dispose();
            }
            else
            {
                await pipeline.DisposeAsync().ConfigureAwait(false);
            }
        }).ToArray();

        await Task.WhenAll(executionTasks.Concat(disposalTasks));

        // Ensure all finished cleanly
        (completedCount + rejectedOrDisposedCount).Should().Be(200);

        // Subsequent calls to Dispose must remain idempotent and non-throwing
        pipeline.Dispose();
        await pipeline.DisposeAsync();
    }

    [Fact]
    public async Task ConcurrentDisposal_RegistryCascadingDisposal_ThreadSafeUnderLoad()
    {
        var registry = new ResiliencePipelineRegistry();

        for (var i = 0; i < 20; i++)
        {
            var b = new ResiliencePipelineBuilder($"pipeline-{i}");
            b.AddRateLimiter(new RateLimiterStrategyOptions { PermitLimit = 10, Window = TimeSpan.FromSeconds(5) });
            registry.Register($"pipeline-{i}", PollyPipelineBuilderTranslator.TranslateAndBuild(b));
        }

        var cts = new CancellationTokenSource(TimeSpan.FromSeconds(5));
        var lookupSuccess = 0;
        var lookupFailed = 0;

        var runnerTasks = Enumerable.Range(0, 100).Select(async i =>
        {
            await Task.Yield();
            var key = $"pipeline-{i % 20}";
            if (registry.TryGetPipeline(key, out var pipe))
            {
                try
                {
                    await pipe.ExecuteAsync(static ct => ValueTask.FromResult(1), cts.Token).ConfigureAwait(false);
                    Interlocked.Increment(ref lookupSuccess);
                }
                catch (Exception)
                {
                    Interlocked.Increment(ref lookupFailed);
                }
            }
            else
            {
                Interlocked.Increment(ref lookupFailed);
            }
        }).ToArray();

        // Concurrent background disposal of registry
        var disposeTask = Task.Run(async () =>
        {
            await Task.Delay(5).ConfigureAwait(false);
            registry.Dispose();
        });

        await Task.WhenAll(runnerTasks.Concat(new[] { disposeTask }));

        (lookupSuccess + lookupFailed).Should().Be(100);

        // After disposal, registry is empty
        registry.TryGetPipeline("pipeline-0", out _).Should().BeFalse();
    }

    #endregion

    #region 4. Attack Invariants & Verification

    [Fact]
    public async Task AttackVerification_FallbackPreservesTypedResult_BubblesUnhandled()
    {
        var builder = new ResiliencePipelineBuilder<string>("fallback-attack-pipeline");
        var fallbackInvoked = false;

        builder.AddFallback(new FallbackStrategyOptions<string>
        {
            ShouldHandleException = ex => ex is TimeoutException,
            FallbackAction = ctx =>
            {
                fallbackInvoked = true;
                return ValueTask.FromResult("fallback_contingency");
            }
        });

        var pipeline = PollyPipelineBuilderTranslator.TranslateAndBuild(builder);

        // 1. Handled exception: Returns fallback result
        var res = await pipeline.ExecuteAsync(static ctx =>
        {
            throw new TimeoutException("Handled network timeout");
        }, ResilienceContext.Create("fallback-attack-pipeline"));

        fallbackInvoked.Should().BeTrue();
        res.Should().Be("fallback_contingency");

        // 2. Unhandled exception: Must bubble without being swallowed
        Func<Task> unhandledAct = async () =>
        {
            await pipeline.ExecuteAsync(static ctx =>
            {
                throw new InvalidOperationException("Fatal application error");
            }, ResilienceContext.Create("fallback-attack-pipeline"));
        };

        await unhandledAct.Should().ThrowAsync<InvalidOperationException>();
    }

    [Fact]
    public async Task AttackVerification_StrategyOrderInversion_DefectEliminated()
    {
        // Replicating AttackStrategyOrderInversion.cs scenario:
        // Retry configured with Order = 2, added 1st.
        // Timeout configured with Order = 1, added 2nd.
        // Lower order must be outermost.
        var builder = new ResiliencePipelineBuilder("attack-strat-order-eliminated");
        var attempts = 0;

        builder.AddRetry(new RetryStrategyOptions
        {
            Name = "RetryStrategy",
            Order = 2,
            MaxRetryAttempts = 5,
            Delay = TimeSpan.FromMilliseconds(30),
            ShouldHandleException = _ => true
        });

        builder.AddTimeout(new TimeoutStrategyOptions
        {
            Name = "TimeoutStrategy",
            Order = 1,
            Timeout = TimeSpan.FromMilliseconds(50)
        });

        var pipeline = PollyPipelineBuilderTranslator.TranslateAndBuild(builder);

        Func<Task> act = async () =>
        {
            await pipeline.ExecuteAsync(async ctx =>
            {
                Interlocked.Increment(ref attempts);
                await Task.Delay(30, ctx.CancellationToken).ConfigureAwait(false);
                throw new InvalidOperationException("Transient fault");
            }, ResilienceContext.Create("attack-strat-order-eliminated"));
        };

        // Outermost Timeout triggers after 50ms, aborting retries!
        await act.Should().ThrowAsync<ResilienceTimeoutException>();
        attempts.Should().BeLessThanOrEqualTo(2);
    }

    #endregion
}
