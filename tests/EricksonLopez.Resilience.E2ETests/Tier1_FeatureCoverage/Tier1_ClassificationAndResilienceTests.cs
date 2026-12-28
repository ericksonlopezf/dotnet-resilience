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

namespace EricksonLopez.Resilience.E2ETests.Tier1_FeatureCoverage;

[Trait("Category", "Tier1")]
public sealed class Tier1_ClassificationAndResilienceTests
{
    public Tier1_ClassificationAndResilienceTests()
    {
        E2ETestFixtures.EnsureInitialized();
    }

    #region F12: NativeAOT Database Deadlock Classification (5 tests)

    [Fact]
    public void F12_T1_01_ResultRetryClassifier_SuccessResult_ReturnsDoNotRetry()
    {
        var result = Result<string>.Success("ok");
        ResultRetryClassifier.Instance.ClassifyResult(result).Should().Be(RetryabilityDecision.DoNotRetry);
    }

    [Fact]
    public void F12_T1_02_ResultRetryClassifier_TransientError_ReturnsRetry()
    {
        var error = new Error("ERR_BUSY", "DB busy", ErrorType.Unavailable, ErrorSeverity.Error, ErrorRetryability.Transient);
        ResultRetryClassifier.Instance.ClassifyError(error).Should().Be(RetryabilityDecision.Retry);
    }

    [Fact]
    public void F12_T1_03_ResultRetryClassifier_PermanentError_ReturnsDoNotRetry()
    {
        var error = new Error("ERR_VALIDATION", "Invalid payload", ErrorType.Validation, ErrorSeverity.Error, ErrorRetryability.Permanent);
        ResultRetryClassifier.Instance.ClassifyError(error).Should().Be(RetryabilityDecision.DoNotRetry);
    }

    [Fact]
    public void F12_T1_04_TransientExceptionClassifier_StandardTransientExceptions_AreRecognized()
    {
        var socketEx = new SocketException((int)SocketError.TimedOut);
        TransientExceptionClassifier.IsTransient(socketEx).Should().BeTrue();

        var timeoutEx = new ResilienceTimeoutException(TimeSpan.FromSeconds(5), "test-policy");
        TransientExceptionClassifier.IsTransient(timeoutEx).Should().BeTrue();
    }

    [Fact]
    public void F12_T1_05_DatabaseDeadlock_MockSqlDeadlockException_IsEvaluatedSafely()
    {
        var deadlockEx = new E2ETestFixtures.MockDeadlockSqlException(1205);
        // Even under AOT trimming scenarios, evaluating the exception must not throw reflection security or crash exceptions
        Action act = () =>
        {
            var isTransient = TransientExceptionClassifier.IsTransient(deadlockEx);
            var decision = ResultRetryClassifier.Instance.ClassifyException(deadlockEx);
        };
        act.Should().NotThrow();
    }

    #endregion

    #region F13: Unmask Wrapped TimeoutException in TaskCanceledException (5 tests)

    [Fact]
    public void F13_T1_01_TaskCanceledException_WithInnerTimeoutException_ClassifiedSafely()
    {
        var innerTimeout = new TimeoutException("Operation timed out at socket layer.");
        var tce = new TaskCanceledException("The request was canceled due to configured HttpClient.Timeout.", innerTimeout);

        Action act = () =>
        {
            var decision = ResultRetryClassifier.Instance.ClassifyException(tce);
            var isTransient = TransientExceptionClassifier.IsTransient(tce);
        };
        act.Should().NotThrow();
    }

    [Fact]
    public void F13_T1_02_DirectTimeoutException_IsClassifiedAsRetryable()
    {
        var timeoutEx = new TimeoutException("Database connection timeout.");
        var decision = ResultRetryClassifier.Instance.ClassifyException(timeoutEx);
        decision.Should().Be(RetryabilityDecision.Retry);
    }

    [Fact]
    public void F13_T1_03_ResilienceTimeoutException_IsClassifiedAsRetryable()
    {
        var resTimeout = new ResilienceTimeoutException(TimeSpan.FromSeconds(2), "api-timeout");
        ResultRetryClassifier.Instance.ClassifyException(resTimeout).Should().Be(RetryabilityDecision.Retry);
    }

    [Fact]
    public void F13_T1_04_OperationCanceledException_DirectCallerCancel_IsNotTransient()
    {
        using var cts = new CancellationTokenSource();
        cts.Cancel();

        var oce = new OperationCanceledException(cts.Token);
        var decision = ResultRetryClassifier.Instance.ClassifyException(oce);
        decision.Should().Be(RetryabilityDecision.DoNotRetry);
    }

    [Fact]
    public void F13_T1_05_TransientExceptionClassifier_TimeoutException_ReturnsTrue()
    {
        var timeoutEx = new TimeoutException("HTTP call timed out");
        TransientExceptionClassifier.IsTransient(timeoutEx).Should().BeTrue();
    }

    #endregion
}
