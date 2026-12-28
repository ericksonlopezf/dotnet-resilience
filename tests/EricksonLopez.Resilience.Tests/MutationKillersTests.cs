// Copyright © Erickson Lopez. MIT License.
using System;
using System.Data.Common;
using System.Diagnostics.CodeAnalysis;
using System.Net.Http;
using System.Net.Sockets;
using System.Runtime.CompilerServices;
using System.Threading;
using System.Threading.Tasks;
using AwesomeAssertions;
using EricksonLopez.Resilience.Builder;
using EricksonLopez.Resilience.Classification;
using EricksonLopez.Resilience.Exceptions;
using EricksonLopez.Resilience.Extensions;
using EricksonLopez.Resilience.Options;
using EricksonLopez.Resilience.Pipelines;
using EricksonLopez.Resilience.Registry;
using EricksonLopez.Result;
using Xunit;

namespace EricksonLopez.Resilience.Tests;

[Collection("CoreStaticStateTests")]
public sealed class MutationKillersTests
{
    [Fact]
    public async Task Builder_SetTypedPipelineCompiler_ValidatorEnums_ExtensionsBulkhead_AndPassthroughGuards_KillAllMutants()
    {
        // SetTypedPipelineCompiler null guard + invocation for fresh uncached private type
        ((Action)(() => ResiliencePipelineBuilder.SetTypedPipelineCompiler(null!))).Should().Throw<ArgumentNullException>();
        var stubCompiler = new StubTypedCompiler();
        ResiliencePipelineBuilder.SetTypedPipelineCompiler(stubCompiler);
        var compiled = new ResiliencePipelineBuilder<UniqueCompilerProbeType>("probe").Build();
        stubCompiler.Calls.Should().Be(1);
        (await compiled.ExecuteAsync(_ => ValueTask.FromResult(new UniqueCompilerProbeType(7)))).Value.Should().Be(7);

        // Validator enum guards with non-empty messages
        var badBackoffEx = ((Action)(() => ResilienceStrategyValidator.ValidateRetryOptions(
            new RetryStrategyOptions { BackoffType = (BackoffType)250 }))).Should().Throw<ResilienceConfigurationException>();
        badBackoffEx.Which.Message.Should().Contain("BackoffType");

        var badLimiterEx = ((Action)(() => ResilienceStrategyValidator.ValidateRateLimiterOptions(
            new RateLimiterStrategyOptions { LimiterType = (RateLimiterType)250 }))).Should().Throw<ResilienceConfigurationException>();
        badLimiterEx.Which.Message.Should().Contain("LimiterType");

        // AddStandardResilience untyped & typed CircuitBreaker ShouldHandleResult predicates
        var untypedStd = new ResiliencePipelineBuilder("std-u");
        untypedStd.AddStandardResilience();
        var untypedCb = (CircuitBreakerStrategyOptions)untypedStd.Strategies[2];
        untypedCb.ShouldHandleResult.Should().NotBeNull();
        untypedCb.ShouldHandleResult!(Result.Result.Failure(Error.Unavailable("u", "down"))).Should().BeTrue();
        untypedCb.ShouldHandleResult!(Result.Result.Failure(Error.Validation("v", "bad"))).Should().BeFalse();

        var typedStd = new ResiliencePipelineBuilder<Result<int>>("std-t").AddStandardResilience();
        var typedCb = (CircuitBreakerStrategyOptions)typedStd.Strategies[2];
        typedCb.ShouldHandleResult.Should().NotBeNull();
        typedCb.ShouldHandleResult!(Result<int>.Failure(Error.Unavailable("u", "down"))).Should().BeTrue();
        typedCb.ShouldHandleResult!(Result<int>.Failure(Error.Validation("v", "bad"))).Should().BeFalse();

        // AddBulkhead & AddConcurrencyLimiter (untyped and typed) guards and exact options
        IResiliencePipelineBuilder? nullUntypedBuilder = null;
        ResiliencePipelineBuilder<int>? nullTypedBuilder = null;
        ((Action)(() => nullUntypedBuilder!.AddBulkhead(5, 2))).Should().Throw<ArgumentNullException>();
        ((Action)(() => nullUntypedBuilder!.AddConcurrencyLimiter(5, 2))).Should().Throw<ArgumentNullException>();
        ((Action)(() => nullTypedBuilder!.AddBulkhead(5, 2))).Should().Throw<ArgumentNullException>();
        ((Action)(() => nullTypedBuilder!.AddConcurrencyLimiter(5, 2))).Should().Throw<ArgumentNullException>();

        var bUntyped = new ResiliencePipelineBuilder("bh-u");
        bUntyped.AddConcurrencyLimiter(7, 3);
        var rlUntyped = (RateLimiterStrategyOptions)bUntyped.Strategies[0];
        rlUntyped.LimiterType.Should().Be(RateLimiterType.Concurrency);
        rlUntyped.PermitLimit.Should().Be(7);
        rlUntyped.QueueLimit.Should().Be(3);

        var bTyped = new ResiliencePipelineBuilder<int>("bh-t").AddConcurrencyLimiter(9, 4);
        var rlTyped = (RateLimiterStrategyOptions)bTyped.Strategies[0];
        rlTyped.LimiterType.Should().Be(RateLimiterType.Concurrency);
        rlTyped.PermitLimit.Should().Be(9);
        rlTyped.QueueLimit.Should().Be(4);

        // PassthroughResiliencePipeline & PassthroughResiliencePipeline<T> constructor & method null guards
        ((Action)(() => _ = new PassthroughResiliencePipeline(null!))).Should().Throw<ArgumentException>();
        ((Action)(() => _ = new PassthroughResiliencePipeline("   "))).Should().Throw<ArgumentException>();
        ((Action)(() => _ = new PassthroughResiliencePipeline<string>(null!))).Should().Throw<ArgumentException>();
        ((Action)(() => _ = new PassthroughResiliencePipeline<string>("   "))).Should().Throw<ArgumentException>();

        var pt = PassthroughResiliencePipeline.For<string>();
        await ((Func<Task>)(async () => await PassthroughResiliencePipeline.Instance.ExecuteAsync<int>((Func<ResilienceContext, ValueTask<int>>)null!, ResilienceContext.Create("p")))).Should().ThrowAsync<ArgumentNullException>();
        await ((Func<Task>)(async () => await PassthroughResiliencePipeline.Instance.ExecuteAsync(_ => ValueTask.FromResult(1), (ResilienceContext)null!))).Should().ThrowAsync<ArgumentNullException>();
        await ((Func<Task>)(async () => await pt.ExecuteAsync((Func<ResilienceContext, ValueTask<string>>)null!, ResilienceContext.Create("p")))).Should().ThrowAsync<ArgumentNullException>();
        await ((Func<Task>)(async () => await pt.ExecuteAsync(_ => ValueTask.FromResult("ok"), null!))).Should().ThrowAsync<ArgumentNullException>();

        string? observedPolicyName = null;
        await pt.ExecuteAsync(_ =>
        {
            observedPolicyName = "executed";
            return ValueTask.FromResult("ok");
        });
        observedPolicyName.Should().Be("executed");
    }

