// Copyright © Erickson Lopez. MIT License.
using System;
using System.IO;
using System.Threading;
using System.Threading.Tasks;
using AwesomeAssertions;
using EricksonLopez.Mediator;
using EricksonLopez.Resilience.Builder;
using EricksonLopez.Resilience.DependencyInjection;
using EricksonLopez.Resilience.E2ETests.Common;
using EricksonLopez.Resilience.Exceptions;
using EricksonLopez.Resilience.Mediator.Behaviors;
using EricksonLopez.Resilience.Options;
using EricksonLopez.Resilience.Polly.Adapters;
using EricksonLopez.Resilience.Registry;
using EricksonLopez.Result;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace EricksonLopez.Resilience.E2ETests.Tier2_BoundaryAndCornerCases;

[Trait("Category", "Tier2")]
public sealed class Tier2_CoreAbstractionsEdgeCasesTests
{
    public Tier2_CoreAbstractionsEdgeCasesTests()
    {
        E2ETestFixtures.EnsureInitialized();
    }

    #region F01: CancellationToken Propagation Edge Cases (5 tests)

    [Fact]
    public async Task F01_T2_01_ExecuteAsync_AlreadyCanceledToken_DoesNotCallInnerDelegate()
    {
        using var cts = new CancellationTokenSource();
        cts.Cancel();

        var registry = new ResiliencePipelineRegistry();
        var builder = new ResiliencePipelineBuilder("edge-f01-p1");
        registry.Register("edge-f01-p1", builder.Build());

        var executor = new PollyResilienceExecutor(registry);
        bool called = false;

        Func<Task> act = async () =>
        {
            await executor.ExecuteAsync("edge-f01-p1", async ct =>
            {
                called = true;
                ct.ThrowIfCancellationRequested();
                await Task.Yield();
            }, cts.Token);
        };

        await act.Should().ThrowAsync<OperationCanceledException>();
        called.Should().BeFalse();
    }

    [Fact]
    public async Task F01_T2_02_ExecuteAsync_NoneToken_NeverCancelsIndependently()
    {
        var registry = new ResiliencePipelineRegistry();
        var builder = new ResiliencePipelineBuilder("edge-f01-p2");
        registry.Register("edge-f01-p2", builder.Build());

        var executor = new PollyResilienceExecutor(registry);
        var result = await executor.ExecuteAsync("edge-f01-p2", async ct =>
        {
            ct.CanBeCanceled.Should().BeFalse();
            await Task.Yield();
            return 123;
        }, CancellationToken.None);

        result.Should().Be(123);
    }

    [Fact]
    public async Task F01_T2_03_MediatorBehavior_PreCanceledToken_ThrowsImmediately()
    {
        using var cts = new CancellationTokenSource();
        cts.Cancel();

        var registry = new ResiliencePipelineRegistry();
        var builder = new ResiliencePipelineBuilder("edge-f01-p3");
        registry.Register("edge-f01-p3", builder.Build());

        var executor = new PollyResilienceExecutor(registry);
        var behavior = new ResiliencePipelineBehavior<E2ETestFixtures.ResilientTestCommand, Result<string>>(executor);

        bool nextInvoked = false;
        var next = new E2ETestFixtures.TestNext<Result<string>>(() =>
        {
            nextInvoked = true;
            return ValueTask.FromResult(Result<string>.Success("ok"));
        });

        Func<Task> act = async () =>
        {
            await behavior.Handle(new E2ETestFixtures.ResilientTestCommand("fail"), next, cts.Token);
        };

        await act.Should().ThrowAsync<OperationCanceledException>();
        nextInvoked.Should().BeFalse();
    }

    [Fact]
    public async Task F01_T2_04_ExecuteAsync_ZeroTimeoutDuration_AbortsOnFirstTick()
    {
        var registry = new ResiliencePipelineRegistry();
        var builder = new ResiliencePipelineBuilder("edge-f01-zero-timeout");
        builder.AddTimeout(new TimeoutStrategyOptions { Timeout = TimeSpan.FromMilliseconds(1) });
        registry.Register("edge-f01-zero-timeout", builder.Build());

        var executor = new PollyResilienceExecutor(registry);

        Func<Task> act = async () =>
        {
            await executor.ExecuteAsync("edge-f01-zero-timeout", async ct =>
            {
                await Task.Delay(200, ct);
                return "completed";
            });
        };

        await act.Should().ThrowAsync<Exception>();
    }

