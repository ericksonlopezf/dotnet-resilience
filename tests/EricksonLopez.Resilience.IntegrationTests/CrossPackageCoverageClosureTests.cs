// Copyright © Erickson Lopez. MIT License.
using System;
using System.Collections.Generic;
using System.Data.Common;
using System.Diagnostics;
using System.Diagnostics.CodeAnalysis;
using System.IO;
using System.Net;
using System.Net.Http;
using System.Net.Sockets;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using AwesomeAssertions;
using EricksonLopez.Mediator;
using EricksonLopez.Resilience.AspNetCore.Extensions;
using EricksonLopez.Resilience.AspNetCore.Filters;
using EricksonLopez.Resilience.AspNetCore.HealthChecks;
using EricksonLopez.Resilience.AspNetCore.Http;
using EricksonLopez.Resilience.AspNetCore.Metadata;
using EricksonLopez.Resilience.AspNetCore.Middleware;
using EricksonLopez.Resilience.Builder;
using EricksonLopez.Resilience.Classification;
using EricksonLopez.Resilience.DependencyInjection;
using EricksonLopez.Resilience.Exceptions;
using EricksonLopez.Resilience.Extensions;
using EricksonLopez.Resilience.Mediator.Behaviors;
using EricksonLopez.Resilience.OpenTelemetry;
using EricksonLopez.Resilience.Options;
using EricksonLopez.Resilience.Pipelines;
using EricksonLopez.Resilience.Polly.Adapters;
using EricksonLopez.Resilience.Polly.Builders;
using EricksonLopez.Resilience.Polly.Registration;
using EricksonLopez.Resilience.Registry;
using EricksonLopez.Result;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Http.Features;
using Microsoft.AspNetCore.Routing;
using Microsoft.AspNetCore.Routing.Patterns;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Diagnostics.HealthChecks;
using Xunit;

namespace EricksonLopez.Resilience.IntegrationTests;

/// <summary>
/// Cross-package branch and edge-path verification suite ensuring Coverlet OpenCover instrumentation
/// exercises defensive branches across all 7 production assemblies without friend-assembly skipping.
/// </summary>
public sealed class CrossPackageCoverageClosureTests
{
    [Fact]
    public async Task Abstractions_IResiliencePipelineRegistry_DefaultInterfaceMethods_GuardAndThrowDeterministically()
    {
        IResiliencePipelineRegistry minimal = new MinimalUntypedOnlyRegistry();

        Action nullGet = () => minimal.GetPipeline<string>(null!);
        Action wsGet = () => minimal.GetPipeline<string>("   ");
        Action validGet = () => minimal.GetPipeline<string>("missing-policy");
        Action nullTry = () => minimal.TryGetPipeline<string>(null!, out _);
        Action wsTry = () => minimal.TryGetPipeline<string>("", out _);

        nullGet.Should().Throw<ArgumentException>();
        wsGet.Should().Throw<ArgumentException>();
        validGet.Should().Throw<ResiliencePolicyNotFoundException>()
            .Which.PolicyName.Should().Be("missing-policy");
        nullTry.Should().Throw<ArgumentException>();
        wsTry.Should().Throw<ArgumentException>();

        minimal.TryGetPipeline<string>("missing-policy", out var found).Should().BeFalse();
        found.Should().BeNull();

        minimal.Dispose();
        await minimal.DisposeAsync();
    }

    [Fact]
    public async Task Mediator_NonResilientRequest_AsyncSlowPaths_HonorCancelableAndUncancelableTokens()
    {
        var registry = new ResiliencePipelineRegistry();
        var executor = new PollyResilienceExecutor(registry);
        var behavior = new ResiliencePipelineBehavior<PlainQuery, string>(executor);

        // 1. Non-cancelable token slow async path (line 85)
        var res1 = await behavior.Handle(
            new PlainQuery(),
            new AsyncYieldNext("slow-ok"),
            CancellationToken.None);
        res1.Should().Be("slow-ok");

        // 2. Cancelable token slow async path completing normally (lines 80-82)
        using var ctsOk = new CancellationTokenSource();
        var res2 = await behavior.Handle(
            new PlainQuery(),
            new AsyncYieldNext("cancelable-ok"),
            ctsOk.Token);
        res2.Should().Be("cancelable-ok");

        // 3. Cancelable token cancelled mid-flight
        using var ctsCancel = new CancellationTokenSource(15);
        Func<Task> cancelAct = async () => await behavior.Handle(
            new PlainQuery(),
            new InfiniteWaitNext(),
            ctsCancel.Token);
        await cancelAct.Should().ThrowAsync<OperationCanceledException>();
    }