    [Fact]
    public void DbException_And_ResultRetryClassifier_ExactDepthBoundaries_Aggregates_SqlStates_AndGuards()
    {
        var db = DbExceptionTransientClassifier.Instance;
        db.IsTransient(null!).Should().BeFalse();

        // Exact depth == 16 vs depth == 17 boundary!
        // depth starts at 0 at top-level; 16 outer wrappers puts leaf DbException at depth == 16 (MUST return true!),
        // whereas 17 outer wrappers puts leaf DbException at depth == 17 (MUST return false!).
        Exception leafAt16 = new ProbeDbException(isTransient: true, sqlState: null, errorCode: 0);
        for (var i = 0; i < 16; i++) leafAt16 = new InvalidOperationException($"d-{i}", leafAt16);
        db.IsTransient(leafAt16).Should().BeTrue();

        var leafAt17 = new InvalidOperationException("d-17", leafAt16);
        db.IsTransient(leafAt17).Should().BeFalse();

        // Same depth 16 vs 17 boundary via AggregateException recursion (kills depth > 16 vs >= 16 and depth + 1 vs depth - 1!)
        Exception aggAt16 = new ProbeDbException(isTransient: true, sqlState: null, errorCode: 0);
        for (var i = 0; i < 16; i++) aggAt16 = new AggregateException(aggAt16);
        db.IsTransient(aggAt16).Should().BeTrue();
        db.IsTransient(new AggregateException(aggAt16)).Should().BeFalse();

        // Top-level AggregateException false & true, plus inner AggregateException false & true (with depth check)
        db.IsTransient(new AggregateException(new ArgumentException("perm"))).Should().BeFalse();
        db.IsTransient(new AggregateException(new ArgumentException("perm"), new ProbeDbException(false, "53300", 0))).Should().BeTrue();
        db.IsTransient(new InvalidOperationException("outer", new AggregateException(new ProbeDbException(false, "53400", 0)))).Should().BeTrue();
        db.IsTransient(new InvalidOperationException("outer", new AggregateException(new ProbeDbException(false, "57P03", 0)))).Should().BeTrue();
        db.IsTransient(new InvalidOperationException("outer-false", new AggregateException(new ArgumentException("perm")))).Should().BeFalse();

        // Inner AggregateException at depth 16 must NOT recurse past depth 16 (kills depth - 1 on line 49)
        Exception innerAggTooDeep = new AggregateException(new ProbeDbException(true, null, 0));
        for (var i = 0; i < 16; i++) innerAggTooDeep = new InvalidOperationException($"w-{i}", innerAggTooDeep);
        db.IsTransient(innerAggTooDeep).Should().BeFalse();

        // Inner AggregateException with 2 non-transient items followed by transient Outer/Inner DbException -> tests L54 continuation!
        db.IsTransient(new InvalidOperationException("outer-non-agg", new AggregateException(new ArgumentException("a"), new InvalidOperationException("b")))).Should().BeFalse();

        // ResultRetryClassifier guards, duplicate index-0 check (DbExceptionTransientClassifier.Instance IS at index 0!), delegate overload, empty AggregateException
        ((Action)(() => ResultRetryClassifier.RegisterDatabaseClassifier((IDatabaseTransientClassifier)null!))).Should().Throw<ArgumentNullException>();
        ((Action)(() => ResultRetryClassifier.RegisterDatabaseClassifier((Func<Exception, bool>)null!))).Should().Throw<ArgumentNullException>();
        ResultRetryClassifier.ClearDatabaseClassifiers();
        try
        {
            // DbExceptionTransientClassifier.Instance is at index 0 right after ClearDatabaseClassifiers():
            // re-registering it MUST be deduplicated (if >= 0 is mutated to > 0, it gets appended twice; verify via reflection or delegate!).
            ResultRetryClassifier.RegisterDatabaseClassifier(DbExceptionTransientClassifier.Instance);
            var classifiersField = typeof(ResultRetryClassifier).GetField("_databaseClassifiers", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Static)!;
            ((IDatabaseTransientClassifier[])classifiersField.GetValue(null)!).Should().HaveCount(1);

            var delegateCalled = 0;
            ResultRetryClassifier.RegisterDatabaseClassifier(ex =>
            {
                delegateCalled++;
                return ex is CustomCoreException { Message: "db-transient-yes" };
            });
            ResultRetryClassifier.Instance.ClassifyException(new CustomCoreException("db-transient-yes")).Should().Be(RetryabilityDecision.Retry);
            delegateCalled.Should().Be(1);
            var c1 = new CountingDbClassifier();
            var c2 = new CountingDbClassifier();
            ResultRetryClassifier.RegisterDatabaseClassifier(c1);
            // Registering c1 again when it is at index 0 MUST be deduplicated (kills Array.IndexOf(...) > 0 mutant!)
            ResultRetryClassifier.RegisterDatabaseClassifier(c1);
            ResultRetryClassifier.RegisterDatabaseClassifier(c2);

            ResultRetryClassifier.Instance.ClassifyException(new CustomCoreException("probe")).Should().Be(RetryabilityDecision.Undetermined);
            c1.Calls.Should().Be(1);
            c2.Calls.Should().Be(1);

            ResultRetryClassifier.ClearDatabaseClassifiers();
            ResultRetryClassifier.Instance.ClassifyException(new CustomCoreException("probe2"));
            c1.Calls.Should().Be(1);
        }
        finally
        {
            ResultRetryClassifier.ClearDatabaseClassifiers();
        }

        // Empty AggregateException with 0 InnerExceptions MUST fall through to Undetermined (not Retry!)
        ResultRetryClassifier.Instance.ClassifyException(new AggregateException(Array.Empty<Exception>())).Should().Be(RetryabilityDecision.Undetermined);

        // Exact depth 16 vs 17 on wrapped inner AggregateException (L183) AND HttpRequestException inner chain (L220) -> kills depth + 1 vs depth - 1!
        Exception wrappedPoisonAt16 = new AggregateException(new ProbeDbException(true, null, 0), new ArgumentException("poison"));
        for (var i = 0; i < 15; i++) wrappedPoisonAt16 = new InvalidOperationException($"wp-{i}", wrappedPoisonAt16);
        ResultRetryClassifier.Instance.ClassifyException(wrappedPoisonAt16).Should().Be(RetryabilityDecision.DoNotRetry);

        Exception httpChainAt16 = new ArgumentException("perm-http-leaf");
        for (var i = 0; i < 16; i++) httpChainAt16 = new HttpRequestException($"hc-{i}", httpChainAt16);
        ResultRetryClassifier.Instance.ClassifyException(httpChainAt16).Should().Be(RetryabilityDecision.DoNotRetry);
        ResultRetryClassifier.Instance.ClassifyException(new HttpRequestException("hc-17", httpChainAt16)).Should().Be(RetryabilityDecision.Retry);

        ResultRetryClassifier.Instance.ClassifyException(null!).Should().Be(RetryabilityDecision.DoNotRetry);
        ResultRetryClassifier.Instance.ClassifyError(null).Should().Be(RetryabilityDecision.DoNotRetry);
        ResultRetryClassifier.Instance.ClassifyResult<string?>(null).Should().Be(RetryabilityDecision.Undetermined);
        ResultRetryClassifier.Instance.ClassifyException(new AggregateException()).Should().Be(RetryabilityDecision.Undetermined);
        ResultRetryClassifier.Instance.ClassifyException(new HttpRequestException("bad", new ArgumentException("perm"))).Should().Be(RetryabilityDecision.DoNotRetry);
        ResultRetryClassifier.Instance.ClassifyException(new HttpRequestException("transient", new SocketException((int)SocketError.ConnectionReset))).Should().Be(RetryabilityDecision.Retry);

        // Exact depth 16 vs 17 recursion cap in ResultRetryClassifier.ClassifyExceptionCore & wrapped mixed AggregateException poison-pill dominance!
        Exception rrcAt16 = new TimeoutException("t-leaf");
        for (var i = 0; i < 16; i++) rrcAt16 = new AggregateException(rrcAt16);
        ResultRetryClassifier.Instance.ClassifyException(rrcAt16).Should().Be(RetryabilityDecision.Retry);
        ResultRetryClassifier.Instance.ClassifyException(new AggregateException(rrcAt16)).Should().Be(RetryabilityDecision.Undetermined);

        var wrappedMixedDbAgg = new InvalidOperationException("wrapper",
            new AggregateException(new ProbeDbException(true, null, 0), new ArgumentException("poison")));
        ResultRetryClassifier.Instance.ClassifyException(wrappedMixedDbAgg).Should().Be(RetryabilityDecision.DoNotRetry);
    }

