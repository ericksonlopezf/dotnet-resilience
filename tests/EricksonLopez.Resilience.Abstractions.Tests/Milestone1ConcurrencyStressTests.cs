// Copyright © Erickson Lopez. MIT License.
using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using AwesomeAssertions;
using EricksonLopez.Resilience;
using Xunit;

namespace EricksonLopez.Resilience.Abstractions.Tests;

/// <summary>
/// Adversarial stress testing and empirical verification suite for Milestone 1:
/// - F02: ResilienceExecutionContextScope (ambient token bridge, parallel task isolation, nested LIFO unwinding, cancellation propagation)
/// - F03: ResilienceContext.WithAttemptNumber (speculative hedging immutability, zero data races, zero-allocation short circuit)
/// - F10: IResiliencePipeline lifecycle disposal (IDisposable, IAsyncDisposable, concurrent disposal safety)
/// </summary>
public sealed class Milestone1ConcurrencyStressTests
{
    #region F02: ResilienceExecutionContextScope Stress Tests

    [Fact]
    public async Task ExecutionContextScope_ParallelTasks_HighConcurrencyIsolation_NoCrossContamination()
    {
        const int concurrentTasksCount = 200;
        var startGate = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
        var violationCount = 0;
        var completedCount = 0;

        var tasks = Enumerable.Range(1, concurrentTasksCount).Select(async taskId =>
        {
            // Wait for simultaneous release
            await startGate.Task;

            using var cts = new CancellationTokenSource();
            var expectedToken = cts.Token;

            using (ResilienceExecutionContextScope.SetCurrentToken(expectedToken))
            {
                // Verify initial assignment
                if (ResilienceExecutionContextScope.CurrentToken != expectedToken)
                {
                    Interlocked.Increment(ref violationCount);
                }

                // Async hop 1: Task.Yield to force context capture and continuation scheduling
                await Task.Yield();
                if (ResilienceExecutionContextScope.CurrentToken != expectedToken)
                {
                    Interlocked.Increment(ref violationCount);
                }

                // Async hop 2: Task.Delay with randomized jitter to interleave thread pool workers
                await Task.Delay(Random.Shared.Next(1, 25));
                if (ResilienceExecutionContextScope.CurrentToken != expectedToken)
                {
                    Interlocked.Increment(ref violationCount);
                }

                // Async hop 3: Sub-task invocation inheriting async local context
                await Task.Run(async () =>
                {
                    await Task.Yield();
                    if (ResilienceExecutionContextScope.CurrentToken != expectedToken)
                    {
                        Interlocked.Increment(ref violationCount);
                    }
                });

                if (ResilienceExecutionContextScope.CurrentToken != expectedToken)
                {
                    Interlocked.Increment(ref violationCount);
                }
            }

            // Exited scope: Ambient token in this async context should now be default
            if (ResilienceExecutionContextScope.CurrentToken != CancellationToken.None)
            {
                Interlocked.Increment(ref violationCount);
            }

            Interlocked.Increment(ref completedCount);
        }).ToArray();

        // Release all 200 tasks simultaneously
        startGate.SetResult(true);
        await Task.WhenAll(tasks);

        completedCount.Should().Be(concurrentTasksCount);
        violationCount.Should().Be(0, "Ambient tokens must remain strictly isolated across parallel tasks without leakage");
        ResilienceExecutionContextScope.CurrentToken.Should().Be(CancellationToken.None);
    }