    [Fact]
    public async Task Core_PassthroughTyped_ValidatorEnums_DbClassifiers_AndResultClassifier_CoverAllBranches()
    {
        PollyResilienceRegistration.Initialize();

        // PassthroughResiliencePipeline.For<T>() cached singleton
        var p1 = PassthroughResiliencePipeline.For<string>();
        var p2 = PassthroughResiliencePipeline.For<string>();
        p1.Should().BeSameAs(p2);
        (await p1.ExecuteAsync(_ => ValueTask.FromResult("fast"))).Should().Be("fast");

        // Typed builder AddConcurrencyLimiter + AddStandardResilience (including transient Result failure -> success)
        var typedBuilder = new ResiliencePipelineBuilder<Result<int>>("typed-concurrency")
            .AddConcurrencyLimiter(4, 2)
            .AddStandardResilience();
        using var typedPipeline = typedBuilder.Build();
        var stdAttempts = 0;
        var okRes = await typedPipeline.ExecuteAsync(_ =>
            ValueTask.FromResult(++stdAttempts == 1
                ? Result<int>.Failure(Error.Unavailable("svc.down", "temporary"))
                : Result<int>.Success(42)));
        okRes.IsSuccess.Should().BeTrue();

        // Invalid enum values in ResilienceStrategyValidator (exercised via public builder entrypoints)
        Action badBackoff = () => new ResiliencePipelineBuilder("bad-b")
            .AddRetry(new RetryStrategyOptions { BackoffType = (BackoffType)250 });
        Action badLimiter = () => new ResiliencePipelineBuilder("bad-l")
            .AddRateLimiter(new RateLimiterStrategyOptions { LimiterType = (RateLimiterType)250 });
        badBackoff.Should().Throw<ResilienceConfigurationException>();
        badLimiter.Should().Throw<ResilienceConfigurationException>();

        // DbExceptionTransientClassifier exhaustive branches
        var dbClassifier = DbExceptionTransientClassifier.Instance;
        dbClassifier.IsTransient(null!).Should().BeFalse();

        // Depth > 16 protection
        Exception deep = new SyntheticDbException(isTransient: true, sqlState: null, errorCode: 0);
        for (var i = 0; i < 18; i++)
        {
            deep = new InvalidOperationException($"wrap-{i}", deep);
        }
        dbClassifier.IsTransient(deep).Should().BeFalse();

        // AggregateException top-level (transient and non-transient) + inner AggregateException
        dbClassifier.IsTransient(new AggregateException(
            new InvalidOperationException("perm"),
            new SyntheticDbException(true, null, 0))).Should().BeTrue();
        dbClassifier.IsTransient(new AggregateException(
            new InvalidOperationException("perm1"),
            new ArgumentException("perm2"))).Should().BeFalse();
        dbClassifier.IsTransient(new InvalidOperationException(
            "outer-wrap",
            new AggregateException(new SyntheticDbException(false, "40P01", 0)))).Should().BeTrue();
        dbClassifier.IsTransient(new InvalidOperationException(
            "outer-wrap-false",
            new AggregateException(new ArgumentException("bad")))).Should().BeFalse();

        // All SQLSTATEs
        foreach (var state in new[] { "40P01", "40001", "08000", "08003", "08006", "53300", "53400", "57P01", "57P03" })
        {
            dbClassifier.IsTransient(new SyntheticDbException(false, state, 0)).Should().BeTrue(state);
        }
        dbClassifier.IsTransient(new SyntheticDbException(false, "23505", 0)).Should().BeFalse();

        // All ErrorCodes
        foreach (var code in new[] { 1205, 1213, 3960, 10053, 10054, 10060, 40613, 40197, 40501, 49918, 49919, 49920 })
        {
            dbClassifier.IsTransient(new SyntheticDbException(false, null, code)).Should().BeTrue(code.ToString());
        }
        dbClassifier.IsTransient(new SyntheticDbException(false, null, 99999)).Should().BeFalse();

        // DelegateDatabaseTransientClassifier
        Action nullDel = () => _ = new DelegateDatabaseTransientClassifier(null!);
        nullDel.Should().Throw<ArgumentNullException>();
        var customDb = new DelegateDatabaseTransientClassifier(ex => ex.Message == "custom-db-transient");
        ResultRetryClassifier.RegisterDatabaseClassifier(customDb);
        // Duplicate registration must be idempotently ignored
        ResultRetryClassifier.RegisterDatabaseClassifier(customDb);
        ResultRetryClassifier.Instance.ClassifyException(new CustomUnknownException("custom-db-transient"))
            .Should().Be(RetryabilityDecision.Retry);

        // Local file-system deterministic IOExceptions must all be DoNotRetry
        ResultRetryClassifier.Instance.ClassifyException(new FileNotFoundException()).Should().Be(RetryabilityDecision.DoNotRetry);
        ResultRetryClassifier.Instance.ClassifyException(new DirectoryNotFoundException()).Should().Be(RetryabilityDecision.DoNotRetry);
        ResultRetryClassifier.Instance.ClassifyException(new PathTooLongException()).Should().Be(RetryabilityDecision.DoNotRetry);
        ResultRetryClassifier.Instance.ClassifyException(new DriveNotFoundException()).Should().Be(RetryabilityDecision.DoNotRetry);
        ResultRetryClassifier.Instance.ClassifyException(new FileLoadException()).Should().Be(RetryabilityDecision.DoNotRetry);

        // HttpRequestException with null StatusCode + inner SocketException vs ArgumentException
        ResultRetryClassifier.Instance.ClassifyException(
            new HttpRequestException("net", new SocketException((int)SocketError.ConnectionReset)))
            .Should().Be(RetryabilityDecision.Retry);
        ResultRetryClassifier.Instance.ClassifyException(
            new HttpRequestException("bad-arg", new ArgumentException("invalid")))
            .Should().Be(RetryabilityDecision.DoNotRetry);

        // AggregateException poison-pill lattice in ResultRetryClassifier
        ResultRetryClassifier.Instance.ClassifyException(
            new AggregateException(new TimeoutException(), new ArgumentException("poison")))
            .Should().Be(RetryabilityDecision.DoNotRetry);
        ResultRetryClassifier.Instance.ClassifyException(
            new AggregateException(new CustomUnknownException("unknown1"), new CustomUnknownException("unknown2")))
            .Should().Be(RetryabilityDecision.Undetermined);
    }

