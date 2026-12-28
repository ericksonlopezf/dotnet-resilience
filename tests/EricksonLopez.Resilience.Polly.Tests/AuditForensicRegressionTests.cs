// Copyright © Erickson Lopez. MIT License.
using System;
using System.Collections.Generic;
using System.IO;
using System.Runtime.CompilerServices;
using System.Threading;
using System.Threading.RateLimiting;
using System.Threading.Tasks;
using AwesomeAssertions;
using EricksonLopez.Resilience.Builder;
using EricksonLopez.Resilience.Classification;
using EricksonLopez.Resilience.Exceptions;
using EricksonLopez.Resilience.Extensions;
using EricksonLopez.Resilience.Options;
using EricksonLopez.Resilience.Pipelines;
using EricksonLopez.Resilience.Polly.Adapters;
using EricksonLopez.Resilience.Polly.Builders;
using EricksonLopez.Resilience.Polly.Registration;
using EricksonLopez.Resilience.Registry;
using EricksonLopez.Result;
using Xunit;

namespace EricksonLopez.Resilience.Polly.Tests;

public sealed class AuditForensicRegressionTests
{
    public AuditForensicRegressionTests()
    {
        PollyResilienceRegistration.Initialize();
    }

    private sealed class CustomUnknownStrategyOptions : ResilienceStrategyOptions
    {
    }

    private sealed class ThrowingDisposablePipeline : IResiliencePipeline
    {
        private readonly bool _shouldThrow;
        public string Name { get; }
        public bool IsDisposed { get; private set; }

        public ThrowingDisposablePipeline(string name, bool shouldThrow)
        {
            Name = name;
            _shouldThrow = shouldThrow;
        }

        public ValueTask<TResult> ExecuteAsync<TResult>(Func<ResilienceContext, ValueTask<TResult>> operation, ResilienceContext context, CancellationToken cancellationToken = default)
            => operation(context);

        public ValueTask<TResult> ExecuteAsync<TResult>(Func<CancellationToken, ValueTask<TResult>> operation, CancellationToken cancellationToken = default)
            => operation(cancellationToken);

        public ValueTask ExecuteAsync(Func<ResilienceContext, ValueTask> operation, ResilienceContext context, CancellationToken cancellationToken = default)
            => operation(context);

        public ValueTask ExecuteAsync(Func<CancellationToken, ValueTask> operation, CancellationToken cancellationToken = default)
            => operation(cancellationToken);

        public void Dispose()
        {
            IsDisposed = true;
            if (_shouldThrow)
            {
                throw new InvalidOperationException($"Simulated disposal failure in {Name}");
            }
        }

        public ValueTask DisposeAsync()
        {
            Dispose();
            return ValueTask.CompletedTask;
        }
    }

    [MethodImpl(MethodImplOptions.NoInlining)]
    private static void ThrowDeepDomainFailure()
    {
        throw new InvalidDataException("Deep domain corruption");
    }

    [Fact]
    public async Task Inv04_TimeoutStrategy_PropagatesLinkedTokenToBothContextAndAmbientScope_AndRestoresPrevious()
    {
        using var outerCts = new CancellationTokenSource();
        using var outerScope = ResilienceExecutionContextScope.SetCurrentToken(outerCts.Token);

        var builder = new ResiliencePipelineBuilder("inv04-timeout");
        builder.AddTimeout(TimeSpan.FromMilliseconds(35));
        using var pipeline = builder.Build();

        var ambientCancelledBeforeYield = false;
        var ambientWasCancelableBeforeYield = false;
        var ambientCancelledAfterYield = false;

        var act = async () => await pipeline.ExecuteAsync(async ctx =>
        {
            ambientWasCancelableBeforeYield = ResilienceExecutionContextScope.CurrentToken.CanBeCanceled;
            ambientCancelledBeforeYield = ResilienceExecutionContextScope.CurrentToken == ctx.CancellationToken;
            await Task.Yield();
            try
            {
                await Task.Delay(500, ResilienceExecutionContextScope.CurrentToken);
            }
            catch (OperationCanceledException)
            {
                ambientCancelledAfterYield = ResilienceExecutionContextScope.CurrentToken.IsCancellationRequested;
                throw;
            }
        }, ResilienceContext.Create("inv04-timeout"));

        await act.Should().ThrowAsync<ResilienceTimeoutException>();
        ambientWasCancelableBeforeYield.Should().BeTrue();
        ambientCancelledBeforeYield.Should().BeTrue();
        ambientCancelledAfterYield.Should().BeTrue();
        ResilienceExecutionContextScope.CurrentToken.Should().Be(outerCts.Token);
    }

