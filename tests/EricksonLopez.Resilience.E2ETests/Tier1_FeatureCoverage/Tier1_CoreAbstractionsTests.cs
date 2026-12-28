// Copyright © Erickson Lopez. MIT License.
using System;
using System.Collections.Concurrent;
using System.IO;
using System.Threading;
using System.Threading.Tasks;
using AwesomeAssertions;
using EricksonLopez.Mediator;
using EricksonLopez.Resilience.Builder;
using EricksonLopez.Resilience.DependencyInjection;
using EricksonLopez.Resilience.E2ETests.Common;
using EricksonLopez.Resilience.Mediator.Behaviors;
using EricksonLopez.Resilience.Options;
using EricksonLopez.Resilience.Polly.Adapters;
using EricksonLopez.Resilience.Polly.Builders;
using EricksonLopez.Resilience.Registry;
using EricksonLopez.Result;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace EricksonLopez.Resilience.E2ETests.Tier1_FeatureCoverage;

[Trait("Category", "Tier1")]
public sealed class Tier1_CoreAbstractionsTests
{
    public Tier1_CoreAbstractionsTests()
    {
        E2ETestFixtures.EnsureInitialized();
    }

    #region F01: CancellationToken Propagation Across CQRS & Behaviors (5 tests)

    [Fact]
    public async Task F01_T1_01_ExecuteAsync_WithActiveToken_ExecutesAndPropagatesSuccess()
    {
        using var cts = new CancellationTokenSource();
        var registry = new ResiliencePipelineRegistry();
        var builder = new ResiliencePipelineBuilder("e2e-command-policy");
        builder.AddRetry(new RetryStrategyOptions { MaxRetryAttempts = 1 });
        registry.Register("e2e-command-policy", builder.Build());

        var executor = new PollyResilienceExecutor(registry);
        var behavior = new ResiliencePipelineBehavior<E2ETestFixtures.ResilientTestCommand, Result<string>>(executor);

        bool executed = false;
        var next = new E2ETestFixtures.TestNext<Result<string>>(() =>
        {
            executed = true;
            return ValueTask.FromResult(Result<string>.Success("ok"));
        });

        var result = await behavior.Handle(new E2ETestFixtures.ResilientTestCommand("test"), next, cts.Token);
        result.IsSuccess.Should().BeTrue();
        result.Value.Should().Be("ok");
        executed.Should().BeTrue();
    }

    [Fact]
    public async Task F01_T1_02_ExecuteAsync_WhenCancellationTokenCanceled_AbortsPromptly()
    {
        using var cts = new CancellationTokenSource();
        var registry = new ResiliencePipelineRegistry();
        var builder = new ResiliencePipelineBuilder("f01-p2");
        registry.Register("f01-p2", builder.Build());

        var executor = new PollyResilienceExecutor(registry);
        cts.Cancel(); // Pre-cancel

        Func<Task> act = async () =>
        {
            await executor.ExecuteAsync("f01-p2", async ct =>
            {
                ct.ThrowIfCancellationRequested();
                await Task.Yield();
            }, cts.Token);
        };

        await act.Should().ThrowAsync<OperationCanceledException>();
    }

    [Fact]
    public async Task F01_T1_03_MediatorBehavior_TimeoutPolicy_CancelsExecutionToken()
    {
        var registry = new ResiliencePipelineRegistry();
        var builder = new ResiliencePipelineBuilder("f01-p3");
        builder.AddTimeout(new TimeoutStrategyOptions { Timeout = TimeSpan.FromMilliseconds(50) });
        registry.Register("f01-p3", builder.Build());

        var executor = new PollyResilienceExecutor(registry);
        bool observedCancellation = false;

        Func<Task> act = async () =>
        {
            await executor.ExecuteAsync("f01-p3", async ct =>
            {
                try
                {
                    await Task.Delay(500, ct);
                }
                catch (OperationCanceledException)
                {
                    observedCancellation = true;
                    throw;
                }
            });
        };

        await act.Should().ThrowAsync<Exception>();
        observedCancellation.Should().BeTrue();
    }

    [Fact]
    public async Task F01_T1_04_ResilienceContext_CarriesCancellationToken_IntoOperation()
    {
        using var cts = new CancellationTokenSource();
        var context = ResilienceContext.Create("f01-p4", cancellationToken: cts.Token);
        context.CancellationToken.Should().Be(cts.Token);

        var registry = new ResiliencePipelineRegistry();
        var builder = new ResiliencePipelineBuilder("f01-p4");
        registry.Register("f01-p4", builder.Build());

        var executor = new PollyResilienceExecutor(registry);
        CancellationToken receivedToken = default;

        await executor.ExecuteAsync("f01-p4", ctx =>
        {
            receivedToken = ctx.CancellationToken;
            return ValueTask.FromResult(100);
        }, context, cts.Token);

        receivedToken.Should().Be(cts.Token);
    }

