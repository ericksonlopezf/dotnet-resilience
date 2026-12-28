// Copyright © Erickson Lopez. MIT License.
using System;
using System.IO;
using System.Net.Sockets;
using AwesomeAssertions;
using EricksonLopez.Resilience.Builder;
using EricksonLopez.Resilience.Classification;
using EricksonLopez.Resilience.Exceptions;
using EricksonLopez.Resilience.Options;
using EricksonLopez.Result;
using FsCheck.Xunit;
using Xunit;

namespace EricksonLopez.Resilience.Tests;

[Collection("CoreStaticStateTests")]
public sealed class PropertyBasedClassificationInvariantsTests
{
    private static readonly ErrorType[] AllErrorTypes = Enum.GetValues<ErrorType>();
    private static readonly ErrorSeverity[] AllSeverities = Enum.GetValues<ErrorSeverity>();
    private static readonly ErrorRetryability[] AllRetryabilities = Enum.GetValues<ErrorRetryability>();

    [Property(MaxTest = 20)]
    public void Inv01_Inv06_ResultRetryClassifier_AlgebraicTotality_SuccessAndDomainErrorsNeverRetry(
        byte typeIdx,
        byte sevIdx,
        byte retryIdx,
        int payload,
        bool isSuccess)
    {
        var classifier = ResultRetryClassifier.Instance;

        if (isSuccess)
        {
            classifier.ClassifyResult(Result.Result.Success()).Should().Be(RetryabilityDecision.DoNotRetry);
            classifier.ClassifyResult(Result<int>.Success(payload)).Should().Be(RetryabilityDecision.DoNotRetry);
            return;
        }

        var errorType = AllErrorTypes[typeIdx % AllErrorTypes.Length];
        var severity = AllSeverities[sevIdx % AllSeverities.Length];
        var retryability = AllRetryabilities[retryIdx % AllRetryabilities.Length];

        var error = new Error("PROP_CODE", "Property generated error", errorType, severity, retryability);
        var typedDecision = classifier.ClassifyResult(Result<int>.Failure(error));
        var untypedDecision = classifier.ClassifyResult(Result.Result.Failure(error));
        var directErrorDecision = classifier.ClassifyError(error);

        typedDecision.Should().Be(directErrorDecision);
        untypedDecision.Should().Be(directErrorDecision);

        if (retryability == ErrorRetryability.Transient)
        {
            directErrorDecision.Should().Be(RetryabilityDecision.Retry);
        }
        else if (retryability == ErrorRetryability.Permanent)
        {
            directErrorDecision.Should().Be(RetryabilityDecision.DoNotRetry);
        }
        else if (errorType is ErrorType.Validation or ErrorType.Domain or ErrorType.NotFound or ErrorType.Conflict or ErrorType.Unauthorized or ErrorType.Forbidden)
        {
            directErrorDecision.Should().Be(RetryabilityDecision.DoNotRetry);
        }
        else if (errorType is ErrorType.Unavailable or ErrorType.Infrastructure)
        {
            directErrorDecision.Should().Be(RetryabilityDecision.Retry);
        }
        else
        {
            directErrorDecision.Should().Be(RetryabilityDecision.Undetermined);
        }
    }

    [Property(MaxTest = 20)]
    public void ClassifyException_ExceptionTreesAndAggregates_NeverRetryProgrammingOrFilesystemOrCanceledFaults(
        byte kind,
        bool wrapInAggregate)
    {
        var classifier = ResultRetryClassifier.Instance;
        Exception leaf = (kind % 9) switch
        {
            0 => new ArgumentException("bad arg"),
            1 => new InvalidOperationException("bad state"),
            2 => new FileNotFoundException("missing.cfg"),
            3 => new DirectoryNotFoundException("missing-dir"),
            4 => new UnauthorizedAccessException("denied"),
            5 => new OperationCanceledException("caller canceled"),
            6 => new CircuitBrokenException("cb-open"),
            7 => new TimeoutException("transient timeout"),
            _ => new SocketException(10054)
        };

        var isExpectedTransient = (kind % 9) >= 7;
        var subject = wrapInAggregate
            ? new AggregateException(new FormatException("undetermined outer"), leaf)
            : leaf;

        var decision = classifier.ClassifyException(subject);
        if (isExpectedTransient)
        {
            decision.Should().Be(RetryabilityDecision.Retry);
        }
        else
        {
            decision.Should().NotBe(RetryabilityDecision.Retry);
        }

        // Poison-pill invariant: an AggregateException containing any permanent DoNotRetry exception must NEVER retry
        var poisonedAggregate = new AggregateException(new InvalidOperationException("permanent poison pill"), leaf);
        classifier.ClassifyException(poisonedAggregate).Should().Be(RetryabilityDecision.DoNotRetry);
    }

    [Property(MaxTest = 20)]
    public void Inv17_Validator_RejectsOutOfDomainAndAcceptsInDomainOptions(
        int maxRetries,
        int delayMs,
        double failureRatio,
        int minThroughput)
    {
        var builder = new ResiliencePipelineBuilder("prop-validator");

        var retryOpt = new RetryStrategyOptions
        {
            MaxRetryAttempts = maxRetries,
            Delay = TimeSpan.FromMilliseconds(Math.Clamp(delayMs, -1000, 1000))
        };

        if (retryOpt.MaxRetryAttempts < 0 || retryOpt.Delay < TimeSpan.Zero)
        {
            Action act = () => builder.AddRetry(retryOpt);
            act.Should().Throw<ResilienceConfigurationException>();
        }
        else
        {
            Action act = () => builder.AddRetry(retryOpt);
            act.Should().NotThrow();
        }

        var cbOpt = new CircuitBreakerStrategyOptions
        {
            FailureRatio = failureRatio,
            MinimumThroughput = minThroughput,
            SamplingDuration = TimeSpan.FromSeconds(10),
            BreakDuration = TimeSpan.FromMilliseconds(50)
        };

        var validRatio = !double.IsNaN(failureRatio) && !double.IsInfinity(failureRatio) && failureRatio > 0.0 && failureRatio <= 1.0;
        if (!validRatio || minThroughput <= 0)
        {
            Action actCb = () => builder.AddCircuitBreaker(cbOpt);
            actCb.Should().Throw<ResilienceConfigurationException>();
        }
        else
        {
            Action actCb = () => builder.AddCircuitBreaker(cbOpt);
            actCb.Should().NotThrow();
        }
    }
}