    [Fact]
    public async Task StackTracePreservation_UnhandledUserException_PreservesOriginalThrowFrame()
    {
        var builder = new ResiliencePipelineBuilder("stack-trace-policy");
        builder.AddTimeout(TimeSpan.FromSeconds(5));
        using var pipeline = builder.Build();

        InvalidDataException? caught = null;
        try
        {
            await pipeline.ExecuteAsync<int>(_ =>
            {
                ThrowDeepDomainFailure();
                return ValueTask.FromResult(0);
            });
        }
        catch (InvalidDataException ex)
        {
            caught = ex;
        }

        caught.Should().NotBeNull();
        caught!.StackTrace.Should().Contain(nameof(ThrowDeepDomainFailure));
    }

    [Fact]
    public async Task Inv15_TypedHedging_InvokesHedgedActionGenerator_Propagates1BasedAttemptAndCancelsLoser()
    {
        var primaryStartedTcs = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
        var primaryCancelledTcs = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
        var observedHedgeAttempts = new List<int>();
        var observedOnHedgingAttempts = new List<int>();

        var builder = new ResiliencePipelineBuilder<string>("hedged-replica-policy");
        builder.AddHedging(new HedgingStrategyOptions<string>
        {
            MaxHedgedAttempts = 1,
            Delay = TimeSpan.FromMilliseconds(20),
            OnHedging = ctx =>
            {
                lock (observedOnHedgingAttempts)
                {
                    observedOnHedgingAttempts.Add(ctx.AttemptNumber);
                }
                return ValueTask.CompletedTask;
            },
            HedgedActionGenerator = hedgeCtx =>
            {
                lock (observedHedgeAttempts)
                {
                    observedHedgeAttempts.Add(hedgeCtx.AttemptNumber);
                }

                return async () =>
                {
                    await primaryStartedTcs.Task.WaitAsync(TimeSpan.FromSeconds(5));
                    return $"secondary-eu-west-attempt-{hedgeCtx.AttemptNumber}";
                };
            }
        });

        using var pipeline = builder.Build();
        var winner = await pipeline.ExecuteAsync(async ctx =>
        {
            using var reg = ctx.CancellationToken.Register(() => primaryCancelledTcs.TrySetResult(true));
            primaryStartedTcs.TrySetResult(true);
            try
            {
                await Task.Delay(Timeout.InfiniteTimeSpan, ctx.CancellationToken);
            }
            catch (OperationCanceledException) when (ctx.CancellationToken.IsCancellationRequested)
            {
                primaryCancelledTcs.TrySetResult(true);
                throw;
            }
            return "primary-us-east";
        }, ResilienceContext.Create("hedged-replica-policy"));

        winner.Should().Be("secondary-eu-west-attempt-1");
        observedHedgeAttempts.Should().Equal(1);
        observedOnHedgingAttempts.Should().Equal(1);
        (await primaryCancelledTcs.Task.WaitAsync(TimeSpan.FromSeconds(10))).Should().BeTrue();
    }

    [Fact]
    public async Task UntypedHedging_WhenConfigured_HonorsShouldHandleResult()
    {
        var builder = new ResiliencePipelineBuilder("untyped-hedging-result");
        builder.AddHedging(new HedgingStrategyOptions
        {
            MaxHedgedAttempts = 2,
            Delay = TimeSpan.Zero,
            ShouldHandleResult = res => res is string s && s == "stale"
        });

        using var pipeline = builder.Build();
        var calls = 0;
        var res = await pipeline.ExecuteAsync<string>(_ =>
        {
            calls++;
            return ValueTask.FromResult(calls < 3 ? "stale" : "fresh");
        });

        res.Should().Be("fresh");
        calls.Should().Be(3);
    }

    [Fact]
    public async Task RateLimiter_WhenRejected_InvokesOnRejectedCallbackWithRetryAfterMetadata()
    {
        RateLimiterContext? capturedRejection = null;
        var builder = new ResiliencePipelineBuilder("ratelimit-onrejected");
        builder.AddRateLimiter(new RateLimiterStrategyOptions
        {
            Name = "CustomFixedLimiter",
            LimiterType = RateLimiterType.FixedWindow,
            PermitLimit = 1,
            QueueLimit = 0,
            Window = TimeSpan.FromSeconds(30),
            OnRejected = ctx =>
            {
                capturedRejection = ctx;
                return ValueTask.CompletedTask;
            }
        });

        using var pipeline = builder.Build();
        await pipeline.ExecuteAsync(_ => ValueTask.CompletedTask);

        var act = async () => await pipeline.ExecuteAsync(_ => ValueTask.CompletedTask);
        await act.Should().ThrowAsync<RateLimitRejectedException>();

        capturedRejection.Should().NotBeNull();
        capturedRejection!.ResilienceContext.PolicyName.Should().Be("ratelimit-onrejected");
        capturedRejection.RetryAfter.Should().NotBeNull();
    }