    [Fact]
    public async Task Core_ResiliencePipelineRegistry_PostDisposeGuards_AndSyncAsyncDisposalExceptionAggregation()
    {
        // 1. Post-dispose ObjectDisposedException on Register & Register<T>
        var regDisposed = new ResiliencePipelineRegistry();
        regDisposed.Dispose();
        regDisposed.Dispose(); // idempotent second call
        Action regAfter = () => regDisposed.Register("p", PassthroughResiliencePipeline.Instance);
        Action regTypedAfter = () => regDisposed.Register("p", PassthroughResiliencePipeline.For<int>());
        regAfter.Should().Throw<ObjectDisposedException>();
        regTypedAfter.Should().Throw<ObjectDisposedException>();

        // 2. Single exception rethrown via ExceptionDispatchInfo on sync Dispose()
        var regSingleSync = new ResiliencePipelineRegistry();
        regSingleSync.Register("typed-throw", new ThrowingTypedSyncOnlyPipeline<int>(throwOnSync: true));
        Action singleSyncAct = () => regSingleSync.Dispose();
        singleSyncAct.Should().Throw<InvalidOperationException>().WithMessage("typed-sync-boom");

        // 3. Multiple exceptions aggregated into AggregateException on sync Dispose()
        var regMultiSync = new ResiliencePipelineRegistry();
        regMultiSync.Register("untyped-throw", new ThrowingUntypedPipeline(throwSync: true, throwAsync: false));
        regMultiSync.Register("typed-throw", new ThrowingTypedSyncOnlyPipeline<int>(throwOnSync: true));
        Action multiSyncAct = () => regMultiSync.Dispose();
        multiSyncAct.Should().Throw<AggregateException>()
            .Which.InnerExceptions.Should().HaveCount(2);

        // 4. Async DisposeAsync() covering untyped throw, typed IAsyncDisposable throw, and typed sync-only IDisposable
        var regMultiAsync = new ResiliencePipelineRegistry();
        regMultiAsync.Register("untyped-async-throw", new ThrowingUntypedPipeline(throwSync: false, throwAsync: true));
        regMultiAsync.Register("typed-async-throw", new ThrowingTypedAsyncPipeline<string>());
        regMultiAsync.Register("typed-sync-ok", new ThrowingTypedSyncOnlyPipeline<int>(throwOnSync: false));
        regMultiAsync.Register("typed-sync-throw", new ThrowingTypedSyncOnlyPipeline<double>(throwOnSync: true));

        Func<Task> multiAsyncAct = async () => await regMultiAsync.DisposeAsync();
        (await multiAsyncAct.Should().ThrowAsync<AggregateException>())
            .Which.InnerExceptions.Should().HaveCount(3);

        // Idempotent second DisposeAsync()
        await regMultiAsync.DisposeAsync();
    }

