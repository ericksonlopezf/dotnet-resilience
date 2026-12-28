// Copyright © Erickson Lopez. MIT License.
using System;
using System.Collections.Generic;
using System.Diagnostics.CodeAnalysis;
using System.Threading;
using System.Threading.Tasks;
using AwesomeAssertions;
using EricksonLopez.Resilience;
using EricksonLopez.Resilience.Exceptions;
using EricksonLopez.Resilience.Options;
using Xunit;

namespace EricksonLopez.Resilience.Abstractions.Tests;

public sealed class AbstractionsCoverageClosureTests
{
    private sealed class MinimalDimUntypedPipeline : IResiliencePipeline
    {
        public ValueTask<TResult> ExecuteAsync<TResult>(Func<ResilienceContext, ValueTask<TResult>> operation, ResilienceContext context, CancellationToken cancellationToken = default)
            => operation(context);

        public ValueTask<TResult> ExecuteAsync<TResult>(Func<CancellationToken, ValueTask<TResult>> operation, CancellationToken cancellationToken = default)
            => operation(cancellationToken);

        public ValueTask ExecuteAsync(Func<ResilienceContext, ValueTask> operation, ResilienceContext context, CancellationToken cancellationToken = default)
            => operation(context);

        public ValueTask ExecuteAsync(Func<CancellationToken, ValueTask> operation, CancellationToken cancellationToken = default)
            => operation(cancellationToken);
    }

    private sealed class MinimalDimTypedPipeline<TResult> : IResiliencePipeline<TResult>
    {
        public ValueTask<TResult> ExecuteAsync(Func<ResilienceContext, ValueTask<TResult>> operation, ResilienceContext context, CancellationToken cancellationToken = default)
            => operation(context);

        public ValueTask<TResult> ExecuteAsync(Func<CancellationToken, ValueTask<TResult>> operation, CancellationToken cancellationToken = default)
            => operation(cancellationToken);
    }

    private sealed class MinimalDimRegistry : IResiliencePipelineRegistry
    {
        private readonly Dictionary<string, IResiliencePipeline> _untyped = new(StringComparer.OrdinalIgnoreCase);

        public IResiliencePipeline GetPipeline(string policyName) =>
            _untyped.TryGetValue(policyName, out var p) ? p : throw new ResiliencePolicyNotFoundException(policyName);

        public bool TryGetPipeline(string policyName, [NotNullWhen(true)] out IResiliencePipeline? pipeline) =>
            _untyped.TryGetValue(policyName, out pipeline);
    }

    [Fact]
    public async Task DefaultInterfaceMethods_UntypedAndTypedPipelinesAndRegistry_ExecuteAllBranches()
    {
        IResiliencePipeline untyped = new MinimalDimUntypedPipeline();
        (await untyped.ExecuteAsync(_ => ValueTask.FromResult(10))).Should().Be(10);
        (await untyped.ExecuteAsync(_ => ValueTask.FromResult(20), ResilienceContext.Create("p"))).Should().Be(20);
        await untyped.ExecuteAsync(_ => ValueTask.CompletedTask);
        await untyped.ExecuteAsync(_ => ValueTask.CompletedTask, ResilienceContext.Create("p"));
        untyped.Dispose();
        await untyped.DisposeAsync();

        IResiliencePipeline<string> typed = new MinimalDimTypedPipeline<string>();
        (await typed.ExecuteAsync(_ => ValueTask.FromResult("ok"))).Should().Be("ok");
        (await typed.ExecuteAsync(_ => ValueTask.FromResult("ok2"), ResilienceContext.Create("p"))).Should().Be("ok2");
        typed.Dispose();
        await typed.DisposeAsync();

        IResiliencePipelineRegistry registry = new MinimalDimRegistry();
        registry.TryGetPipeline("missing", out _).Should().BeFalse();
        registry.TryGetPipeline<string>("missing", out var missingTyped).Should().BeFalse();
        missingTyped.Should().BeNull();

        Action getMissingTyped = () => registry.GetPipeline<string>("missing");
        getMissingTyped.Should().Throw<ResiliencePolicyNotFoundException>()
            .Which.PolicyName.Should().Be("missing");

        Action getWhitespaceTyped = () => registry.GetPipeline<string>("   ");
        getWhitespaceTyped.Should().Throw<ArgumentException>();

        Action tryGetWhitespaceTyped = () => registry.TryGetPipeline<string>("   ", out _);
        tryGetWhitespaceTyped.Should().Throw<ArgumentException>();

        Action getNullTyped = () => registry.GetPipeline<string>(null!);
        getNullTyped.Should().Throw<ArgumentNullException>();

        Action tryGetNullTyped = () => registry.TryGetPipeline<string>(null!, out _);
        tryGetNullTyped.Should().Throw<ArgumentNullException>();
    }