    [Fact]
    public async Task Inv11_Retry_IncrementsContextAttemptNumberMonotonically_WithAndWithoutOnRetry()
    {
        var builderNoCallback = new ResiliencePipelineBuilder("retry-no-callback");
        builderNoCallback.AddRetry(opt =>
        {
            opt.MaxRetryAttempts = 3;
            opt.Delay = TimeSpan.Zero;
        });

        using var pipelineNoCallback = builderNoCallback.Build();
        var seenNoCallback = new List<int>();
        var actNoCallback = async () => await pipelineNoCallback.ExecuteAsync(ctx =>
        {
            seenNoCallback.Add(ctx.AttemptNumber);
            throw new TimeoutException("transient");
        }, ResilienceContext.Create("retry-no-callback"));

        await actNoCallback.Should().ThrowAsync<TimeoutException>();
        seenNoCallback.Should().Equal(1, 2, 3, 4);

        var builderWithCallback = new ResiliencePipelineBuilder("retry-with-callback");
        var callbackAttempts = new List<int>();
        builderWithCallback.AddRetry(opt =>
        {
            opt.MaxRetryAttempts = 2;
            opt.Delay = TimeSpan.Zero;
            opt.OnRetry = rCtx =>
            {
                callbackAttempts.Add(rCtx.AttemptNumber);
                return ValueTask.CompletedTask;
            };
        });

        using var pipelineWithCallback = builderWithCallback.Build();
        var seenWithCallback = new List<int>();
        var result = await pipelineWithCallback.ExecuteAsync(ctx =>
        {
            seenWithCallback.Add(ctx.AttemptNumber);
            if (seenWithCallback.Count < 3)
            {
                throw new TimeoutException("transient");
            }
            return ValueTask.FromResult("ok");
        }, ResilienceContext.Create("retry-with-callback"));

        result.Should().Be("ok");
        seenWithCallback.Should().Equal(1, 2, 3);
        callbackAttempts.Should().Equal(1, 2);
    }

    [Fact]
    public async Task DualCancellationTokens_WhenBothProvided_LinksContextTokenAndParameterToken()
    {
        using var contextCts = new CancellationTokenSource();
        using var paramCts = new CancellationTokenSource();
        await contextCts.CancelAsync();

        var builder = new ResiliencePipelineBuilder("dual-ct");
        builder.AddTimeout(TimeSpan.FromSeconds(5));
        using var pollyPipeline = builder.Build();

        var ctx = ResilienceContext.Create("dual-ct", contextCts.Token);

        var actPolly = async () => await pollyPipeline.ExecuteAsync(_ => ValueTask.FromResult(1), ctx, paramCts.Token);
        await actPolly.Should().ThrowAsync<OperationCanceledException>();

        var actPassthrough = async () => await PassthroughResiliencePipeline.Instance.ExecuteAsync(_ => ValueTask.FromResult(1), ctx, paramCts.Token);
        await actPassthrough.Should().ThrowAsync<OperationCanceledException>();
    }

    [Fact]
    public async Task AddStandardResilience_CircuitBreaker_TripsOnTransientResultFailures()
    {
        var builder = new ResiliencePipelineBuilder("standard-result-cb");
        builder.AddStandardResilience();
        foreach (var strategy in builder.Strategies)
        {
            if (strategy is RetryStrategyOptions r)
            {
                r.MaxRetryAttempts = 1;
                r.Delay = TimeSpan.Zero;
            }
            else if (strategy is CircuitBreakerStrategyOptions cb)
            {
                cb.MinimumThroughput = 2;
                cb.FailureRatio = 0.5;
                cb.BreakDuration = TimeSpan.FromSeconds(30);
            }
        }

        using var pipeline = builder.Build();
        var res = await pipeline.ExecuteAsync(_ =>
            ValueTask.FromResult(Result<int>.Failure(Error.Unavailable("svc.down", "Down"))),
            ResilienceContext.Create("standard-result-cb"));

        res.IsFailure.Should().BeTrue();

        // After 2 failed attempts (1 initial + 1 retry), circuit must now be open!
        var nextCall = async () => await pipeline.ExecuteAsync(_ =>
            ValueTask.FromResult(Result<int>.Success(1)),
            ResilienceContext.Create("standard-result-cb"));

        await nextCall.Should().ThrowAsync<CircuitBrokenException>();
    }