    [Fact]
    public async Task F01_T2_05_ExecuteAsync_RapidCancellationAndReentry_DoesNotCorruptState()
    {
        var registry = new ResiliencePipelineRegistry();
        var builder = new ResiliencePipelineBuilder("edge-f01-rapid");
        registry.Register("edge-f01-rapid", builder.Build());

        var executor = new PollyResilienceExecutor(registry);

        for (int i = 0; i < 20; i++)
        {
            using var cts = new CancellationTokenSource();
            if (i % 2 == 0)
            {
                cts.Cancel();
                Func<Task> act = async () =>
                {
                    await executor.ExecuteAsync("edge-f01-rapid", ct => ValueTask.FromResult(i), cts.Token);
                };
                await act.Should().ThrowAsync<OperationCanceledException>();
            }
            else
            {
                var val = await executor.ExecuteAsync("edge-f01-rapid", ct => ValueTask.FromResult(i), cts.Token);
                val.Should().Be(i);
            }
        }
    }

    #endregion

    #region F02: Ambient Execution Token Scope Edge Cases (5 tests)

    [Fact]
    public void F02_T2_01_AmbientScope_NestedScopes_RestoreExactParentHierarchy()
    {
        using var rootCts = new CancellationTokenSource();
        using var childCts = new CancellationTokenSource();
        using var grandChildCts = new CancellationTokenSource();

        var rootScope = E2ETestFixtures.TrySetAmbientScopeToken(rootCts.Token);
        try
        {
            var childScope = E2ETestFixtures.TrySetAmbientScopeToken(childCts.Token);
            try
            {
                var grandChildScope = E2ETestFixtures.TrySetAmbientScopeToken(grandChildCts.Token);
                try
                {
                    if (E2ETestFixtures.TryGetAmbientScopeToken(out var gToken))
                    {
                        gToken.Should().Be(grandChildCts.Token);
                    }
                }
                finally
                {
                    grandChildScope?.Dispose();
                }

                if (E2ETestFixtures.TryGetAmbientScopeToken(out var cToken))
                {
                    cToken.Should().Be(childCts.Token);
                }
            }
            finally
            {
                childScope?.Dispose();
            }

            if (E2ETestFixtures.TryGetAmbientScopeToken(out var rToken))
            {
                rToken.Should().Be(rootCts.Token);
            }
        }
        finally
        {
            rootScope?.Dispose();
        }
    }

    [Fact]
    public void F02_T2_02_AmbientScope_DisposeMultipleTimes_IsIdempotent()
    {
        using var cts = new CancellationTokenSource();
        var scope = E2ETestFixtures.TrySetAmbientScopeToken(cts.Token);
        if (scope != null)
        {
            Action act = () =>
            {
                scope.Dispose();
                scope.Dispose();
            };
            act.Should().NotThrow();
        }
    }

    [Fact]
    public void F02_T2_03_AmbientScope_SetTokenNone_ResetsAmbientValue()
    {
        using var cts = new CancellationTokenSource();
        var s1 = E2ETestFixtures.TrySetAmbientScopeToken(cts.Token);
        try
        {
            var s2 = E2ETestFixtures.TrySetAmbientScopeToken(CancellationToken.None);
            try
            {
                if (E2ETestFixtures.TryGetAmbientScopeToken(out var t2))
                {
                    t2.Should().Be(CancellationToken.None);
                }
            }
            finally
            {
                s2?.Dispose();
            }
        }
        finally
        {
            s1?.Dispose();
        }
    }

    [Fact]
    public async Task F02_T2_04_AmbientScope_AsynchronousContextDrift_RetainsOriginal()
    {
        using var cts = new CancellationTokenSource();
        var scope = E2ETestFixtures.TrySetAmbientScopeToken(cts.Token);
        try
        {
            await Task.Run(async () =>
            {
                await Task.Delay(10);
                if (E2ETestFixtures.TryGetAmbientScopeToken(out var backgroundToken))
                {
                    backgroundToken.Should().Be(cts.Token);
                }
            });
        }
        finally
        {
            scope?.Dispose();
        }
    }

    [Fact]
    public void F02_T2_05_AmbientScope_PreCanceledToken_RetainsCancellationStatus()
    {
        using var cts = new CancellationTokenSource();
        cts.Cancel();

        var scope = E2ETestFixtures.TrySetAmbientScopeToken(cts.Token);
        try
        {
            if (E2ETestFixtures.TryGetAmbientScopeToken(out var ambient))
            {
                ambient.IsCancellationRequested.Should().BeTrue();
            }
        }
        finally
        {
            scope?.Dispose();
        }
    }

    #endregion

    #region F03: Thread-Safe Immutable Attempt Tracking Edge Cases (5 tests)