    [Fact]
    public async Task ExecutionContextScope_ParentChildHierarchy_ChildModificationsDoNotLeakToParent()
    {
        const int childTaskCount = 150;
        using var parentCts = new CancellationTokenSource();
        var parentToken = parentCts.Token;

        using (ResilienceExecutionContextScope.SetCurrentToken(parentToken))
        {
            ResilienceExecutionContextScope.CurrentToken.Should().Be(parentToken);

            var childViolationCount = 0;
            var childTasks = Enumerable.Range(1, childTaskCount).Select(async _ =>
            {
                // Child should initially inherit parent token
                if (ResilienceExecutionContextScope.CurrentToken != parentToken)
                {
                    Interlocked.Increment(ref childViolationCount);
                }

                // Child sets its own token in a child scope
                using var childCts = new CancellationTokenSource();
                using (ResilienceExecutionContextScope.SetCurrentToken(childCts.Token))
                {
                    await Task.Delay(Random.Shared.Next(2, 20));
                    if (ResilienceExecutionContextScope.CurrentToken != childCts.Token)
                    {
                        Interlocked.Increment(ref childViolationCount);
                    }
                }

                // Exiting child scope in child async flow restores parent token
                if (ResilienceExecutionContextScope.CurrentToken != parentToken)
                {
                    Interlocked.Increment(ref childViolationCount);
                }
            }).ToArray();

            await Task.WhenAll(childTasks);
            childViolationCount.Should().Be(0);

            // Crucial: Parent ambient context must STILL observe parentToken, unaffected by children
            ResilienceExecutionContextScope.CurrentToken.Should().Be(parentToken);
            ResilienceExecutionContextScope.HasCurrentToken.Should().BeTrue();
        }

        // Exiting parent scope restores CancellationToken.None
        ResilienceExecutionContextScope.CurrentToken.Should().Be(CancellationToken.None);
    }

    [Fact]
    public void ExecutionContextScope_DeeplyNestedScopes_LIFO_ExactReverseOrderRestoration()
    {
        const int depth = 50;
        var tokenSources = new List<CancellationTokenSource>(depth);
        var scopes = new Stack<ResilienceExecutionContextScope.TokenScope>(depth);

        for (int i = 0; i < depth; i++)
        {
            var cts = new CancellationTokenSource();
            tokenSources.Add(cts);
            var scope = ResilienceExecutionContextScope.SetCurrentToken(cts.Token);
            scopes.Push(scope);

            // Verify immediately after setting
            ResilienceExecutionContextScope.CurrentToken.Should().Be(cts.Token);
        }

        // Now unwind LIFO stack one by one and verify exact reverse restoration
        for (int i = depth - 1; i >= 0; i--)
        {
            ResilienceExecutionContextScope.CurrentToken.Should().Be(tokenSources[i].Token);
            var scope = scopes.Pop();
            scope.Dispose();

            if (i > 0)
            {
                ResilienceExecutionContextScope.CurrentToken.Should().Be(tokenSources[i - 1].Token);
            }
            else
            {
                ResilienceExecutionContextScope.CurrentToken.Should().Be(CancellationToken.None);
            }
        }

        // Cleanup CTS
        foreach (var cts in tokenSources)
        {
            cts.Dispose();
        }

        ResilienceExecutionContextScope.CurrentToken.Should().Be(CancellationToken.None);
    }

    [Fact]
    public void ExecutionContextScope_CancellationPropagation_LinkedParentAndChildTokens()
    {
        using var parentCts = new CancellationTokenSource();
        using var childCts = CancellationTokenSource.CreateLinkedTokenSource(parentCts.Token);

        // Scenario 1: Parent cancellation propagates through ambient token when linked
        using (ResilienceExecutionContextScope.SetCurrentToken(childCts.Token))
        {
            ResilienceExecutionContextScope.CurrentToken.IsCancellationRequested.Should().BeFalse();

            // Canceling parent must reflect in child token observed via CurrentToken
            parentCts.Cancel();

            ResilienceExecutionContextScope.CurrentToken.IsCancellationRequested.Should().BeTrue();
            childCts.IsCancellationRequested.Should().BeTrue();
        }

        // Scenario 2: Canceling child token does not cancel independent parent token
        using var independentParentCts = new CancellationTokenSource();
        using var independentChildCts = new CancellationTokenSource();

        using (ResilienceExecutionContextScope.SetCurrentToken(independentParentCts.Token))
        {
            using (ResilienceExecutionContextScope.SetCurrentToken(independentChildCts.Token))
            {
                ResilienceExecutionContextScope.CurrentToken.Should().Be(independentChildCts.Token);
                independentChildCts.Cancel();
                ResilienceExecutionContextScope.CurrentToken.IsCancellationRequested.Should().BeTrue();
            }

            // Exiting child scope restores independent parent token, which remains un-canceled
            ResilienceExecutionContextScope.CurrentToken.Should().Be(independentParentCts.Token);
            ResilienceExecutionContextScope.CurrentToken.IsCancellationRequested.Should().BeFalse();
        }
    }

