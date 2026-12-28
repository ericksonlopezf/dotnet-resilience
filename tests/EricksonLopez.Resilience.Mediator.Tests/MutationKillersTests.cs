// Copyright © Erickson Lopez. MIT License.
using System;
using System.Threading;
using System.Threading.Tasks;
using System.Threading.Tasks.Sources;
using AwesomeAssertions;
using EricksonLopez.Mediator;
using EricksonLopez.Resilience.Mediator.Behaviors;
using EricksonLopez.Resilience.Mediator.Contracts;
using EricksonLopez.Resilience.Polly.Adapters;
using EricksonLopez.Resilience.Polly.Registration;
using EricksonLopez.Resilience.Registry;
using Xunit;

namespace EricksonLopez.Resilience.Mediator.Tests;

public sealed class MutationKillersTests
{
    static MutationKillersTests()
    {
        PollyResilienceRegistration.Initialize();
    }

    private sealed record PlainQuery : IQuery<int>;

    private sealed record ResilientCmd(string ResiliencePolicy) : ICommand<int>, IResilientRequest;

    private readonly struct DelegateNext : INext<int>
    {
        private readonly Func<ValueTask<int>> _fn;
        public DelegateNext(Func<ValueTask<int>> fn) => _fn = fn;
        public ValueTask<int> InvokeAsync() => _fn();
    }

    private sealed class PreCanceledInjectingExecutor : IResilienceExecutor
    {
        public ValueTask<TResult> ExecuteAsync<TResult>(
            string policyName,
            Func<ResilienceContext, ValueTask<TResult>> operation,
            ResilienceContext? context = null,
            CancellationToken cancellationToken = default)
        {
            using var canceledCts = new CancellationTokenSource();
            canceledCts.Cancel();
            var innerCtx = new ResilienceContext(policyName, cancellationToken: canceledCts.Token);
            return operation(innerCtx);
        }

        public ValueTask ExecuteAsync(string policyName, Func<ResilienceContext, ValueTask> operation, ResilienceContext? context = null, CancellationToken cancellationToken = default) => throw new NotSupportedException();
        public ValueTask<TResult> ExecuteAsync<TResult>(string policyName, Func<CancellationToken, ValueTask<TResult>> operation, CancellationToken cancellationToken = default) => throw new NotSupportedException();
        public ValueTask ExecuteAsync(string policyName, Func<CancellationToken, ValueTask> operation, CancellationToken cancellationToken = default) => throw new NotSupportedException();
    }

    private sealed class PassthroughCustomTokenExecutor : IResilienceExecutor
    {
        private readonly CancellationToken _token;
        public PassthroughCustomTokenExecutor(CancellationToken token) => _token = token;

        public ValueTask<TResult> ExecuteAsync<TResult>(
            string policyName,
            Func<ResilienceContext, ValueTask<TResult>> operation,
            ResilienceContext? context = null,
            CancellationToken cancellationToken = default)
        {
            return operation(new ResilienceContext(policyName, cancellationToken: _token));
        }

        public ValueTask ExecuteAsync(string policyName, Func<ResilienceContext, ValueTask> operation, ResilienceContext? context = null, CancellationToken cancellationToken = default) => throw new NotSupportedException();
        public ValueTask<TResult> ExecuteAsync<TResult>(string policyName, Func<CancellationToken, ValueTask<TResult>> operation, CancellationToken cancellationToken = default) => throw new NotSupportedException();
        public ValueTask ExecuteAsync(string policyName, Func<CancellationToken, ValueTask> operation, CancellationToken cancellationToken = default) => throw new NotSupportedException();
    }

    private sealed class SyncOnlyNoOnCompletedSource : IValueTaskSource<int>
    {
        private readonly int _result;
        public int GetStatusCalls { get; private set; }
        public SyncOnlyNoOnCompletedSource(int result) => _result = result;
        public int GetResult(short token) => _result;
        public ValueTaskSourceStatus GetStatus(short token)
        {
            GetStatusCalls++;
            return ValueTaskSourceStatus.Succeeded;
        }

        public void OnCompleted(Action<object?> continuation, object? state, short token, ValueTaskSourceOnCompletedFlags flags)
            => throw new InvalidOperationException("Must not subscribe continuation on synchronously completed ValueTask");
    }