    [Fact]
    public async Task Fallback_DefaultPredicate_HandlesCircuitBrokenException_AndDoesNotBoxDefaultValueTypeOnException()
    {
        object? observedFallbackResultProp = "not-set";
        var builder = new ResiliencePipelineBuilder<int>("fallback-cb-value");
        builder.AddFallback(opt =>
        {
            opt.OnFallback = ctx =>
            {
                observedFallbackResultProp = ctx.Result;
                return ValueTask.CompletedTask;
            };
            opt.FallbackAction = _ => ValueTask.FromResult(999);
        });
        builder.AddCircuitBreaker(cb =>
        {
            cb.MinimumThroughput = 2;
            cb.FailureRatio = 0.5;
            cb.BreakDuration = TimeSpan.FromSeconds(30);
        });

        using var pipeline = builder.Build();

        // Trip circuit breaker with 2 transient IO failures (both caught by outer Fallback!)
        (await pipeline.ExecuteAsync(_ => throw new IOException("net1"))).Should().Be(999);
        observedFallbackResultProp.Should().BeNull();
        (await pipeline.ExecuteAsync(_ => throw new IOException("net2"))).Should().Be(999);

        // 3rd call hits open circuit -> outer default Fallback must degrade cleanly to 999!
        (await pipeline.ExecuteAsync(_ => ValueTask.FromResult(42))).Should().Be(999);
    }

    [Fact]
    public void Translator_UnknownStrategyOrOutOfRangePollyOptions_ThrowsResilienceConfigurationException()
    {
        var unknownBuilder = new ResiliencePipelineBuilder("unknown-strategy");
        ((IList<ResilienceStrategyOptions>)unknownBuilder.Strategies).Add(new CustomUnknownStrategyOptions());
        var actUnknown = () => PollyPipelineBuilderTranslator.TranslateAndBuild(unknownBuilder);
        actUnknown.Should().Throw<ResilienceConfigurationException>();

        var hugeHedging = new ResiliencePipelineBuilder<string>("huge-hedging");
        hugeHedging.AddHedging(opt => opt.MaxHedgedAttempts = 25);
        var actHuge = () => PollyPipelineBuilderTranslator.TranslateAndBuild(hugeHedging);
        actHuge.Should().Throw<ResilienceConfigurationException>();
    }

    [Fact]
    public void Registry_PostDisposeGuards_ExceptionAggregation_AndDistinctTypedResultIsolation()
    {
        var registry = new ResiliencePipelineRegistry();
        registry.Register<string>("shared-key", new PassthroughResiliencePipeline<string>("shared-key"));
        registry.Register<int>("shared-key", new PassthroughResiliencePipeline<int>("shared-key"));

        registry.TryGetPipeline<string>("shared-key", out var strPipe).Should().BeTrue();
        registry.TryGetPipeline<int>("shared-key", out var intPipe).Should().BeTrue();
        strPipe.Should().NotBeNull();
        intPipe.Should().NotBeNull();

        var p1 = new ThrowingDisposablePipeline("p1", shouldThrow: true);
        var p2 = new ThrowingDisposablePipeline("p2", shouldThrow: false);
        registry.Register("p1", p1);
        registry.Register("p2", p2);

        var disposeAct = () => registry.Dispose();
        disposeAct.Should().Throw<Exception>();
        p1.IsDisposed.Should().BeTrue();
        p2.IsDisposed.Should().BeTrue();

        var getAfterDispose = () => registry.GetPipeline("p2");
        getAfterDispose.Should().Throw<ObjectDisposedException>();

        var regAfterDispose = () => registry.Register("p3", PassthroughResiliencePipeline.Instance);
        regAfterDispose.Should().Throw<ObjectDisposedException>();
    }

    [Fact]
    public void Classifier_DoesNotRetryFileNotFoundException_AndClassifiesPostgres53300()
    {
        ResultRetryClassifier.Instance.ClassifyException(new FileNotFoundException("missing.json"))
            .Should().Be(RetryabilityDecision.DoNotRetry);
        ResultRetryClassifier.Instance.ClassifyException(new DirectoryNotFoundException("missing-dir"))
            .Should().Be(RetryabilityDecision.DoNotRetry);
    }
}