    [Fact]
    public async Task Polly_TranslatorAndAdapters_UnknownStrategy_BuildCleanup_Sub10MsTimeout_DualTokens_AndSyncCircuitThrows()
    {
        PollyResilienceRegistration.Initialize();

        // 1. Unknown ResilienceStrategyOptions subclass AND null strategy entry in untyped & typed TranslateAndBuild + DisposeTracked cleanup
        var untypedBad = new ResiliencePipelineBuilder("untyped-unknown");
        untypedBad.AddRateLimiter(new RateLimiterStrategyOptions { PermitLimit = 2, Window = TimeSpan.FromSeconds(5) });
        ((List<ResilienceStrategyOptions>)untypedBad.Strategies).Add(new UnknownCustomStrategyOptions());
        Action untypedUnknownAct = () => PollyPipelineBuilderTranslator.TranslateAndBuild(untypedBad);
        untypedUnknownAct.Should().Throw<ResilienceConfigurationException>()
            .WithMessage("*Unsupported resilience strategy options type*");

        var untypedNullStrategy = new ResiliencePipelineBuilder("untyped-null-strategy");
        ((List<ResilienceStrategyOptions>)untypedNullStrategy.Strategies).Add(null!);
        Action untypedNullAct = () => PollyPipelineBuilderTranslator.TranslateAndBuild(untypedNullStrategy);
        untypedNullAct.Should().Throw<ResilienceConfigurationException>()
            .WithMessage("*'null'*");

        var typedBad = new ResiliencePipelineBuilder<string>("typed-unknown");
        typedBad.AddRateLimiter(new RateLimiterStrategyOptions { PermitLimit = 2, Window = TimeSpan.FromSeconds(5) });
        ((List<ResilienceStrategyOptions>)typedBad.Strategies).Add(new UnknownCustomStrategyOptions());
        Action typedUnknownAct = () => PollyPipelineBuilderTranslator.TranslateAndBuild(typedBad);
        typedUnknownAct.Should().Throw<ResilienceConfigurationException>()
            .WithMessage("*Unsupported resilience strategy options type*");

        var typedNullStrategy = new ResiliencePipelineBuilder<string>("typed-null-strategy");
        ((List<ResilienceStrategyOptions>)typedNullStrategy.Strategies).Add(null!);
        Action typedNullAct = () => PollyPipelineBuilderTranslator.TranslateAndBuild(typedNullStrategy);
        typedNullAct.Should().Throw<ResilienceConfigurationException>()
            .WithMessage("*'null'*");

        // 2. Polly ValidationException catch + DisposeTracked cleanup when post-mutated options violate Polly limit
        var untypedHedgeOpt = new HedgingStrategyOptions { MaxHedgedAttempts = 2 };
        var untypedPollyInvalid = new ResiliencePipelineBuilder("untyped-polly-invalid");
        untypedPollyInvalid.AddRateLimiter(new RateLimiterStrategyOptions { PermitLimit = 2, Window = TimeSpan.FromSeconds(5) });
        untypedPollyInvalid.AddHedging(untypedHedgeOpt);
        untypedHedgeOpt.MaxHedgedAttempts = -5;
        Action untypedPollyAct = () => PollyPipelineBuilderTranslator.TranslateAndBuild(untypedPollyInvalid);
        untypedPollyAct.Should().Throw<ResilienceConfigurationException>();

        var typedHedgeOpt = new HedgingStrategyOptions<string> { MaxHedgedAttempts = 2 };
        var typedPollyInvalid = new ResiliencePipelineBuilder<string>("typed-polly-invalid");
        typedPollyInvalid.AddRateLimiter(new RateLimiterStrategyOptions { PermitLimit = 2, Window = TimeSpan.FromSeconds(5) });
        typedPollyInvalid.AddHedging(typedHedgeOpt);
        typedHedgeOpt.MaxHedgedAttempts = 500;
        Action typedPollyAct = () => PollyPipelineBuilderTranslator.TranslateAndBuild(typedPollyInvalid);
        typedPollyAct.Should().Throw<ResilienceConfigurationException>();

        // 2b. SlidingWindow < 4 ticks guard
        var sub4Ticks = new ResiliencePipelineBuilder("sub4-ticks");
        var rlSub4 = new RateLimiterStrategyOptions { LimiterType = RateLimiterType.SlidingWindow, Window = TimeSpan.FromSeconds(1) };
        sub4Ticks.AddRateLimiter(rlSub4);
        rlSub4.Window = TimeSpan.FromTicks(2);
        Action sub4Act = () => PollyPipelineBuilderTranslator.TranslateAndBuild(sub4Ticks);
        sub4Act.Should().Throw<ResilienceConfigurationException>();

        // 3. Sub-10ms Timeout (< 10ms TimeoutGenerator branch) + untyped HedgingStrategyOptions on typed builder
        var timeoutFired = 0;
        var sub10Typed = new ResiliencePipelineBuilder<string>("sub10-typed")
            .AddTimeout(new TimeoutStrategyOptions
            {
                Timeout = TimeSpan.FromMilliseconds(250),
                OnTimeout = _ => { Interlocked.Increment(ref timeoutFired); return ValueTask.CompletedTask; }
            });
        ((List<ResilienceStrategyOptions>)sub10Typed.Strategies).Add(new HedgingStrategyOptions
        {
            MaxHedgedAttempts = 1,
            Delay = TimeSpan.Zero,
            ShouldHandleResult = r => r is "retry-me"
        });

        await using (var sub10Pipeline = PollyPipelineBuilderTranslator.TranslateAndBuild(sub10Typed))
        {
            var attempts = 0;
            var val = await sub10Pipeline.ExecuteAsync(_ =>
            {
                return ValueTask.FromResult(++attempts == 1 ? "retry-me" : "hedged-ok");
            });
            val.Should().Be("hedged-ok");
        }

        // 4. Open CircuitBreaker exercising ALL overloads + dual cancelable tokens (ResolveEffectiveContext linked CTS) + sub-500ms SamplingDuration
        var cbBuilder = new ResiliencePipelineBuilder("sync-cb-untyped")
            .AddCircuitBreaker(new CircuitBreakerStrategyOptions
            {
                MinimumThroughput = 2,
                FailureRatio = 0.5,
                SamplingDuration = TimeSpan.FromMilliseconds(200),
                BreakDuration = TimeSpan.FromSeconds(30)
            });
        await using var cbUntyped = PollyPipelineBuilderTranslator.TranslateAndBuild(cbBuilder);

        for (var i = 0; i < 2; i++)
        {
            Func<Task> trip = async () => await cbUntyped.ExecuteAsync(_ => throw new TimeoutException("trip"));
            await trip.Should().ThrowAsync<TimeoutException>();
        }

        using var cts1 = new CancellationTokenSource();
        using var cts2 = new CancellationTokenSource();
        var ctxWithToken = new ResilienceContext("sync-cb-untyped", cancellationToken: cts1.Token);
        var ctxWithoutToken = new ResilienceContext("sync-cb-untyped", cancellationToken: CancellationToken.None);

        // Exercise every overload against open circuit + linked tokens
        await ((Func<Task>)(async () => await cbUntyped.ExecuteAsync(_ => ValueTask.CompletedTask, cts2.Token)))
            .Should().ThrowAsync<CircuitBrokenException>();
        await ((Func<Task>)(async () => await cbUntyped.ExecuteAsync(_ => ValueTask.CompletedTask, ctxWithToken, cts2.Token)))
            .Should().ThrowAsync<CircuitBrokenException>();
        await ((Func<Task>)(async () => await cbUntyped.ExecuteAsync(_ => ValueTask.CompletedTask, ctxWithoutToken, cts2.Token)))
            .Should().ThrowAsync<CircuitBrokenException>();
        await ((Func<Task>)(async () => await cbUntyped.ExecuteAsync(_ => ValueTask.FromResult(1), ctxWithToken, cts2.Token)))
            .Should().ThrowAsync<CircuitBrokenException>();

        var cbTypedTransitions = 0;
        var cbTypedBuilder = new ResiliencePipelineBuilder<int>("sync-cb-typed")
            .AddCircuitBreaker(new CircuitBreakerStrategyOptions
            {
                MinimumThroughput = 2,
                FailureRatio = 0.5,
                SamplingDuration = TimeSpan.FromMilliseconds(200),
                BreakDuration = TimeSpan.FromMilliseconds(25),
                ShouldHandleResult = r => r is -1,
                OnCircuitOpened = _ => { Interlocked.Increment(ref cbTypedTransitions); return ValueTask.CompletedTask; },
                OnCircuitHalfOpened = _ => { Interlocked.Increment(ref cbTypedTransitions); return ValueTask.CompletedTask; },
                OnCircuitClosed = _ => { Interlocked.Increment(ref cbTypedTransitions); return ValueTask.CompletedTask; }
            });
        await using var cbTyped = PollyPipelineBuilderTranslator.TranslateAndBuild(cbTypedBuilder);
        (await cbTyped.ExecuteAsync(_ => ValueTask.FromResult(-1))).Should().Be(-1);
        (await cbTyped.ExecuteAsync(_ => ValueTask.FromResult(-1))).Should().Be(-1);

        // Wait for 25ms break duration to recover via result-opened circuit -> HalfOpen -> Closed (with LastException == null)
        await Task.Delay(45);
        (await cbTyped.ExecuteAsync(_ => ValueTask.FromResult(100))).Should().Be(100);
        cbTypedTransitions.Should().Be(3);

        // Re-open with longer break to test sync CircuitBrokenException throws across overloads + outer Fallback catching inner BrokenCircuitException
        var cbOpenTypedBuilder = new ResiliencePipelineBuilder<int>("sync-cb-typed-open")
            .AddCircuitBreaker(new CircuitBreakerStrategyOptions
            {
                MinimumThroughput = 2,
                FailureRatio = 0.5,
                SamplingDuration = TimeSpan.FromSeconds(10),
                BreakDuration = TimeSpan.FromSeconds(30),
                ShouldHandleResult = r => r is -1
            });
        await using var cbOpenTyped = PollyPipelineBuilderTranslator.TranslateAndBuild(cbOpenTypedBuilder);
        (await cbOpenTyped.ExecuteAsync(_ => ValueTask.FromResult(-1))).Should().Be(-1);
        (await cbOpenTyped.ExecuteAsync(_ => ValueTask.FromResult(-1))).Should().Be(-1);

        await ((Func<Task>)(async () => await cbOpenTyped.ExecuteAsync(_ => ValueTask.FromResult(1), cts2.Token)))
            .Should().ThrowAsync<CircuitBrokenException>();
        await ((Func<Task>)(async () => await cbOpenTyped.ExecuteAsync(_ => ValueTask.FromResult(1), ctxWithToken, cts2.Token)))
            .Should().ThrowAsync<CircuitBrokenException>();
        await ((Func<Task>)(async () => await cbOpenTyped.ExecuteAsync(_ => ValueTask.FromResult(1), ctxWithoutToken, cts2.Token)))
            .Should().ThrowAsync<CircuitBrokenException>();

        // Named outer Fallback wrapping inner sub-10ms Timeout (covers MapInnerPollyException policyName != null + TimeoutRejectedException)
        var fbOverTimeout = new ResiliencePipelineBuilder<int>("fb-over-timeout")
            .AddFallback(new FallbackStrategyOptions<int>
            {
                Name = "named-fallback-strategy",
                FallbackAction = ctx =>
                {
                    ctx.Exception.Should().BeOfType<ResilienceTimeoutException>();
                    return ValueTask.FromResult(888);
                }
            })
            .AddTimeout(new TimeoutStrategyOptions { Timeout = TimeSpan.FromMilliseconds(8) });
        await using var fbTimeoutPipeline = PollyPipelineBuilderTranslator.TranslateAndBuild(fbOverTimeout);
        var fbTimeoutVal = await fbTimeoutPipeline.ExecuteAsync(async ct =>
        {
            await Task.Delay(Timeout.InfiniteTimeSpan, ct).ConfigureAwait(false);
            return 0;
        });
        fbTimeoutVal.Should().Be(888);
        var fbOverRl = new ResiliencePipelineBuilder<int>("fb-over-rl")
            .AddFallback(new FallbackStrategyOptions<int>
            {
                FallbackAction = ctx =>
                {
                    ctx.Exception.Should().BeOfType<RateLimitRejectedException>();
                    return ValueTask.FromResult(777);
                }
            })
            .AddRateLimiter(new RateLimiterStrategyOptions
            {
                LimiterType = RateLimiterType.Concurrency,
                PermitLimit = 1,
                QueueLimit = 0
            });
        await using var fbRlPipeline = PollyPipelineBuilderTranslator.TranslateAndBuild(fbOverRl);
        var holdGate = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
        var enteredGate = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
        var holder = fbRlPipeline.ExecuteAsync(async _ =>
        {
            enteredGate.TrySetResult(true);
            await holdGate.Task.ConfigureAwait(false);
            return 1;
        }).AsTask();
        await enteredGate.Task.WaitAsync(TimeSpan.FromSeconds(3));
        var fallbackVal = await fbRlPipeline.ExecuteAsync(_ => ValueTask.FromResult(2));
        fallbackVal.Should().Be(777);
        holdGate.TrySetResult(true);
        (await holder).Should().Be(1);
    }