    [Fact]
    public async Task ResiliencePipelineRegistry_Guards_SameInstanceOverwrite_CaseInsensitiveTypedKey_AndFullDisposalAggregation()
    {
        var reg = new ResiliencePipelineRegistry();

        // Null/whitespace guards
        ((Action)(() => reg.Register(null!, PassthroughResiliencePipeline.Instance))).Should().Throw<ArgumentException>();
        ((Action)(() => reg.Register("  ", PassthroughResiliencePipeline.Instance))).Should().Throw<ArgumentException>();
        ((Action)(() => reg.Register("p", (IResiliencePipeline)null!))).Should().Throw<ArgumentNullException>();

        ((Action)(() => reg.Register<int>(null!, PassthroughResiliencePipeline.For<int>()))).Should().Throw<ArgumentException>();
        ((Action)(() => reg.Register<int>("  ", PassthroughResiliencePipeline.For<int>()))).Should().Throw<ArgumentException>();
        ((Action)(() => reg.Register<int>("p", null!))).Should().Throw<ArgumentNullException>();

        ((Action)(() => reg.GetPipeline(null!))).Should().Throw<ArgumentException>();
        ((Action)(() => reg.GetPipeline("  "))).Should().Throw<ArgumentException>();
        ((Action)(() => reg.GetPipeline<int>(null!))).Should().Throw<ArgumentException>();
        ((Action)(() => reg.GetPipeline<int>("  "))).Should().Throw<ArgumentException>();

        ((Action)(() => reg.TryGetPipeline(null!, out _))).Should().Throw<ArgumentException>();
        ((Action)(() => reg.TryGetPipeline("  ", out _))).Should().Throw<ArgumentException>();
        ((Action)(() => reg.TryGetPipeline<int>(null!, out _))).Should().Throw<ArgumentException>();
        ((Action)(() => reg.TryGetPipeline<int>("  ", out _))).Should().Throw<ArgumentException>();

        // Direct TypedPolicyKeyComparer equality verification (kills && -> || even without hash collision!)
        var cmp = ResiliencePipelineRegistry.TypedPolicyKeyComparer.Instance;
        cmp.Equals(("PolicyA", typeof(int)), ("PolicyA", typeof(int))).Should().BeTrue();
        cmp.Equals(("PolicyA", typeof(int)), (" policya ".Trim(), typeof(int))).Should().BeTrue();
        cmp.Equals(("PolicyA", typeof(int)), ("PolicyB", typeof(int))).Should().BeFalse();
        cmp.Equals(("PolicyA", typeof(int)), ("PolicyA", typeof(string))).Should().BeFalse();

        // Composite key equality: different name with SAME ResultType AND same name (case-insensitive) with DIFFERENT ResultType must NOT collide!
        var pIntA = new TrackedUntypedOrTypedPipeline<int>();
        var pIntB = new TrackedUntypedOrTypedPipeline<int>();
        var pStrA = new TrackedUntypedOrTypedPipeline<string>();
        reg.Register("PolicyA", pIntA);
        reg.Register("PolicyB", pIntB);
        reg.Register("policya", pStrA);
        reg.GetPipeline<int>("POLICYB").Should().BeSameAs(pIntB);
        reg.GetPipeline<int>("policya").Should().BeSameAs(pIntA);
        reg.GetPipeline<string>("PolicyA").Should().BeSameAs(pStrA);

        // Registering the EXACT SAME instance under the same key must NOT dispose it; replacing with a NEW instance MUST dispose the old one!
        var u1 = new TrackedUntypedPipeline();
        var u2 = new TrackedUntypedPipeline();
        reg.Register("u-key", u1);
        reg.Register("u-key", u1);
        u1.SyncDisposed.Should().Be(0);
        reg.Register("u-key", u2);
        u1.SyncDisposed.Should().Be(1);
        u2.SyncDisposed.Should().Be(0);

        reg.Register("PolicyA", pIntA);
        pIntA.SyncDisposed.Should().Be(0);
        var pIntA2 = new TrackedUntypedOrTypedPipeline<int>();
        reg.Register("PolicyA", pIntA2);
        pIntA.SyncDisposed.Should().Be(1);

        // Normal Dispose() clears dictionaries, disposes remaining items once, is idempotent on 2nd call, and blocks post-dispose Register/Get!
        reg.Dispose();
        u2.SyncDisposed.Should().Be(1);
        pIntA2.SyncDisposed.Should().Be(1);
        pIntB.SyncDisposed.Should().Be(1);
        reg.Dispose();
        u2.SyncDisposed.Should().Be(1);

        var postDispUntyped = new TrackedUntypedPipeline();
        var postDispTyped = new TrackedUntypedOrTypedPipeline<int>();
        ((Action)(() => reg.Register("after", postDispUntyped))).Should().Throw<ObjectDisposedException>();
        postDispUntyped.SyncDisposed.Should().Be(1);
        ((Action)(() => reg.Register("after", postDispTyped))).Should().Throw<ObjectDisposedException>();
        postDispTyped.SyncDisposed.Should().Be(1);
        ((Action)(() => reg.GetPipeline("u-key"))).Should().Throw<ObjectDisposedException>();
        ((Action)(() => reg.GetPipeline<int>("PolicyA"))).Should().Throw<ObjectDisposedException>();
        reg.TryGetPipeline("u-key", out var afterUntyped).Should().BeFalse();
        afterUntyped.Should().BeNull();
        reg.TryGetPipeline<int>("PolicyA", out var afterTyped).Should().BeFalse();
        afterTyped.Should().BeNull();

        // Verify internal dictionaries were actually cleared (_pipelines.Clear() and _typedPipelines.Clear()) on both Dispose() and DisposeAsync()!
        var pipelinesField = typeof(ResiliencePipelineRegistry).GetField("_pipelines", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance)!;
        var typedField = typeof(ResiliencePipelineRegistry).GetField("_typedPipelines", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance)!;
        ((System.Collections.ICollection)pipelinesField.GetValue(reg)!).Count.Should().Be(0);
        ((System.Collections.ICollection)typedField.GetValue(reg)!).Count.Should().Be(0);

        // Normal DisposeAsync() clears dictionaries, disposes async & sync items once, and is idempotent on 2nd call
        var regAsyncOk = new ResiliencePipelineRegistry();
        var ua = new TrackedUntypedPipeline();
        var taAsync = new TrackedAsyncTypedPipeline<int>();
        var taSync = new TrackedUntypedOrTypedPipeline<string>();
        regAsyncOk.Register("ua", ua);
        regAsyncOk.Register("ta-async", taAsync);
        regAsyncOk.Register("ta-sync", taSync);
        await regAsyncOk.DisposeAsync();
        ua.AsyncDisposed.Should().Be(1);
        taAsync.AsyncDisposed.Should().Be(1);
        taSync.SyncDisposed.Should().Be(1);
        ((System.Collections.ICollection)pipelinesField.GetValue(regAsyncOk)!).Count.Should().Be(0);
        ((System.Collections.ICollection)typedField.GetValue(regAsyncOk)!).Count.Should().Be(0);
        await regAsyncOk.DisposeAsync();
        ua.AsyncDisposed.Should().Be(1);
        ((Action)(() => regAsyncOk.GetPipeline("ua"))).Should().Throw<ObjectDisposedException>();

        // Single exception on DisposeAsync() -> rethrown directly without AggregateException wrapping (kills L317 ThrowAggregatedIfNeeded!)
        var regSingleAsync = new ResiliencePipelineRegistry();
        regSingleAsync.Register("ua-boom", new TrackedUntypedPipeline { ThrowOnDispose = true });
        await ((Func<Task>)(async () => await regSingleAsync.DisposeAsync())).Should().ThrowAsync<InvalidOperationException>().WithMessage("untyped-async-err");

        // Single & multiple exception aggregation on Dispose() (verifying 2 untyped + 2 typed throws -> Count == 4 kills ??= -> = mutation!)
        var regSingle = new ResiliencePipelineRegistry();
        regSingle.Register("u-boom", new TrackedUntypedPipeline { ThrowOnDispose = true });
        ((Action)(() => regSingle.Dispose())).Should().Throw<InvalidOperationException>().WithMessage("untyped-dispose-err");

        var regFourSync = new ResiliencePipelineRegistry();
        regFourSync.Register("u1", new TrackedUntypedPipeline { ThrowOnDispose = true });
        regFourSync.Register("u2", new TrackedUntypedPipeline { ThrowOnDispose = true });
        regFourSync.Register("t1", new TrackedUntypedOrTypedPipeline<int> { ThrowOnDispose = true });
        regFourSync.Register("t2", new TrackedUntypedOrTypedPipeline<long> { ThrowOnDispose = true });
        ((Action)(() => regFourSync.Dispose())).Should().Throw<AggregateException>()
            .Which.InnerExceptions.Should().HaveCount(4);

        // Multiple exception aggregation on DisposeAsync() (2 untyped + 2 typed throws -> Count == 4 kills ??= -> = mutation!)
        var regFourAsync = new ResiliencePipelineRegistry();
        regFourAsync.Register("u1", new TrackedUntypedPipeline { ThrowOnDispose = true });
        regFourAsync.Register("u2", new TrackedUntypedPipeline { ThrowOnDispose = true });
        regFourAsync.Register("t1", new TrackedAsyncTypedPipeline<int> { ThrowOnDispose = true });
        regFourAsync.Register("t2", new TrackedUntypedOrTypedPipeline<long> { ThrowOnDispose = true });
        (await ((Func<Task>)(async () => await regFourAsync.DisposeAsync())).Should().ThrowAsync<AggregateException>())
            .Which.InnerExceptions.Should().HaveCount(4);
    }