    [Fact]
    public async Task ExecutionContextScope_HighConcurrencyCancellationStress_PropagatesAccurately()
    {
        const int parallelCount = 100;
        var startGate = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
        var observedCancellationCount = 0;

        var tasks = Enumerable.Range(1, parallelCount).Select(async i =>
        {
            await startGate.Task;

            using var parentCts = new CancellationTokenSource();
            using var childCts = CancellationTokenSource.CreateLinkedTokenSource(parentCts.Token);

            using (ResilienceExecutionContextScope.SetCurrentToken(childCts.Token))
            {
                // In half the tasks, parent cancels; in the other half, child cancels
                if (i % 2 == 0)
                {
                    await Task.Run(() => parentCts.Cancel());
                }
                else
                {
                    await Task.Run(() => childCts.Cancel());
                }

                // Verify downstream handler reading ambient token sees cancellation
                if (ResilienceExecutionContextScope.CurrentToken.IsCancellationRequested)
                {
                    Interlocked.Increment(ref observedCancellationCount);
                }
            }
        }).ToArray();

        startGate.SetResult(true);
        await Task.WhenAll(tasks);

        observedCancellationCount.Should().Be(parallelCount, "Every task must observe cancellation accurately through CurrentToken");
    }

    [Fact]
    public void ExecutionContextScope_DefaultStructAndMultipleDisposals_ThreadSafeAndIdempotent()
    {
        // 1. default(TokenScope) disposal must be safe
        var defaultScope = default(ResilienceExecutionContextScope.TokenScope);
        var actDefault = () => defaultScope.Dispose();
        actDefault.Should().NotThrow();

        // 2. Disposing multiple times must be idempotent
        using var cts = new CancellationTokenSource();
        var scope = ResilienceExecutionContextScope.SetCurrentToken(cts.Token);
        scope.Dispose();
        scope.Dispose();
        scope.Dispose();

        ResilienceExecutionContextScope.CurrentToken.Should().Be(CancellationToken.None);
    }

    #endregion

    #region F03: ResilienceContext.WithAttemptNumber Immutability & Hedging Stress Tests

    [Fact]
    public async Task ResilienceContext_SpeculativeHedgingSimulation_HighConcurrency_ZeroDataRaces()
    {
        const int concurrentAttempts = 200;
        var rootContext = ResilienceContext.Create("hedged-speculative-pipeline", attemptNumber: 1);
        rootContext.SetProperty("RootSharedProperty", "ImmutableValue");
        rootContext.SetProperty("Tenant", "Tenant-Primary");

        var startGate = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
        var raceConditionViolations = 0;
        var attemptsRecorded = new ConcurrentBag<int>();

        // Background monitor continuously reading rootContext.AttemptNumber to detect dirty reads or torn writes
        var monitorCts = new CancellationTokenSource();
        var rootMutationsObserved = 0;
        var monitorTask = Task.Run(() =>
        {
            while (!monitorCts.Token.IsCancellationRequested)
            {
                if (rootContext.AttemptNumber != 1)
                {
                    Interlocked.Increment(ref rootMutationsObserved);
                }
            }
        });

        var speculativeTasks = Enumerable.Range(1, concurrentAttempts).Select(async attemptId =>
        {
            await startGate.Task;

            // Speculative hedge branch: with copy-on-write attempt index
            var attemptContext = rootContext.WithAttemptNumber(attemptId);

            // Attempt context must have the new attempt index and not be the root reference (unless attemptId == 1)
            if (attemptId == 1)
            {
                if (!ReferenceEquals(attemptContext, rootContext))
                {
                    Interlocked.Increment(ref raceConditionViolations);
                }
            }
            else
            {
                if (ReferenceEquals(attemptContext, rootContext))
                {
                    Interlocked.Increment(ref raceConditionViolations);
                }
            }

            if (attemptContext.AttemptNumber != attemptId)
            {
                Interlocked.Increment(ref raceConditionViolations);
            }

            // Verify isolated mutation on branch does not touch root
            attemptContext.SetProperty($"BranchSpecificProp_{attemptId}", attemptId);

            // Jittered async delay
            await Task.Delay(Random.Shared.Next(1, 15));

            // Verify attempt number remains invariant over time
            if (attemptContext.AttemptNumber != attemptId)
            {
                Interlocked.Increment(ref raceConditionViolations);
            }

            attemptsRecorded.Add(attemptContext.AttemptNumber);
        }).ToArray();

        startGate.SetResult(true);
        await Task.WhenAll(speculativeTasks);
        monitorCts.Cancel();
        await monitorTask;

        // Assertions
        rootMutationsObserved.Should().Be(0, "Root context AttemptNumber must never be mutated during speculative hedging");
        raceConditionViolations.Should().Be(0, "No data races or cross-branch attempt pollution allowed");
        rootContext.AttemptNumber.Should().Be(1);
        attemptsRecorded.Count.Should().Be(concurrentAttempts);
        attemptsRecorded.Distinct().Count().Should().Be(concurrentAttempts);

        // Verify root properties were untouched by branches
        for (int i = 2; i <= concurrentAttempts; i++)
        {
            rootContext.Properties.ContainsKey($"BranchSpecificProp_{i}").Should().BeFalse();
        }
    }