    [Fact]
    public async Task AspNetCore_DelegatingHandlerBufferExceptions_HasStartedGuards_StandardHandler_AndHealthCheck()
    {
        var services = new ServiceCollection();
        services.AddEricksonLopezResilience(opt =>
        {
            opt.AddPolicy("http-retry", b => b.AddRetry(new RetryStrategyOptions
            {
                MaxRetryAttempts = 2,
                Delay = TimeSpan.Zero,
                ShouldHandleResult = r => r is HttpResponseMessage { StatusCode: HttpStatusCode.ServiceUnavailable }
            }));
        });
        services.AddHttpClient("custom-buf")
            .AddResiliencePolicy("http-retry", o => o.MaxBufferSize = 32)
            .ConfigurePrimaryHttpMessageHandler(() => new StubHttpHandler((_, _) => Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK))));
        services.AddHttpClient("std-client")
            .AddStandardResilienceHandler("std-http-custom", pb => { })
            .ConfigurePrimaryHttpMessageHandler(() => new StubHttpHandler((_, attempt) =>
                Task.FromResult(new HttpResponseMessage(attempt == 1 ? HttpStatusCode.RequestTimeout : HttpStatusCode.OK))));

        await using var sp = services.BuildServiceProvider();
        var factory = sp.GetRequiredService<IHttpClientFactory>();

        // 1. Standard handler retries 500 -> 200 OK
        var stdClient = factory.CreateClient("std-client");
        using var stdResp = await stdClient.GetAsync("https://api.internal/health");
        stdResp.StatusCode.Should().Be(HttpStatusCode.OK);

        // 2. Non-seekable stream without Content-Length exceeding 32-byte MaxBufferSize inside LoadIntoBufferAsync
        var bufClient = factory.CreateClient("custom-buf");
        using var unmeasuredOversized = new UnmeasuredStreamContent(new byte[128]);
        Func<Task> overflowStreamAct = async () => await bufClient.PostAsync("https://api.internal/data", unmeasuredOversized);
        await overflowStreamAct.Should().ThrowAsync<InvalidOperationException>()
            .WithMessage("*exceeds the configured maximum buffer limit*");

        // 3. HttpContent directly throwing ArgumentOutOfRangeException during buffering
        using var argOutContent = new ThrowingArgOutOfRangeContent();
        Func<Task> argOutAct = async () => await bufClient.PostAsync("https://api.internal/data", argOutContent);
        await argOutAct.Should().ThrowAsync<InvalidOperationException>()
            .WithMessage("*exceeds the configured maximum buffer limit*");

        // 4. Retry attempt 1 returns 503, attempt 2 throws HttpRequestException -> catch block disposes lastAttemptResponse (line 113)
        var executor = sp.GetRequiredService<IResilienceExecutor>();
        var r503 = new TrackedHttpResponseMessage(HttpStatusCode.ServiceUnavailable);
        using var handlerThrow = new ResilienceDelegatingHandler(executor, "http-retry")
        {
            InnerHandler = new StubHttpHandler((_, attempt) =>
                attempt == 1
                    ? Task.FromResult<HttpResponseMessage>(r503)
                    : Task.FromException<HttpResponseMessage>(new HttpRequestException("boom-on-2")))
        };
        using var clientThrow = new HttpClient(handlerThrow);
        await ((Func<Task>)(() => clientThrow.GetAsync("https://api.internal/fail")))
            .Should().ThrowAsync<HttpRequestException>();
        r503.Disposed.Should().BeTrue();

        // 5. ResilienceMiddleware & ResilienceEndpointFilter with RouteEndpoint (RawText != null) when HttpResponse.HasStarted == true on failure, plus reentrancy short-circuit
        var endpoint = new RouteEndpoint(
            _ => Task.CompletedTask,
            RoutePatternFactory.Parse("/api/orders/{id}"),
            order: 0,
            new EndpointMetadataCollection(new ResilienceEndpointMetadata("http-retry")),
            "Orders");
        var startedCtx1 = CreateStartedHttpContext();
        startedCtx1.SetEndpoint(endpoint);
        var mw = new ResilienceMiddleware(_ => throw new HttpRequestException("mid-stream-fail"));
        await ((Func<Task>)(() => mw.InvokeAsync(startedCtx1, executor))).Should().ThrowAsync<HttpRequestException>();

        // Reentrancy short-circuit when key already set
        var reentrantCtx = new DefaultHttpContext();
        reentrantCtx.SetEndpoint(endpoint);
        reentrantCtx.Items["__EricksonLopez_Resilience_Enforced_http-retry"] = true;
        var reentrantCalls = 0;
        var mwReentrant = new ResilienceMiddleware(_ => { reentrantCalls++; return Task.CompletedTask; });
        await mwReentrant.InvokeAsync(reentrantCtx, executor);
        reentrantCalls.Should().Be(1);

        var startedCtx2 = CreateStartedHttpContext();
        startedCtx2.SetEndpoint(endpoint);
        startedCtx2.RequestServices = sp;
        var filter = new ResilienceEndpointFilter();
        var filterCtx = new DefaultEndpointFilterInvocationContext(startedCtx2);
        await ((Func<Task>)(async () => await filter.InvokeAsync(filterCtx, _ => throw new HttpRequestException("filter-started-fail"))))
            .Should().ThrowAsync<HttpRequestException>();

        var reentrantFilterCtx = new DefaultHttpContext { RequestServices = sp };
        reentrantFilterCtx.SetEndpoint(endpoint);
        reentrantFilterCtx.Items["__EricksonLopez_Resilience_Enforced_http-retry"] = true;
        var resFilter = await filter.InvokeAsync(new DefaultEndpointFilterInvocationContext(reentrantFilterCtx), _ => ValueTask.FromResult<object?>("bypassed"));
        resFilter.Should().Be("bypassed");

        // 6. HealthCheck constructor guard
        Action nullHc = () => _ = new ResilienceCircuitBreakerHealthCheck("p", null!);
        nullHc.Should().Throw<ArgumentNullException>();
    }

    [Fact]
    public void OpenTelemetry_And_DI_RemainingDefensiveBranches_CoveredCleanly()
    {
        // OpenTelemetry payload attachment, truncation, null activity, and custom sanitizer returning null
        using var listener = new ActivityListener
        {
            ShouldListenTo = s => s.Name == ResilienceActivitySource.SourceName,
            Sample = (ref ActivityCreationOptions<ActivityContext> _) => ActivitySamplingResult.AllDataAndRecorded
        };
        ActivitySource.AddActivityListener(listener);

        ResilienceActivitySource.AttachRequestPayload(null, "ignored");
        ResilienceActivitySource.AttachResponsePayload(null, "ignored");

        var prevMaxLen = ResilienceMeter.MaxOperationNameLength;
        ResilienceMeter.MaxOperationNameLength = -10;
        ResilienceMeter.MaxOperationNameLength.Should().Be(64);
        ResilienceMeter.MaxOperationNameLength = prevMaxLen;

        var prevEnrich = ResilienceActivitySource.EnrichWithPayload;
        ResilienceActivitySource.EnrichWithPayload = true;
        try
        {
            using var blankAct = ResilienceActivitySource.StartExecutionActivity("", "   ");
            blankAct.Should().NotBeNull();
            using var act = ResilienceActivitySource.StartExecutionActivity("otel-policy", "op", "tenant-a", "corr-1");
            act.Should().NotBeNull();
            ResilienceActivitySource.AttachRequestPayload(act, null);
            ResilienceActivitySource.AttachResponsePayload(act, null);
            ResilienceActivitySource.AttachRequestPayload(act, "Bearer secret-token-1234567890-long-payload", maxPayloadLength: 12);
            ResilienceActivitySource.AttachResponsePayload(act, "{\"api_key\":\"xyz9876543210\"}", maxPayloadLength: 10);

            var prev = ResilienceActivitySource.ExceptionSanitizer;
            try
            {
                ResilienceActivitySource.ExceptionSanitizer = null!;
                ResilienceActivitySource.ExceptionSanitizer = _ => ("   ", "   ");
                ResilienceActivitySource.RecordException(act, new InvalidOperationException("sanitize-empty"));
            }
            finally
            {
                ResilienceActivitySource.ExceptionSanitizer = prev;
            }
        }
        finally
        {
            ResilienceActivitySource.EnrichWithPayload = prevEnrich;
        }

        // DI configuration defensive branches: Order binding, undefined enum numeric strings, NaN/Infinity FailureRatio, bare-integer TimeSpan fallback
        var config = new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?>
            {
                ["Retry:BackoffType"] = "999",
                ["Retry:Order"] = "2",
                ["Retry:Name"] = "custom-retry",
                ["CB1:FailureRatio"] = "NaN",
                ["CB2:FailureRatio"] = "Infinity",
                ["RL:LimiterType"] = "999",
                ["Timeout:Timeout"] = "15"
            })
            .Build();

        var boundRetry = config.GetSection("Retry").BindRetryOptions();
        boundRetry.Order.Should().Be(2);
        boundRetry.Name.Should().Be("custom-retry");
        boundRetry.BackoffType.Should().Be(BackoffType.ExponentialWithJitter);

        var boundCb1 = config.GetSection("CB1").BindCircuitBreakerOptions();
        boundCb1.FailureRatio.Should().Be(0.5);
        var boundCb2 = config.GetSection("CB2").BindCircuitBreakerOptions();
        boundCb2.FailureRatio.Should().Be(0.5);

        var boundRl = config.GetSection("RL").BindRateLimiterOptions();
        boundRl.LimiterType.Should().Be(RateLimiterType.SlidingWindow);

        var boundTimeout = config.GetSection("Timeout").BindTimeoutOptions();
        boundTimeout.Timeout.Should().Be(TimeSpan.FromSeconds(30));
    }

    private static HttpContext CreateStartedHttpContext()
    {
        var features = new FeatureCollection();
        features.Set<IHttpRequestFeature>(new HttpRequestFeature { Method = "POST", Path = "/orders" });
        features.Set<IHttpResponseFeature>(new StartedHttpResponseFeature());
        return new DefaultHttpContext(features);
    }

    private sealed class StartedHttpResponseFeature : IHttpResponseFeature
    {
        public int StatusCode { get; set; } = 200;
        public string? ReasonPhrase { get; set; }
        public IHeaderDictionary Headers { get; set; } = new HeaderDictionary();
        public Stream Body { get; set; } = Stream.Null;
        public bool HasStarted => true;
        public void OnStarting(Func<object, Task> callback, object state) { }
        public void OnCompleted(Func<object, Task> callback, object state) { }
    }

    private sealed class MinimalUntypedOnlyRegistry : IResiliencePipelineRegistry
    {
        public IResiliencePipeline GetPipeline(string policyName) => throw new ResiliencePolicyNotFoundException(policyName);
        public bool TryGetPipeline(string policyName, [NotNullWhen(true)] out IResiliencePipeline? pipeline)
        {
            pipeline = null;
            return false;
        }
    }

    private sealed record PlainQuery : IRequest<string>;

    private readonly struct AsyncYieldNext : INext<string>
    {
        private readonly string _value;
        public AsyncYieldNext(string value) => _value = value;
        public async ValueTask<string> InvokeAsync()
        {
            await Task.Yield();
            return _value;
        }
    }

    private readonly struct InfiniteWaitNext : INext<string>
    {
        public async ValueTask<string> InvokeAsync()
        {
            await Task.Delay(Timeout.InfiniteTimeSpan, ResilienceExecutionContextScope.CurrentToken);
            return "never";
        }
    }

    private sealed class SyntheticDbException : DbException
    {
        private readonly bool _isTransient;
        private readonly string? _sqlState;
        private readonly int _errorCode;

        public SyntheticDbException(bool isTransient, string? sqlState, int errorCode)
            : base("synthetic-db")
        {
            _isTransient = isTransient;
            _sqlState = sqlState;
            _errorCode = errorCode;
        }

        public override bool IsTransient => _isTransient;
        public override string? SqlState => _sqlState;
        public override int ErrorCode => _errorCode;
    }

    private sealed class ThrowingUntypedPipeline : IResiliencePipeline
    {
        private readonly bool _throwSync;
        private readonly bool _throwAsync;

        public ThrowingUntypedPipeline(bool throwSync, bool throwAsync)
        {
            _throwSync = throwSync;
            _throwAsync = throwAsync;
        }

        public ValueTask<TResult> ExecuteAsync<TResult>(Func<ResilienceContext, ValueTask<TResult>> operation, ResilienceContext context, CancellationToken cancellationToken = default) => operation(context);
        public ValueTask ExecuteAsync(Func<ResilienceContext, ValueTask> operation, ResilienceContext context, CancellationToken cancellationToken = default) => operation(context);
        public ValueTask<TResult> ExecuteAsync<TResult>(Func<CancellationToken, ValueTask<TResult>> operation, CancellationToken cancellationToken = default) => operation(cancellationToken);
        public ValueTask ExecuteAsync(Func<CancellationToken, ValueTask> operation, CancellationToken cancellationToken = default) => operation(cancellationToken);

        public void Dispose()
        {
            if (_throwSync)
            {
                throw new InvalidOperationException("untyped-sync-boom");
            }
        }

        public ValueTask DisposeAsync()
        {
            if (_throwAsync)
            {
                throw new InvalidOperationException("untyped-async-boom");
            }

            return ValueTask.CompletedTask;
        }
    }

    private sealed class ThrowingTypedSyncOnlyPipeline<T> : IResiliencePipeline<T>, IDisposable
    {
        private readonly bool _throwOnSync;
        public ThrowingTypedSyncOnlyPipeline(bool throwOnSync) => _throwOnSync = throwOnSync;
        public ValueTask<T> ExecuteAsync(Func<ResilienceContext, ValueTask<T>> operation, ResilienceContext context, CancellationToken cancellationToken = default) => operation(context);
        public ValueTask<T> ExecuteAsync(Func<CancellationToken, ValueTask<T>> operation, CancellationToken cancellationToken = default) => operation(cancellationToken);

        public void Dispose()
        {
            if (_throwOnSync)
            {
                throw new InvalidOperationException("typed-sync-boom");
            }
        }
    }

    private sealed class ThrowingTypedAsyncPipeline<T> : IResiliencePipeline<T>, IAsyncDisposable
    {
        public ValueTask<T> ExecuteAsync(Func<ResilienceContext, ValueTask<T>> operation, ResilienceContext context, CancellationToken cancellationToken = default) => operation(context);
        public ValueTask<T> ExecuteAsync(Func<CancellationToken, ValueTask<T>> operation, CancellationToken cancellationToken = default) => operation(cancellationToken);
        public ValueTask DisposeAsync() => ValueTask.FromException(new InvalidOperationException("typed-async-boom"));
    }

    private sealed class UnknownCustomStrategyOptions : ResilienceStrategyOptions;

    private sealed class CustomUnknownException : Exception
    {
        public CustomUnknownException(string message) : base(message) { }
    }

    private sealed class StubHttpHandler : HttpMessageHandler
    {
        private readonly Func<HttpRequestMessage, int, Task<HttpResponseMessage>> _handler;
        private int _attempt;
        public StubHttpHandler(Func<HttpRequestMessage, int, Task<HttpResponseMessage>> handler) => _handler = handler;
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
            => _handler(request, Interlocked.Increment(ref _attempt));
    }

    private sealed class UnmeasuredStreamContent : HttpContent
    {
        private readonly byte[] _bytes;
        public UnmeasuredStreamContent(byte[] bytes) => _bytes = bytes;
        protected override Task SerializeToStreamAsync(Stream stream, TransportContext? context)
            => stream.WriteAsync(_bytes, 0, _bytes.Length);
        protected override bool TryComputeLength(out long length)
        {
            length = -1;
            return false;
        }
    }

    private sealed class ThrowingArgOutOfRangeContent : HttpContent
    {
        protected override Task SerializeToStreamAsync(Stream stream, TransportContext? context)
            => throw new ArgumentOutOfRangeException(nameof(stream), "buffer overflow");
        protected override bool TryComputeLength(out long length)
        {
            length = -1;
            return false;
        }
    }

    private sealed class TrackedHttpResponseMessage : HttpResponseMessage
    {
        public bool Disposed { get; private set; }
        public TrackedHttpResponseMessage(HttpStatusCode code) : base(code) { }
        protected override void Dispose(bool disposing)
        {
            Disposed = true;
            base.Dispose(disposing);
        }
    }
}