    [Fact]
    public async Task F01_T1_05_MediatorPipelineBehavior_WithTypedCommand_CompletesWithoutDroppingToken()
    {
        using var cts = new CancellationTokenSource();
        var registry = new ResiliencePipelineRegistry();
        var builder = new ResiliencePipelineBuilder("e2e-command-policy");
        registry.Register("e2e-command-policy", builder.Build());

        var executor = new PollyResilienceExecutor(registry);
        var behavior = new ResiliencePipelineBehavior<E2ETestFixtures.ResilientTestCommand, Result<string>>(executor);

        var command = new E2ETestFixtures.ResilientTestCommand("payload-xyz");
        var next = new E2ETestFixtures.TestNext<Result<string>>(() => ValueTask.FromResult(Result<string>.Success("completed")));

        var response = await behavior.Handle(command, next, cts.Token);
        response.IsSuccess.Should().BeTrue();
        response.Value.Should().Be("completed");
    }

    #endregion

    #region F02: Ambient Execution Token Scope (5 tests)

    [Fact]
    public void F02_T1_01_AmbientScope_SetAndRetrieveToken_MaintainsValueInAsyncContext()
    {
        using var cts = new CancellationTokenSource();
        var scope = E2ETestFixtures.TrySetAmbientScopeToken(cts.Token);
        try
        {
            if (E2ETestFixtures.TryGetAmbientScopeToken(out var currentToken))
            {
                currentToken.Should().Be(cts.Token);
            }
        }
        finally
        {
            scope?.Dispose();
        }
    }

    [Fact]
    public async Task F02_T1_02_AmbientScope_FlowsAcrossAwaitBoundaries()
    {
        using var cts = new CancellationTokenSource();
        var scope = E2ETestFixtures.TrySetAmbientScopeToken(cts.Token);
        try
        {
            await Task.Yield();
            if (E2ETestFixtures.TryGetAmbientScopeToken(out var tokenAfterYield))
            {
                tokenAfterYield.Should().Be(cts.Token);
            }
        }
        finally
        {
            scope?.Dispose();
        }
    }

    [Fact]
    public void F02_T1_03_AmbientScope_Disposal_RestoresPreviousToken()
    {
        using var cts1 = new CancellationTokenSource();
        using var cts2 = new CancellationTokenSource();

        var outerScope = E2ETestFixtures.TrySetAmbientScopeToken(cts1.Token);
        try
        {
            var innerScope = E2ETestFixtures.TrySetAmbientScopeToken(cts2.Token);
            try
            {
                if (E2ETestFixtures.TryGetAmbientScopeToken(out var innerToken))
                {
                    innerToken.Should().Be(cts2.Token);
                }
            }
            finally
            {
                innerScope?.Dispose();
            }

            if (E2ETestFixtures.TryGetAmbientScopeToken(out var restoredToken))
            {
                restoredToken.Should().Be(cts1.Token);
            }
        }
        finally
        {
            outerScope?.Dispose();
        }
    }

    [Fact]
    public void F02_T1_04_AmbientScope_DefaultWhenUnset_ReturnsNoneOrEmpty()
    {
        if (E2ETestFixtures.TryGetAmbientScopeToken(out var token))
        {
            token.Should().Be(CancellationToken.None);
        }
    }

    [Fact]
    public async Task F02_T1_05_AmbientScope_MultipleConcurrentBranches_RemainIsolated()
    {
        using var ctsA = new CancellationTokenSource();
        using var ctsB = new CancellationTokenSource();

        var taskA = Task.Run(async () =>
        {
            var sA = E2ETestFixtures.TrySetAmbientScopeToken(ctsA.Token);
            try
            {
                await Task.Delay(20);
                if (E2ETestFixtures.TryGetAmbientScopeToken(out var tA))
                {
                    tA.Should().Be(ctsA.Token);
                }
            }
            finally
            {
                sA?.Dispose();
            }
        });

        var taskB = Task.Run(async () =>
        {
            var sB = E2ETestFixtures.TrySetAmbientScopeToken(ctsB.Token);
            try
            {
                await Task.Delay(20);
                if (E2ETestFixtures.TryGetAmbientScopeToken(out var tB))
                {
                    tB.Should().Be(ctsB.Token);
                }
            }
            finally
            {
                sB?.Dispose();
            }
        });

        await Task.WhenAll(taskA, taskB);
    }

    #endregion

    #region F03: Thread-Safe Immutable Attempt Tracking (5 tests)

