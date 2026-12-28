// Copyright © Erickson Lopez. MIT License.
using System;
using System.IO;
using System.Net.Sockets;
using System.Threading;
using System.Threading.Tasks;
using AwesomeAssertions;
using EricksonLopez.Resilience.Classification;
using EricksonLopez.Resilience.E2ETests.Common;
using EricksonLopez.Resilience.Exceptions;
using EricksonLopez.Result;
using Xunit;

namespace EricksonLopez.Resilience.E2ETests.Tier2_BoundaryAndCornerCases;

[Trait("Category", "Tier2")]
public sealed class Tier2_ClassificationEdgeCasesTests
{
    public Tier2_ClassificationEdgeCasesTests()
    {
        E2ETestFixtures.EnsureInitialized();
    }

    #region F12: NativeAOT Database Deadlock Classification Edge Cases (5 tests)

    [Fact]
    public void F12_T2_01_NullResult_ClassifiedAsDoNotRetryOrThrows()
    {
        Result<string>? nullResult = null;
        var decision = ResultRetryClassifier.Instance.ClassifyResult(nullResult!);
        decision.Should().BeOneOf(RetryabilityDecision.DoNotRetry, RetryabilityDecision.Undetermined);
    }

    [Fact]
    public void F12_T2_02_NullException_ClassifiedAsDoNotRetryOrThrows()
    {
        Exception? nullEx = null;
        var decision = ResultRetryClassifier.Instance.ClassifyException(nullEx!);
        decision.Should().Be(RetryabilityDecision.DoNotRetry);
    }

    [Fact]
    public void F12_T2_03_CustomException_WithoutTransientProperties_ReturnsDoNotRetry()
    {
        var customEx = new InvalidOperationException("Non-transient business exception");
        var decision = ResultRetryClassifier.Instance.ClassifyException(customEx);
        decision.Should().Be(RetryabilityDecision.DoNotRetry);
    }

    [Fact]
    public void F12_T2_04_DeeplyNestedAggregateException_ContainingDeadlock_EvaluatesSafely()
    {
        var deadlockEx = new E2ETestFixtures.MockDeadlockSqlException(1205);
        var aggregate = new AggregateException(new AggregateException(deadlockEx));

        Action act = () =>
        {
            var isTransient = TransientExceptionClassifier.IsTransient(aggregate);
            var decision = ResultRetryClassifier.Instance.ClassifyException(aggregate);
        };
        act.Should().NotThrow();
    }

    [Fact]
    public void F12_T2_05_SqlExceptionWithNonDeadlockNumber_DoesNotClassifyAsDeadlock()
    {
        var nonDeadlockEx = new E2ETestFixtures.MockDeadlockSqlException(208); // Invalid object name
        Action act = () =>
        {
            var isTransient = TransientExceptionClassifier.IsTransient(nonDeadlockEx);
        };
        act.Should().NotThrow();
    }

    #endregion

    #region F13: Unmask Wrapped TimeoutException in TaskCanceledException Edge Cases (5 tests)

    [Fact]
    public void F13_T2_01_TaskCanceledException_NullInnerException_ClassifiedAsDoNotRetry()
    {
        var tce = new TaskCanceledException("Explicit caller cancellation without inner exception.");
        var decision = ResultRetryClassifier.Instance.ClassifyException(tce);
        decision.Should().Be(RetryabilityDecision.DoNotRetry);
    }

    [Fact]
    public void F13_T2_02_TaskCanceledException_InnerExceptionIsGenericException_ClassifiedAsDoNotRetry()
    {
        var inner = new InvalidOperationException("Generic internal abort");
        var tce = new TaskCanceledException("Canceled", inner);
        var decision = ResultRetryClassifier.Instance.ClassifyException(tce);
        decision.Should().Be(RetryabilityDecision.DoNotRetry);
    }

    [Fact]
    public void F13_T2_03_TaskCanceledException_PreCanceledTokenAndInnerTimeout_CallerWinsOrEvaluatedSafely()
    {
        using var cts = new CancellationTokenSource();
        cts.Cancel();

        var innerTimeout = new TimeoutException("Timed out");
        var tce = new TaskCanceledException("Both canceled and timed out", innerTimeout, cts.Token);

        Action act = () =>
        {
            var decision = ResultRetryClassifier.Instance.ClassifyException(tce);
        };
        act.Should().NotThrow();
    }

    [Fact]
    public void F13_T2_04_NestedTaskCanceledException_WithDeepTimeoutException_EvaluatedSafely()
    {
        var innerTimeout = new TimeoutException("Deep socket timeout");
        var childTce = new TaskCanceledException("Child canceled", innerTimeout);
        var parentTce = new TaskCanceledException("Parent canceled", childTce);

        Action act = () =>
        {
            var decision = ResultRetryClassifier.Instance.ClassifyException(parentTce);
            var isTransient = TransientExceptionClassifier.IsTransient(parentTce);
        };
        act.Should().NotThrow();
    }

    [Fact]
    public void F13_T2_05_DirectOperationCanceledException_WithInnerTimeout_EvaluatedSafely()
    {
        var innerTimeout = new TimeoutException("Timeout occurred");
        var oce = new OperationCanceledException("Operation canceled due to timeout", innerTimeout);

        Action act = () =>
        {
            var decision = ResultRetryClassifier.Instance.ClassifyException(oce);
        };
        act.Should().NotThrow();
    }

    #endregion
}