    private readonly record struct UniqueCompilerProbeType(int Value);

    private sealed class StubTypedCompiler : ITypedPipelineCompiler
    {
        public int Calls { get; private set; }
        public IResiliencePipeline<TResult> Compile<[DynamicallyAccessedMembers(DynamicallyAccessedMemberTypes.All)] TResult>(ResiliencePipelineBuilder<TResult> builder)
        {
            Calls++;
            return PassthroughResiliencePipeline.For<TResult>();
        }
    }

    private sealed class ProbeDbException : DbException
    {
        private readonly bool _transient;
        private readonly string? _state;
        private readonly int _code;

        public ProbeDbException(bool isTransient, string? sqlState, int errorCode) : base("db")
        {
            _transient = isTransient;
            _state = sqlState;
            _code = errorCode;
        }

        public override bool IsTransient => _transient;
        public override string? SqlState => _state;
        public override int ErrorCode => _code;
    }

    private sealed class CountingDbClassifier : IDatabaseTransientClassifier
    {
        public int Calls { get; private set; }
        public bool IsTransient(Exception exception)
        {
            Calls++;
            return false;
        }
    }

    private sealed class CustomCoreException : Exception
    {
        public CustomCoreException(string message) : base(message) { }
    }

    private sealed class TrackedUntypedPipeline : IResiliencePipeline
    {
        public int SyncDisposed { get; private set; }
        public int AsyncDisposed { get; private set; }
        public bool ThrowOnDispose { get; init; }