    [Fact]
    public async Task Handle_WhenCallerTokenIsAlreadyCanceled_ThrowsBeforeEvaluatingRequestOrInvokingNext()
    {
        var executor = new PollyResilienceExecutor(new ResiliencePipelineRegistry());
        var behavior = new ResiliencePipelineBehavior<PlainQuery, int>(executor);
        using var cts = new CancellationTokenSource();
        cts.Cancel();

        var nextCalled = false;
        var next = new DelegateNext(() =>
        {
            nextCalled = true;
            return ValueTask.FromResult(1);
        });

        Func<Task> act = async () => await behavior.Handle(new PlainQuery(), next, cts.Token);
        await act.Should().ThrowAsync<OperationCanceledException>();
        nextCalled.Should().BeFalse();
    }

    [Fact]
    public async Task Handle_WhenInnerPipelineContextTokenIsPreCanceled_ThrowsBeforeInvokingNext()
    {
        var behavior = new ResiliencePipelineBehavior<ResilientCmd, int>(new PreCanceledInjectingExecutor());
        var nextCalled = false;
        var next = new DelegateNext(() =>
        {
            nextCalled = true;
            return ValueTask.FromResult(1);
        });

        Func<Task> act = async () => await behavior.Handle(new ResilientCmd("p"), next, CancellationToken.None);
        await act.Should().ThrowAsync<OperationCanceledException>();
        nextCalled.Should().BeFalse();
    }

    [Fact]
    public async Task Handle_WhenNextIsNonCooperativeTask_DetachesViaWaitAsyncWhenTokenCancels_OnBothPaths()
    {
        var neverCompletes = new TaskCompletionSource<int>(TaskCreationOptions.RunContinuationsAsynchronously);
        var nonCooperativeNext = new DelegateNext(() => new ValueTask<int>(neverCompletes.Task));

        // 1. Non-resilient path with cancelable token -> WaitAsync detaches promptly
        var executor = new PollyResilienceExecutor(new ResiliencePipelineRegistry());
        var plainBehavior = new ResiliencePipelineBehavior<PlainQuery, int>(executor);
        using var cts1 = new CancellationTokenSource(20);
        Func<Task> act1 = async () => await plainBehavior.Handle(new PlainQuery(), nonCooperativeNext, cts1.Token);
        await act1.Should().ThrowAsync<OperationCanceledException>();

        // 2. Resilient path with cancelable inner token -> WaitAsync detaches promptly
        using var cts2 = new CancellationTokenSource(20);
        var resilientBehavior = new ResiliencePipelineBehavior<ResilientCmd, int>(new PassthroughCustomTokenExecutor(cts2.Token));
        Func<Task> act2 = async () => await resilientBehavior.Handle(new ResilientCmd("p"), nonCooperativeNext, CancellationToken.None);
        await act2.Should().ThrowAsync<OperationCanceledException>();
    }

    [Fact]
    public async Task Handle_SynchronousFastPath_WithCancelableToken_AllocatesZeroTaskWrapper()
    {
        using var cts = new CancellationTokenSource();
        var executor = new PollyResilienceExecutor(new ResiliencePipelineRegistry());
        var plainBehavior = new ResiliencePipelineBehavior<PlainQuery, int>(executor);
        var syncSource1 = new SyncOnlyNoOnCompletedSource(999);
        var query = new PlainQuery();
        var syncNext1 = new DelegateNext(() => new ValueTask<int>(syncSource1, 0));
        using var ambientTokenScope = ResilienceExecutionContextScope.SetCurrentToken(cts.Token);

        // Warmup JIT
        (await plainBehavior.Handle(query, syncNext1, cts.Token)).Should().Be(999);

        // IsCompletedSuccessfully calls GetStatus(0) ONCE and then vt.Result calls GetResult(0) directly!
        // If IsCompletedSuccessfully is removed or negated, vt.AsTask() calls GetStatus(0) a SECOND time!
        var probePlain = new SyncOnlyNoOnCompletedSource(999);
        var probePlainNext = new DelegateNext(() => new ValueTask<int>(probePlain, 0));
        var v1 = await plainBehavior.Handle(query, probePlainNext, cts.Token);
        v1.Should().Be(999);
        probePlain.GetStatusCalls.Should().Be(1);

        // Same fast-path verification inside resilient delegate with active cancelable token!
        var innerExec = new PassthroughCustomTokenExecutor(cts.Token);
        var resBehavior = new ResiliencePipelineBehavior<ResilientCmd, int>(innerExec);
        var cmd = new ResilientCmd("p");

        // Warmup
        (await resBehavior.Handle(cmd, syncNext1, CancellationToken.None)).Should().Be(999);

        var probeRes = new SyncOnlyNoOnCompletedSource(999);
        var probeResNext = new DelegateNext(() => new ValueTask<int>(probeRes, 0));
        var v2 = await resBehavior.Handle(cmd, probeResNext, CancellationToken.None);
        v2.Should().Be(999);
        probeRes.GetStatusCalls.Should().Be(1);
    }
}