    [Fact]
    public void ResilienceContext_IdentityWithMethods_AndTryGetPropertyBranches_ReturnExpected()
    {
        using var cts = new CancellationTokenSource();
        var ctx = new ResilienceContext("pol", "op1", "corr1", "ten1", 2, cts.Token);

        // Same-value fast paths return identical reference without allocating
        ctx.WithOperationName("op1").Should().BeSameAs(ctx);
        ctx.WithCorrelationId("corr1").Should().BeSameAs(ctx);
        ctx.WithTenantId("ten1").Should().BeSameAs(ctx);
        ctx.WithAttemptNumber(2).Should().BeSameAs(ctx);
        ctx.WithCancellationToken(cts.Token).Should().BeSameAs(ctx);

        // Distinct values allocate updated clones
        ctx.WithOperationName("op2").OperationName.Should().Be("op2");
        ctx.WithCorrelationId("corr2").CorrelationId.Should().Be("corr2");
        ctx.WithTenantId("ten2").TenantId.Should().Be("ten2");

        // TryGetProperty when _properties is null
        ctx.TryGetProperty<int>("missing", out var missingVal).Should().BeFalse();
        missingVal.Should().Be(0);

        // CopyPropertiesTo when _properties is null
        var dest = ResilienceContext.Create("dest");
        ctx.CopyPropertiesTo(dest);
        dest.Properties.Should().BeEmpty();

        // SetProperty + TryGetProperty hit, miss, and type mismatch
        ctx.SetProperty("count", 42);
        ctx.TryGetProperty<int>("count", out var hitVal).Should().BeTrue();
        hitVal.Should().Be(42);
        ctx.TryGetProperty<string>("count", out var wrongType).Should().BeFalse();
        wrongType.Should().BeNull();
        ctx.TryGetProperty<int>("other", out _).Should().BeFalse();
    }

    [Fact]
    public void ResilienceExecutionContextScope_SameTokenAndEquality_HandlesBranchesCorrectly()
    {
        using var cts1 = new CancellationTokenSource();
        using var cts2 = new CancellationTokenSource();

        // Setting None when already None returns uninitialized default TokenScope
        var noopNone = ResilienceExecutionContextScope.SetCurrentToken(CancellationToken.None);
        noopNone.Should().Be(default(ResilienceExecutionContextScope.TokenScope));
        noopNone.Dispose();

        using (var s1 = ResilienceExecutionContextScope.SetCurrentToken(cts1.Token))
        {
            // Setting identical token returns uninitialized default TokenScope
            var sSame = ResilienceExecutionContextScope.SetCurrentToken(cts1.Token);
            sSame.Should().Be(default(ResilienceExecutionContextScope.TokenScope));
            sSame.Dispose();
            ResilienceExecutionContextScope.CurrentToken.Should().Be(cts1.Token);

            var s2 = ResilienceExecutionContextScope.SetCurrentToken(cts2.Token);
            s1.Equals(s2).Should().BeFalse();
            s1.Equals((object?)"not-a-scope").Should().BeFalse();
            s1.Equals((object?)null).Should().BeFalse();
            s2.Dispose();
        }
    }

    [Fact]
    public void ExceptionsAndStrategyContexts_AllConstructorsAndBranches_BehaveDeterministically()
    {
        var inner = new InvalidOperationException("inner");

        var baseEx1 = new ResilienceException("base msg");
        baseEx1.Message.Should().Be("base msg");
        var baseEx2 = new ResilienceException("base msg 2", inner);
        baseEx2.InnerException.Should().BeSameAs(inner);

        var cfgEx1 = new ResilienceConfigurationException("cfg msg");
        cfgEx1.Message.Should().Be("cfg msg");
        var cfgEx2 = new ResilienceConfigurationException("cfg msg 2", inner);
        cfgEx2.InnerException.Should().BeSameAs(inner);

        var cbNoRetry = new CircuitBrokenException("pol-cb");
        cbNoRetry.RetryAfter.Should().BeNull();
        var cbWithRetry = new CircuitBrokenException("pol-cb", TimeSpan.FromSeconds(5), inner);
        cbWithRetry.RetryAfter.Should().Be(TimeSpan.FromSeconds(5));

        var rlNoRetry = new RateLimitRejectedException("pol-rl");
        rlNoRetry.RetryAfter.Should().BeNull();
        var rlWithRetry = new RateLimitRejectedException("pol-rl", TimeSpan.FromSeconds(3), inner);
        rlWithRetry.RetryAfter.Should().Be(TimeSpan.FromSeconds(3));

        var toSubSec = new ResilienceTimeoutException(TimeSpan.FromMilliseconds(250), null);
        toSubSec.Message.Should().Contain("250ms").And.Contain("Unknown");
        var toMultiSec = new ResilienceTimeoutException(TimeSpan.FromSeconds(2.5), null, inner);
        toMultiSec.Message.Should().Contain("2500ms").And.Contain("Unknown");
        toMultiSec.Timeout.Should().Be(TimeSpan.FromSeconds(2.5));

        var rCtx = ResilienceContext.Create("pol");
        var rlContext = new RateLimiterContext(rCtx, TimeSpan.FromSeconds(1));
        rlContext.ResilienceContext.Should().BeSameAs(rCtx);
        rlContext.RetryAfter.Should().Be(TimeSpan.FromSeconds(1));

        Action nullRlCtx = () => _ = new RateLimiterContext(null!);
        nullRlCtx.Should().Throw<ArgumentNullException>();
        Action nullFbCtx = () => _ = new FallbackContext(null!, inner, null);
        nullFbCtx.Should().Throw<ArgumentNullException>();
        Action nullHedgeCtx = () => _ = new HedgingContext(null!, 1);
        nullHedgeCtx.Should().Throw<ArgumentNullException>();
        Action nullRetryCtx = () => _ = new RetryAttemptContext(null!, 1, TimeSpan.Zero, inner, null);
        nullRetryCtx.Should().Throw<ArgumentNullException>();
        Action nullTimeoutCtx = () => _ = new TimeoutContext(null!, TimeSpan.FromSeconds(1));
        nullTimeoutCtx.Should().Throw<ArgumentNullException>();
    }
}