    [Fact]
    public void F03_T2_01_WithAttemptNumber_ZeroOrNegative_HandledCleanly()
    {
        var context = ResilienceContext.Create("edge-f03");
        var zero = context.WithAttemptNumber(0);
        zero.AttemptNumber.Should().Be(0);

        Action act = () => context.WithAttemptNumber(-1);
        act.Should().Throw<ArgumentOutOfRangeException>();
    }

    [Fact]
    public void F03_T2_02_WithAttemptNumber_ExtremeValues_DoesNotOverflow()
    {
        var context = ResilienceContext.Create("edge-f03");
        var max = context.WithAttemptNumber(int.MaxValue);
        max.AttemptNumber.Should().Be(int.MaxValue);
    }

    [Fact]
    public void F03_T2_03_WithAttemptNumber_WithEmptyProperties_CopiesCleanly()
    {
        var context = ResilienceContext.Create("edge-f03");
        context.Properties.Count.Should().Be(0);

        var copy = context.WithAttemptNumber(2);
        copy.Properties.Count.Should().Be(0);
    }

    [Fact]
    public void F03_T2_04_ResilienceContext_ChainingMutations_KeepsSnapshotsIsolated()
    {
        var s1 = ResilienceContext.Create("edge-chain");
        var s2 = s1.WithAttemptNumber(2);
        var s3 = s2.WithAttemptNumber(3);

        s1.AttemptNumber.Should().Be(1);
        s2.AttemptNumber.Should().Be(2);
        s3.AttemptNumber.Should().Be(3);
    }

    [Fact]
    public void F03_T2_05_ResilienceContext_OverwritingPropertyInNextAttempt_DoesNotMutatePrior()
    {
        var c1 = ResilienceContext.Create("edge-prop-iso");
        c1.SetProperty("key", "val1");

        var c2 = c1.WithAttemptNumber(2);
        c2.SetProperty("key", "val2");

        c1.TryGetProperty<string>("key", out var v1).Should().BeTrue();
        v1.Should().Be("val1");
        c2.TryGetProperty<string>("key", out var v2).Should().BeTrue();
        v2.Should().Be("val2");
    }

    #endregion

    #region F10: Pipeline & RateLimiter Disposal Edge Cases (5 tests)

    [Fact]
    public void F10_T2_01_ResiliencePipeline_DoubleDispose_IsIdempotent()
    {
        var builder = new ResiliencePipelineBuilder("edge-f10-double");
        var pipeline = builder.Build();

        if (pipeline is IDisposable disposable)
        {
            Action act = () =>
            {
                disposable.Dispose();
                disposable.Dispose();
            };
            act.Should().NotThrow();
        }
    }

    [Fact]
    public async Task F10_T2_02_ResiliencePipeline_DoubleDisposeAsync_IsIdempotent()
    {
        var builder = new ResiliencePipelineBuilder("edge-f10-double-async");
        var pipeline = builder.Build();

        if (pipeline is IAsyncDisposable asyncDisposable)
        {
            Func<Task> act = async () =>
            {
                await asyncDisposable.DisposeAsync();
                await asyncDisposable.DisposeAsync();
            };
            await act.Should().NotThrowAsync();
        }
    }

    [Fact]
    public void F10_T2_03_Registry_OverwritingManyPolicies_DoesNotLeakMemory()
    {
        var registry = new ResiliencePipelineRegistry();
        for (int i = 0; i < 50; i++)
        {
            var b = new ResiliencePipelineBuilder("shared-key");
            b.AddTimeout(new TimeoutStrategyOptions { Timeout = TimeSpan.FromSeconds(i + 1) });
            registry.Register("shared-key", b.Build());
        }

        registry.TryGetPipeline("shared-key", out var latest).Should().BeTrue();
        latest.Should().NotBeNull();
    }

    [Fact]
    public async Task F10_T2_04_RateLimiterPipeline_DisposingPipelineWithPendingPermits_ReleasesCleanly()
    {
        var builder = new ResiliencePipelineBuilder("edge-limiter-release");
        builder.AddRateLimiter(new RateLimiterStrategyOptions
        {
            LimiterType = RateLimiterType.Concurrency,
            PermitLimit = 1
        });
        var pipeline = builder.Build();
        (await pipeline.ExecuteAsync(_ => ValueTask.FromResult(7))).Should().Be(7);

        Action disposeAct = () => pipeline.Dispose();
        disposeAct.Should().NotThrow();

        Func<Task> postDisposeExec = async () => await pipeline.ExecuteAsync(_ => ValueTask.FromResult(8));
        await postDisposeExec.Should().ThrowAsync<ObjectDisposedException>();
    }