    [Fact]
    public void ResilienceContext_WithAttemptNumber_SameValue_ReturnsSameInstanceZeroAllocation()
    {
        var context = ResilienceContext.Create("zero-alloc-policy", attemptNumber: 4);

        // Warmup JIT
        var sameWarmup = context.WithAttemptNumber(4);
        ReferenceEquals(context, sameWarmup).Should().BeTrue();

        // Verify reference equality across various attempt numbers
        for (int attempt = 0; attempt <= 10; attempt++)
        {
            var ctx = ResilienceContext.Create("policy", attemptNumber: attempt);
            var result = ctx.WithAttemptNumber(attempt);
            ReferenceEquals(ctx, result).Should().BeTrue();
        }

        // Measure heap allocation for short-circuit path
        var testContext = ResilienceContext.Create("alloc-test-policy", attemptNumber: 7);
        long beforeAlloc = GC.GetAllocatedBytesForCurrentThread();

        for (int i = 0; i < 1000; i++)
        {
            var result = testContext.WithAttemptNumber(7);
            if (!ReferenceEquals(result, testContext))
            {
                throw new InvalidOperationException("Reference mismatch in short-circuit");
            }
        }

        long afterAlloc = GC.GetAllocatedBytesForCurrentThread();
        long totalAllocated = afterAlloc - beforeAlloc;

        totalAllocated.Should().Be(0, "Calling WithAttemptNumber with current AttemptNumber must allocate 0 bytes on the hot path");
    }

    [Fact]
    public void ResilienceContext_WithAttemptNumber_BoundaryValues_BehavesCorrectly()
    {
        var context = ResilienceContext.Create("boundary-policy", 1);

        // Attempt 0 is valid
        var zeroContext = context.WithAttemptNumber(0);
        zeroContext.AttemptNumber.Should().Be(0);

        // int.MaxValue is valid
        var maxContext = context.WithAttemptNumber(int.MaxValue);
        maxContext.AttemptNumber.Should().Be(int.MaxValue);

        // Negative values throw ArgumentOutOfRangeException
        var actNegative = () => context.WithAttemptNumber(-1);
        actNegative.Should().Throw<ArgumentOutOfRangeException>();

        var actMin = () => context.WithAttemptNumber(int.MinValue);
        actMin.Should().Throw<ArgumentOutOfRangeException>();
    }

    [Fact]
    public void ResilienceContext_ChainedBranchDivergence_FullIsolation()
    {
        var root = ResilienceContext.Create("base-policy", 1)
            .WithCorrelationId("corr-root");

        // Speculative branch 1
        var branch1 = root.WithAttemptNumber(2).WithOperationName("Speculative-1");
        // Speculative branch 2
        var branch2 = root.WithAttemptNumber(3).WithOperationName("Speculative-2");

        // Assert divergence
        root.AttemptNumber.Should().Be(1);
        root.OperationName.Should().Be("base-policy");

        branch1.AttemptNumber.Should().Be(2);
        branch1.OperationName.Should().Be("Speculative-1");
        branch1.CorrelationId.Should().Be("corr-root");

        branch2.AttemptNumber.Should().Be(3);
        branch2.OperationName.Should().Be("Speculative-2");
        branch2.CorrelationId.Should().Be("corr-root");
    }

    #endregion

    #region F10: IResiliencePipeline Disposal Stress Tests

    private sealed class TrackingDisposablePipeline : IResiliencePipeline
    {
        private int _disposeCalls;
        private int _disposeAsyncCalls;

