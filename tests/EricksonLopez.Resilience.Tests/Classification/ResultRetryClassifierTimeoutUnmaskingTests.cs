// Copyright © Erickson Lopez. MIT License.
using System;
using System.Threading;
using System.Threading.Tasks;
using AwesomeAssertions;
using EricksonLopez.Resilience.Classification;
using EricksonLopez.Resilience.Exceptions;
using Xunit;

namespace EricksonLopez.Resilience.Tests.Classification;

public sealed class ResultRetryClassifierTimeoutUnmaskingTests
{
    private readonly ResultRetryClassifier _classifier = ResultRetryClassifier.Instance;

    [Fact]
    public void PlainOperationCanceledException_WithoutInnerException_ReturnsDoNotRetry()
    {
        var ex = new OperationCanceledException(new CancellationToken(true));
        _classifier.ClassifyException(ex).Should().Be(RetryabilityDecision.DoNotRetry);
    }

    [Fact]
    public void PlainTaskCanceledException_WithoutInnerException_ReturnsDoNotRetry()
    {
        var ex = new TaskCanceledException("User cancellation requested");
        _classifier.ClassifyException(ex).Should().Be(RetryabilityDecision.DoNotRetry);
    }

    [Fact]
    public void TaskCanceledException_WrappingTimeoutException_ReturnsRetry()
    {
        // Standard .NET HttpClient timeout scenario
        var innerTimeout = new TimeoutException("The request was canceled due to the configured HttpClient.Timeout of 100 seconds elapsing.");
        var tce = new TaskCanceledException("HttpClient timeout occurred", innerTimeout);

        var decision = _classifier.ClassifyException(tce);
        decision.Should().Be(RetryabilityDecision.Retry);
    }

    [Fact]
    public void OperationCanceledException_WrappingTimeoutException_ReturnsRetry()
    {
        var innerTimeout = new TimeoutException("Operation timed out");
        var oce = new OperationCanceledException("Operation timed out and was canceled", innerTimeout);

        var decision = _classifier.ClassifyException(oce);
        decision.Should().Be(RetryabilityDecision.Retry);
    }

    [Fact]
    public void TaskCanceledException_WrappingResilienceTimeoutException_ReturnsRetry()
    {
        var innerResilienceTimeout = new ResilienceTimeoutException(TimeSpan.FromSeconds(3), "HttpPipeline");
        var tce = new TaskCanceledException("Pipeline timeout", innerResilienceTimeout);

        var decision = _classifier.ClassifyException(tce);
        decision.Should().Be(RetryabilityDecision.Retry);
    }

    [Fact]
    public void OperationCanceledException_WrappingTimeoutRejectedException_ReturnsRetry()
    {
        var innerTimeoutRejected = new TimeoutRejectedException();
        var oce = new OperationCanceledException("Polly timeout rejected", innerTimeoutRejected);

        var decision = _classifier.ClassifyException(oce);
        decision.Should().Be(RetryabilityDecision.Retry);
    }

    [Fact]
    public void TaskCanceledException_WrappingNonTimeoutException_ReturnsDoNotRetry()
    {
        var innerOther = new InvalidOperationException("Connection closed by host");
        var tce = new TaskCanceledException("Canceled due to state error", innerOther);

        var decision = _classifier.ClassifyException(tce);
        decision.Should().Be(RetryabilityDecision.DoNotRetry);
    }

    [Fact]
    public void TransientExceptionClassifier_IsTransient_WithMaskedTimeout_ReturnsTrue()
    {
        var innerTimeout = new TimeoutException("Timed out");
        var tce = new TaskCanceledException("HttpClient timeout", innerTimeout);

        TransientExceptionClassifier.IsTransient(tce).Should().BeTrue();
    }
}