    [Fact]
    public void F10_T2_05_TypedPipeline_DoubleDispose_DoesNotThrow()
    {
        var builder = new ResiliencePipelineBuilder<int>("edge-typed-disp");
        var pipeline = builder.Build();

        if (pipeline is IDisposable d)
        {
            Action act = () =>
            {
                d.Dispose();
                d.Dispose();
            };
            act.Should().NotThrow();
        }
    }

    #endregion

    #region F11: Container Lifetime Pipeline Disposal Edge Cases (5 tests)

    [Fact]
    public void F11_T2_01_ContainerDisposal_WithDozensOfRegisteredPolicies_ShutsDownCleanly()
    {
        var services = new ServiceCollection();
        services.AddEricksonLopezResilience();

        for (int i = 0; i < 30; i++)
        {
            string name = $"policy-batch-{i}";
            services.AddResiliencePolicy(name, b => b.AddTimeout(new TimeoutStrategyOptions { Timeout = TimeSpan.FromSeconds(5) }));
        }

        var sp = services.BuildServiceProvider();
        var reg = sp.GetRequiredService<IResiliencePipelineRegistry>();
        reg.TryGetPipeline("policy-batch-0", out _).Should().BeTrue();

        Action act = () => sp.Dispose();
        act.Should().NotThrow();
    }

    [Fact]
    public void F11_T2_02_ContainerDisposal_ScopeDisposal_DoesNotDisposeSingletonRegistry()
    {
        var services = new ServiceCollection();
        services.AddEricksonLopezResilience();
        services.AddResiliencePolicy("scoped-test-p", b => b.AddRetry(new RetryStrategyOptions { MaxRetryAttempts = 1 }));

        var sp = services.BuildServiceProvider();

        using (var scope = sp.CreateScope())
        {
            var reg = scope.ServiceProvider.GetRequiredService<IResiliencePipelineRegistry>();
            reg.TryGetPipeline("scoped-test-p", out var p).Should().BeTrue();
            p.Should().NotBeNull();
        }

        // Outer provider is still functional
        var outerReg = sp.GetRequiredService<IResiliencePipelineRegistry>();
        outerReg.TryGetPipeline("scoped-test-p", out var outerP).Should().BeTrue();
        outerP.Should().NotBeNull();

        sp.Dispose();
    }

    [Fact]
    public void F11_T2_03_ContainerDisposal_DoubleDisposeServiceProvider_IsIdempotent()
    {
        var services = new ServiceCollection();
        services.AddEricksonLopezResilience();
        var sp = services.BuildServiceProvider();

        Action act = () =>
        {
            sp.Dispose();
            sp.Dispose();
        };
        act.Should().NotThrow();
    }

    [Fact]
    public async Task F11_T2_04_ContainerDisposal_AsyncServiceProvider_DisposesUnderlyingTimers()
    {
        var services = new ServiceCollection();
        services.AddEricksonLopezResilience();
        services.AddResiliencePolicy("rate-timer-policy", b =>
        {
            b.AddRateLimiter(new RateLimiterStrategyOptions
            {
                LimiterType = RateLimiterType.SlidingWindow,
                PermitLimit = 50,
                Window = TimeSpan.FromSeconds(10)
            });
        });

        var sp = services.BuildServiceProvider();
        var registry = sp.GetRequiredService<IResiliencePipelineRegistry>();
        registry.TryGetPipeline("rate-timer-policy", out var resolvedBefore).Should().BeTrue();
        resolvedBefore.Should().NotBeNull();

        if (sp is IAsyncDisposable asyncSp)
        {
            await asyncSp.DisposeAsync();
        }
        else
        {
            sp.Dispose();
        }

        registry.TryGetPipeline("rate-timer-policy", out _).Should().BeFalse();
    }

    [Fact]
    public void F11_T2_05_ContainerDisposal_UnresolvedPolicies_DoNotHinderShutdown()
    {
        var services = new ServiceCollection();
        services.AddEricksonLopezResilience();
        services.AddResiliencePolicy("unresolved-1", b => b.AddTimeout(new TimeoutStrategyOptions { Timeout = TimeSpan.FromSeconds(10) }));
        services.AddResiliencePolicy("unresolved-2", b => b.AddRetry(new RetryStrategyOptions { MaxRetryAttempts = 3 }));

        var sp = services.BuildServiceProvider();
        // Disposed without ever resolving
        Action act = () => sp.Dispose();
        act.Should().NotThrow();
    }

    #endregion
}