        public int DisposeCalls => _disposeCalls;
        public int DisposeAsyncCalls => _disposeAsyncCalls;

        public void Dispose()
        {
            Interlocked.Increment(ref _disposeCalls);
            GC.SuppressFinalize(this);
        }

        public ValueTask DisposeAsync()
        {
            Interlocked.Increment(ref _disposeAsyncCalls);
            Dispose();
            GC.SuppressFinalize(this);
            return ValueTask.CompletedTask;
        }

        public ValueTask<TResult> ExecuteAsync<TResult>(Func<ResilienceContext, ValueTask<TResult>> operation, ResilienceContext context, CancellationToken cancellationToken = default) => operation(context);
        public ValueTask<TResult> ExecuteAsync<TResult>(Func<CancellationToken, ValueTask<TResult>> operation, CancellationToken cancellationToken = default) => operation(cancellationToken);
        public ValueTask ExecuteAsync(Func<ResilienceContext, ValueTask> operation, ResilienceContext context, CancellationToken cancellationToken = default) => operation(context);
        public ValueTask ExecuteAsync(Func<CancellationToken, ValueTask> operation, CancellationToken cancellationToken = default) => operation(cancellationToken);
    }

    private sealed class DefaultNoOpPipeline : IResiliencePipeline
    {
        public ValueTask<TResult> ExecuteAsync<TResult>(Func<ResilienceContext, ValueTask<TResult>> operation, ResilienceContext context, CancellationToken cancellationToken = default) => operation(context);
        public ValueTask<TResult> ExecuteAsync<TResult>(Func<CancellationToken, ValueTask<TResult>> operation, CancellationToken cancellationToken = default) => operation(cancellationToken);
        public ValueTask ExecuteAsync(Func<ResilienceContext, ValueTask> operation, ResilienceContext context, CancellationToken cancellationToken = default) => operation(context);
        public ValueTask ExecuteAsync(Func<CancellationToken, ValueTask> operation, CancellationToken cancellationToken = default) => operation(cancellationToken);
    }

    [Fact]
    public async Task PipelineDisposal_DefaultInterfaceMethods_IdempotentAndNoThrow()
    {
        IResiliencePipeline pipeline = new DefaultNoOpPipeline();

        // Dispose multiple times
        var actDispose = () =>
        {
            pipeline.Dispose();
            pipeline.Dispose();
            pipeline.Dispose();
        };
        actDispose.Should().NotThrow();

        // DisposeAsync multiple times
        var actDisposeAsync = async () =>
        {
            await pipeline.DisposeAsync();
            await pipeline.DisposeAsync();
            await pipeline.DisposeAsync();
        };
        await actDisposeAsync.Should().NotThrowAsync();
    }

    [Fact]
    public async Task PipelineDisposal_HighConcurrencyDisposeCalls_ThreadSafe()
    {
        const int concurrentCallers = 100;
        var pipeline = new TrackingDisposablePipeline();
        IResiliencePipeline iface = pipeline;

        var startGate = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);

        var tasks = Enumerable.Range(1, concurrentCallers).Select(async i =>
        {
            await startGate.Task;

            if (i % 2 == 0)
            {
                iface.Dispose();
            }
            else
            {
                await iface.DisposeAsync();
            }
        }).ToArray();

        startGate.SetResult(true);
        await Task.WhenAll(tasks);

        // Verify all 100 concurrent disposal calls completed without exceptions
        (pipeline.DisposeCalls + pipeline.DisposeAsyncCalls).Should().BeGreaterThan(0);
    }

    [Fact]
    public async Task PipelineDisposal_InterleavedDisposeAndDisposeAsync_CompletesSuccessfully()
    {
        var pipeline = new TrackingDisposablePipeline();
        IResiliencePipeline iface = pipeline;

        // Sequence: Dispose -> DisposeAsync -> Dispose -> DisposeAsync
        iface.Dispose();
        await iface.DisposeAsync();
        iface.Dispose();
        await iface.DisposeAsync();

        pipeline.DisposeAsyncCalls.Should().Be(2);
        // Each DisposeAsync calls Dispose internally, plus 2 direct calls = 4
        pipeline.DisposeCalls.Should().Be(4);
    }

    #endregion
}