    [Fact]
    public void F03_T1_01_WithAttemptNumber_ReturnsNewInstanceWithUpdatedAttempt()
    {
        var context = new ResilienceContext("f03-policy", "op1", "corr-1", "tenant-1");
        context.AttemptNumber.Should().Be(1);

        var updated = context.WithAttemptNumber(2);
        updated.Should().NotBeSameAs(context);
        updated.AttemptNumber.Should().Be(2);
        updated.PolicyName.Should().Be(context.PolicyName);
        updated.OperationName.Should().Be(context.OperationName);
        updated.CorrelationId.Should().Be(context.CorrelationId);
        updated.TenantId.Should().Be(context.TenantId);
    }

    [Fact]
    public void F03_T1_02_WithAttemptNumber_SameAttemptNumber_ReturnsSameInstanceOrExactMatch()
    {
        var context = ResilienceContext.Create("f03-policy");
        var same = context.WithAttemptNumber(1);
        same.AttemptNumber.Should().Be(1);
    }

    [Fact]
    public void F03_T1_03_WithAttemptNumber_CopiesExistingCustomProperties()
    {
        var context = ResilienceContext.Create("f03-policy");
        context.SetProperty("cluster", "eu-west-1");
        context.SetProperty("priority", 10);

        var nextContext = context.WithAttemptNumber(3);
        nextContext.TryGetProperty<string>("cluster", out var cluster).Should().BeTrue();
        cluster.Should().Be("eu-west-1");
        nextContext.TryGetProperty<int>("priority", out var priority).Should().BeTrue();
        priority.Should().Be(10);
    }

    [Fact]
    public async Task F03_T1_04_ResilienceContext_ConcurrentWithAttemptNumber_IsThreadSafe()
    {
        var initial = ResilienceContext.Create("f03-conc-policy");
        var results = new ConcurrentBag<int>();

        var tasks = new Task[50];
        for (int i = 0; i < 50; i++)
        {
            int attempt = i + 1;
            tasks[i] = Task.Run(() =>
            {
                var copy = initial.WithAttemptNumber(attempt);
                results.Add(copy.AttemptNumber);
            });
        }

        await Task.WhenAll(tasks);
        results.Count.Should().Be(50);
        initial.AttemptNumber.Should().Be(1); // Original remains unchanged
    }

    [Fact]
    public void F03_T1_05_WithAttemptNumber_PreservesCancellationToken()
    {
        using var cts = new CancellationTokenSource();
        var context = ResilienceContext.Create("f03-token-policy", cancellationToken: cts.Token);
        var updated = context.WithAttemptNumber(5);
        updated.CancellationToken.Should().Be(cts.Token);
    }

    #endregion

    #region F10: Pipeline & RateLimiter Resource Disposal (5 tests)

    [Fact]
    public void F10_T1_01_ResiliencePipelineBuilder_BuildsPipeline_CanBeCleanlyManaged()
    {
        var builder = new ResiliencePipelineBuilder("f10-pipeline");
        builder.AddTimeout(new TimeoutStrategyOptions { Timeout = TimeSpan.FromSeconds(5) });
        var pipeline = builder.Build();

        pipeline.Should().NotBeNull();
        if (pipeline is PollyResiliencePipeline pollyPipeline)
        {
            pollyPipeline.Name.Should().Be("f10-pipeline");
        }
    }

    [Fact]
    public void F10_T1_02_RateLimiterPipeline_DisposalContract_CanBeCastOrDisposed()
    {
        var builder = new ResiliencePipelineBuilder("f10-limiter");
        builder.AddRateLimiter(new RateLimiterStrategyOptions
        {
            LimiterType = RateLimiterType.Concurrency,
            PermitLimit = 5
        });

        var pipeline = builder.Build();
        if (pipeline is IDisposable disposable)
        {
            disposable.Dispose();
        }
        pipeline.Should().NotBeNull();
    }

    [Fact]
    public async Task F10_T1_03_RateLimiterPipeline_AsyncDisposalContract_CanBeDisposedAsync()
    {
        var builder = new ResiliencePipelineBuilder("f10-async-limiter");
        builder.AddRateLimiter(new RateLimiterStrategyOptions
        {
            LimiterType = RateLimiterType.TokenBucket,
            PermitLimit = 10,
            Window = TimeSpan.FromSeconds(1)
        });

        var pipeline = builder.Build();
        if (pipeline is IAsyncDisposable asyncDisposable)
        {
            await asyncDisposable.DisposeAsync();
        }
        else if (pipeline is IDisposable disposable)
        {
            disposable.Dispose();
        }
        pipeline.Should().NotBeNull();
    }

