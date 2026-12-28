// Copyright © Erickson Lopez. MIT License.
using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using AwesomeAssertions;
using EricksonLopez.Resilience.Builder;
using EricksonLopez.Resilience.Classification;
using EricksonLopez.Resilience.Extensions;
using EricksonLopez.Resilience.Options;
using EricksonLopez.Resilience.Polly.Registration;
using EricksonLopez.Result;
using FsCheck.Xunit;

namespace EricksonLopez.Resilience.Polly.Tests;

public sealed class PropertyBasedStrategyInvariantsTests
{
    public PropertyBasedStrategyInvariantsTests()
    {
        PollyResilienceRegistration.Initialize();
    }

    [Property(MaxTest = 20)]
    public void Inv01_Inv02_Inv11_Retry_ExecutionCountAndMonotonic1BasedAttemptTracking_MatchExactModel(
        byte rawMaxRetries,
        byte rawTransientFailures)
    {
        var maxRetries = rawMaxRetries % 8;
        var transientFailures = rawTransientFailures % 11;

        var observedOperationAttempts = new List<int>();
        var observedCallbackAttempts = new List<int>();

        var builder = new ResiliencePipelineBuilder("prop-retry-model");
        builder.AddResultRetry(opt =>
        {
            opt.MaxRetryAttempts = maxRetries;
            opt.Delay = TimeSpan.Zero;
            opt.OnRetry = ctx =>
            {
                observedCallbackAttempts.Add(ctx.AttemptNumber);
                return ValueTask.CompletedTask;
            };
        });

        using var pipeline = builder.Build();
        var callCount = 0;
        var context = ResilienceContext.Create("prop-retry-model");

        var outcome = pipeline.ExecuteAsync(ctx =>
        {
            callCount++;
            observedOperationAttempts.Add(ctx.AttemptNumber);
            if (callCount <= transientFailures)
            {
                return ValueTask.FromResult(Result<int>.Failure(Error.Unavailable("svc.down", "Transient")));
            }

            return ValueTask.FromResult(Result<int>.Success(callCount));
        }, context).AsTask().GetAwaiter().GetResult();

        var expectedExecutions = Math.Min(transientFailures + 1, maxRetries + 1);
        callCount.Should().Be(expectedExecutions);
        observedOperationAttempts.Should().Equal(Enumerable.Range(1, expectedExecutions));

        if (maxRetries == 0)
        {
            observedCallbackAttempts.Should().BeEmpty();
        }
        else
        {
            observedCallbackAttempts.Should().Equal(Enumerable.Range(1, expectedExecutions - 1));
        }

        if (transientFailures <= maxRetries)
        {
            outcome.IsSuccess.Should().BeTrue();
        }
        else
        {
            outcome.IsFailure.Should().BeTrue();
        }
    }

    [Property(MaxTest = 20)]
    public void BackoffAndMaxDelay_AcrossAllBackoffTypes_AreNonNegativeBoundedAndOverflowFree(
        byte rawBackoff,
        byte rawBaseTicks,
        byte rawMaxTicks,
        byte rawAttempts)
    {
        var allBackoffs = Enum.GetValues<BackoffType>();
        var backoff = allBackoffs[rawBackoff % allBackoffs.Length];
        var baseTicks = rawBaseTicks % 20;
        var maxTicks = baseTicks + (rawMaxTicks % 30);
        var maxAttempts = (rawAttempts % 6) + 1;

        var observedDelays = new List<TimeSpan>();
        var builder = new ResiliencePipelineBuilder("prop-backoff");
        builder.AddRetry(opt =>
        {
            opt.MaxRetryAttempts = maxAttempts;
            opt.BackoffType = backoff;
            opt.Delay = TimeSpan.FromTicks(baseTicks);
            opt.MaxDelay = TimeSpan.FromTicks(maxTicks);
            opt.OnRetry = ctx =>
            {
                observedDelays.Add(ctx.Delay);
                return ValueTask.CompletedTask;
            };
        });

        using var pipeline = builder.Build();
        Func<Task> act = async () => await pipeline.ExecuteAsync<int>(_ => throw new TimeoutException("transient"));
        act.Should().ThrowAsync<TimeoutException>().GetAwaiter().GetResult();

        observedDelays.Should().HaveCount(maxAttempts);
        foreach (var delay in observedDelays)
        {
            delay.Should().BeGreaterThanOrEqualTo(TimeSpan.Zero);
            delay.Should().BeLessThanOrEqualTo(TimeSpan.FromTicks(maxTicks));
        }
    }

    [Property(MaxTest = 20)]
    public void Inv10_Inv14_CircuitBreaker_DomainErrorsAndCallerCancellationsNeverTripCircuit(
        byte[] rawEvents)
    {
        if (rawEvents == null || rawEvents.Length == 0)
        {
            return;
        }

        var builder = new ResiliencePipelineBuilder("prop-cb-model");
        builder.AddCircuitBreaker(new CircuitBreakerStrategyOptions
        {
            MinimumThroughput = 4,
            FailureRatio = 0.5,
            SamplingDuration = TimeSpan.FromSeconds(30),
            BreakDuration = TimeSpan.FromSeconds(30),
            ShouldHandleResult = res => ResultRetryClassifier.Instance.ClassifyResult(res) == RetryabilityDecision.Retry
        });

        using var pipeline = builder.Build();

        var nonContaminatingCount = Math.Min(rawEvents.Length, 25);
        for (var i = 0; i < nonContaminatingCount; i++)
        {
            var code = rawEvents[i] % 3;
            if (code == 0)
            {
                var ok = pipeline.ExecuteAsync(
                    _ => ValueTask.FromResult(Result<int>.Success(i)),
                    ResilienceContext.Create("prop-cb-model")).AsTask().GetAwaiter().GetResult();
                ok.IsSuccess.Should().BeTrue();
            }
            else if (code == 1)
            {
                var dom = pipeline.ExecuteAsync(
                    _ => ValueTask.FromResult(Result<int>.Failure(Error.Validation("val.err", "Invalid input"))),
                    ResilienceContext.Create("prop-cb-model")).AsTask().GetAwaiter().GetResult();
                dom.IsFailure.Should().BeTrue();
            }
            else
            {
                using var cts = new CancellationTokenSource();
                cts.Cancel();
                Action cancelAct = () => pipeline.ExecuteAsync(
                    ctx =>
                    {
                        ctx.CancellationToken.ThrowIfCancellationRequested();
                        return ValueTask.FromResult(Result<int>.Success(0));
                    },
                    ResilienceContext.Create("prop-cb-model", cts.Token)).AsTask().GetAwaiter().GetResult();
                cancelAct.Should().Throw<OperationCanceledException>();
            }
        }

        var probe = pipeline.ExecuteAsync(
            _ => ValueTask.FromResult(Result<int>.Success(999)),
            ResilienceContext.Create("prop-cb-model")).AsTask().GetAwaiter().GetResult();
        probe.IsSuccess.Should().BeTrue();
    }
}