        public ValueTask<TResult> ExecuteAsync<TResult>(Func<ResilienceContext, ValueTask<TResult>> operation, ResilienceContext context, CancellationToken cancellationToken = default) => operation(context);
        public ValueTask ExecuteAsync(Func<ResilienceContext, ValueTask> operation, ResilienceContext context, CancellationToken cancellationToken = default) => operation(context);
        public ValueTask<TResult> ExecuteAsync<TResult>(Func<CancellationToken, ValueTask<TResult>> operation, CancellationToken cancellationToken = default) => operation(cancellationToken);
        public ValueTask ExecuteAsync(Func<CancellationToken, ValueTask> operation, CancellationToken cancellationToken = default) => operation(cancellationToken);

        public void Dispose()
        {
            SyncDisposed++;
            if (ThrowOnDispose) throw new InvalidOperationException("untyped-dispose-err");
        }

        public ValueTask DisposeAsync()
        {
            AsyncDisposed++;
            if (ThrowOnDispose) return ValueTask.FromException(new InvalidOperationException("untyped-async-err"));
            return ValueTask.CompletedTask;
        }
    }

    private sealed class TrackedUntypedOrTypedPipeline<T> : IResiliencePipeline<T>, IDisposable
    {
        public int SyncDisposed { get; private set; }
        public bool ThrowOnDispose { get; init; }
        public ValueTask<T> ExecuteAsync(Func<ResilienceContext, ValueTask<T>> operation, ResilienceContext context, CancellationToken cancellationToken = default) => operation(context);
        public ValueTask<T> ExecuteAsync(Func<CancellationToken, ValueTask<T>> operation, CancellationToken cancellationToken = default) => operation(cancellationToken);

        public void Dispose()
        {
            SyncDisposed++;
            if (ThrowOnDispose) throw new InvalidOperationException("typed-sync-err");
        }
    }

    private sealed class TrackedAsyncTypedPipeline<T> : IResiliencePipeline<T>, IAsyncDisposable
    {
        public int AsyncDisposed { get; private set; }
        public bool ThrowOnDispose { get; init; }
        public ValueTask<T> ExecuteAsync(Func<ResilienceContext, ValueTask<T>> operation, ResilienceContext context, CancellationToken cancellationToken = default) => operation(context);
        public ValueTask<T> ExecuteAsync(Func<CancellationToken, ValueTask<T>> operation, CancellationToken cancellationToken = default) => operation(cancellationToken);

        public ValueTask DisposeAsync()
        {
            AsyncDisposed++;
            if (ThrowOnDispose) return ValueTask.FromException(new InvalidOperationException("typed-async-err"));
            return ValueTask.CompletedTask;
        }
    }
}