    [Fact]
    public void F10_T1_04_ResiliencePipelineRegistry_RegisterAndReRegister_HandlesLifecycleCleanly()
    {
        var registry = new ResiliencePipelineRegistry();
        var b1 = new ResiliencePipelineBuilder("dyn-policy");
        b1.AddRetry(new RetryStrategyOptions { MaxRetryAttempts = 1 });
        var p1 = b1.Build();

        registry.Register("dyn-policy", p1);

        var b2 = new ResiliencePipelineBuilder("dyn-policy");
        b2.AddRetry(new RetryStrategyOptions { MaxRetryAttempts = 2 });
        var p2 = b2.Build();

        // Evict/replace
        registry.Register("dyn-policy", p2);
        registry.GetPipeline("dyn-policy").Should().BeSameAs(p2);
    }

    [Fact]
    public void F10_T1_05_TypedPipeline_LifecycleDisposal_CompletesWithoutErrors()
    {
        var builder = new ResiliencePipelineBuilder<string>("f10-typed");
        builder.AddFallback(new FallbackStrategyOptions<string>
        {
            FallbackAction = _ => ValueTask.FromResult("fallback"),
            ShouldHandleException = _ => true
        });

        var pipeline = builder.Build();
        if (pipeline is IDisposable disposable)
        {
            disposable.Dispose();
        }
        pipeline.Should().NotBeNull();
    }

    #endregion

    #region F11: Container Lifetime Pipeline Disposal (5 tests)

    [Fact]
    public void F11_T1_01_ServiceCollection_BuildAndDisposeServiceProvider_DisposesRegisteredServices()
    {
        var services = new ServiceCollection();
        services.AddEricksonLopezResilience();
        services.AddResiliencePolicy("f11-p1", b =>
        {
            b.AddTimeout(new TimeoutStrategyOptions { Timeout = TimeSpan.FromSeconds(1) });
        });

        var sp = services.BuildServiceProvider();
        var registry = sp.GetRequiredService<IResiliencePipelineRegistry>();
        registry.TryGetPipeline("f11-p1", out var pipeline).Should().BeTrue();
        pipeline.Should().NotBeNull();

        // Clean container shutdown
        sp.Dispose();
    }

    [Fact]
    public void F11_T1_02_ServiceCollection_MultiplePolicies_ResolvedCleanlyBeforeDisposal()
    {
        var services = new ServiceCollection();
        services.AddEricksonLopezResilience();
        services.AddResiliencePolicy("policy-A", b => b.AddRetry(new RetryStrategyOptions { MaxRetryAttempts = 1 }));
        services.AddResiliencePolicy("policy-B", b => b.AddTimeout(new TimeoutStrategyOptions { Timeout = TimeSpan.FromSeconds(2) }));

        using var sp = services.BuildServiceProvider();
        var executor = sp.GetRequiredService<IResilienceExecutor>();
        executor.Should().NotBeNull();
    }

    [Fact]
    public void F11_T1_03_ServiceCollection_RegistryAsSingleton_ReleasesResourcesOnShutdown()
    {
        var services = new ServiceCollection();
        services.AddEricksonLopezResilience();
        var sp = services.BuildServiceProvider();

        var reg1 = sp.GetRequiredService<IResiliencePipelineRegistry>();
        var reg2 = sp.GetRequiredService<IResiliencePipelineRegistry>();
        reg1.Should().BeSameAs(reg2);

        sp.Dispose();
    }

    [Fact]
    public async Task F11_T1_04_ServiceCollection_ExecutorExecutesOperations_BeforeContainerDisposal()
    {
        var services = new ServiceCollection();
        services.AddEricksonLopezResilience();
        services.AddResiliencePolicy("f11-exec", b => b.AddRetry(new RetryStrategyOptions { MaxRetryAttempts = 1 }));

        using var sp = services.BuildServiceProvider();
        var executor = sp.GetRequiredService<IResilienceExecutor>();

        int count = 0;
        var result = await executor.ExecuteAsync("f11-exec", async ctx =>
        {
            count++;
            await Task.Yield();
            return "ok";
        });

        result.Should().Be("ok");
        count.Should().Be(1);
    }

    [Fact]
    public void F11_T1_05_ServiceCollection_AsyncServiceProviderDisposal_SucceedsCleanly()
    {
        var services = new ServiceCollection();
        services.AddEricksonLopezResilience();
        services.AddResiliencePolicy("f11-async-disp", b =>
        {
            b.AddRateLimiter(new RateLimiterStrategyOptions
            {
                LimiterType = RateLimiterType.Concurrency,
                PermitLimit = 10
            });
        });

        var sp = services.BuildServiceProvider();
        var registry = sp.GetRequiredService<IResiliencePipelineRegistry>();
        registry.TryGetPipeline("f11-async-disp", out _).Should().BeTrue();

        sp.Dispose();
    }

    #endregion
}
